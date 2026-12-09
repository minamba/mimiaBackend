using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace SchoolWebApp.Api.Services.Reseaux
{
    /// <summary>Une vidéo TikTok lue en direct (compteurs CUMULÉS depuis la publication).</summary>
    public sealed record VideoTiktok(
        string Id, string? Titre, DateTime? PublieLe, int? DureeS, string? Lien, string? VignetteUrl,
        long? Vues, long? Jaime, long? Commentaires, long? Partages);

    /// <summary>Le compte TikTok au moment de la lecture.</summary>
    public sealed record CompteTiktok(
        string OpenId, string? Nom, string? AvatarUrl, long? Abonnes, long? Abonnements, long? JaimeTotal, long? Videos);

    /// <summary>Sommes d'une période (vidéos PUBLIÉES dans la période) ; engagement = (j'aime + commentaires + partages) / vues.</summary>
    public sealed record TotauxTiktok(int NbVideos, long Vues, long Jaime, long Commentaires, long Partages, decimal? Engagement);

    /// <summary>
    /// Ce que l'écran reçoit. <c>Etat</c> : direct | cache | repli | non_configure | a_reconnecter.
    /// <c>Complet</c> : vrai si la lecture est allée jusqu'au début de la période demandée (ou jusqu'à la 1re vidéo).
    /// </summary>
    public sealed record EtatTiktok(
        string Etat, DateTime? LuLe, string? Raison, CompteTiktok? Compte, IReadOnlyList<VideoTiktok> Videos, bool Complet);

    /// <summary>Le jeton TikTok enregistré (chiffré sur disque). Le jeton de rafraîchissement CHANGE à chaque rafraîchissement.</summary>
    public sealed record JetonTiktok(string AccessToken, DateTime ExpireLe, string RefreshToken, DateTime RefreshExpireLe, string? OpenId);

    /// <summary>
    /// STOCKAGE DU JETON TIKTOK : <c>/storage/private/reseaux/tiktok-jeton.json</c> (configurable), chiffré par
    /// <see cref="IDataProtector"/>, écrit dans un fichier temporaire puis renommé, droits 600 (dossier 700). Un fichier
    /// illisible (clés DataProtection perdues, fichier abîmé) = pas de jeton → « à reconnecter », jamais une erreur.
    /// </summary>
    public sealed class JetonsTiktok
    {
        private readonly IDataProtector _protecteur;
        private readonly string _chemin;

        public JetonsTiktok(IDataProtectionProvider dp, string chemin)
        {
            _protecteur = dp.CreateProtector("SchoolWebApp.Reseaux.Tiktok.Jeton.v1");
            _chemin = chemin;
        }

        public string Chemin => _chemin;

        public JetonTiktok? Lire()
        {
            try
            {
                if (!File.Exists(_chemin)) return null;
                var clair = _protecteur.Unprotect(File.ReadAllText(_chemin));
                return JsonSerializer.Deserialize<JetonTiktok>(clair);
            }
            catch (Exception e) when (e is CryptographicException or JsonException or IOException or UnauthorizedAccessException or FormatException)
            {
                return null;
            }
        }

        public void Ecrire(JetonTiktok jeton)
        {
            var dossier = Path.GetDirectoryName(_chemin)!;
            if (!Directory.Exists(dossier))
            {
                Directory.CreateDirectory(dossier);
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(dossier, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            var temporaire = $"{_chemin}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllText(temporaire, _protecteur.Protect(JsonSerializer.Serialize(jeton)));
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporaire, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                File.Move(temporaire, _chemin, overwrite: true);
            }
            catch
            {
                try { File.Delete(temporaire); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                throw;
            }
        }
    }

    /// <summary>Réponse d'erreur OAuth de TikTok (<c>invalid_grant</c> → reconnecter).</summary>
    public sealed class RefusTiktok(string code, bool reconnecter) : Exception($"TikTok : {code}")
    {
        public string Code { get; } = code;
        public bool Reconnecter { get; } = reconnecter;
    }

    /// <summary>
    /// TIKTOK EN DIRECT (09/12/2026, Min's 5943-5954) : API officielle (Login Kit + Display API), lecture SEULE
    /// (<c>user.info.basic,user.info.stats,video.list</c>, aucun droit de publication). Même modèle que
    /// <see cref="ReseauxLive"/> : lecture au clic, cache 90 s, « forcer » 15 s minimum, délai 8 s puis repli.
    /// Clés de l'app (<c>Reseaux:Live:Tiktok:ClientKey</c> / <c>ClientSecret</c>) uniquement dans appsettings.Serveur.json.
    /// Singleton. Jamais de jeton ni de clé dans les journaux (secrets en en-tête ou dans un corps de formulaire).
    /// </summary>
    public sealed class ReseauxTiktok
    {
        public const string Scopes = "user.info.basic,user.info.stats,video.list";
        public const string RetourParDefaut = "https://mimia.fr/admin/reseaux/tiktok-retour";
        public const string FichierParDefaut = "/storage/private/reseaux/tiktok-jeton.json";
        public const int MaxPages = 10;

        private readonly IHttpClientFactory _http;
        private readonly IConfiguration _config;
        private readonly ILogger<ReseauxTiktok> _logger;
        private readonly Func<DateTime> _maintenant;
        private readonly JetonsTiktok _jetons;
        private readonly SemaphoreSlim _verrouLecture = new(1, 1);
        private readonly SemaphoreSlim _verrouJeton = new(1, 1);
        private readonly ConcurrentDictionary<string, DateTime> _etats = new();
        private EtatTiktok? _derniereReussite;
        private DateOnly? _lueDu;       // début de période demandé à la dernière lecture réussie (null = tout)
        private bool _lueComplete;      // la dernière lecture est allée jusqu'à ce début (pas coupée à 10 pages)
        private (DateTime Le, string Message, bool Reconnecter)? _dernierEchec;
        private JetonTiktok? _jetonNonEcrit;      // jeton renouvelé que le disque a refusé (gardé en mémoire)
        private string? _avertissementJeton;

        public ReseauxTiktok(IHttpClientFactory http, IConfiguration config, ILogger<ReseauxTiktok> logger, JetonsTiktok jetons, Func<DateTime>? maintenant = null)
        {
            _http = http;
            _config = config;
            _logger = logger;
            _jetons = jetons;
            _maintenant = maintenant ?? (() => DateTime.UtcNow);
        }

        private string? Conf(string cle) => _config[$"Reseaux:Live:{cle}"] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        private int ConfInt(string cle, int defaut) => int.TryParse(Conf(cle), out var v) && v > 0 ? v : defaut;
        public int CacheSecondes => ConfInt("CacheSecondes", 90);
        public int DelaiSecondes => ConfInt("DelaiSecondes", 8);
        private string HoteApi => Conf("Tiktok:HoteApi") ?? "https://open.tiktokapis.com";
        public string Retour => Conf("Tiktok:RedirectUri") ?? RetourParDefaut;
        public bool Configure => Conf("Tiktok:ClientKey") is not null && Conf("Tiktok:ClientSecret") is not null;
        /// <summary>Proposition (compte rendu) : vrai = la 1re lecture crée la ligne de compte « tiktok » si elle manque.</summary>
        public bool CreerCompte => string.Equals(Conf("Tiktok:CreerCompte"), "true", StringComparison.OrdinalIgnoreCase);

        /* ------------------------------------------------------------------ CONNEXION (une seule fois, par Min's) */

        /// <summary>URL d'autorisation TikTok avec un <c>state</c> aléatoire gardé 10 min ; null si les clés manquent.</summary>
        public string? UrlAutorisation()
        {
            if (!Configure) return null;
            var maintenant = _maintenant();
            foreach (var (s, le) in _etats) if ((maintenant - le).TotalMinutes > 10) _etats.TryRemove(s, out _);
            var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            _etats[state] = maintenant;
            return "https://www.tiktok.com/v2/auth/authorize/"
                + $"?client_key={Uri.EscapeDataString(Conf("Tiktok:ClientKey")!)}"
                + $"&scope={Uri.EscapeDataString(Scopes)}&response_type=code"
                + $"&redirect_uri={Uri.EscapeDataString(Retour)}&state={state}";
        }

        /// <summary>Le <c>state</c> est connu et a moins de 10 min ; il ne sert qu'une fois.</summary>
        public bool ConsommerState(string? state) =>
            !string.IsNullOrWhiteSpace(state) && _etats.TryRemove(state, out var le) && (_maintenant() - le).TotalMinutes <= 10;

        /// <summary>Échange du code contre les jetons, puis enregistrement chiffré. Lève <see cref="RefusTiktok"/> si TikTok refuse.</summary>
        public async Task ConnecterAsync(string code, CancellationToken ct)
        {
            await _verrouJeton.WaitAsync(ct);
            try
            {
                var jeton = await DemanderJetonAsync(new Dictionary<string, string>
                {
                    ["code"] = code, ["grant_type"] = "authorization_code", ["redirect_uri"] = Retour,
                }, ct);
                _jetons.Ecrire(jeton);
                _jetonNonEcrit = null;
                _avertissementJeton = null;
                _derniereReussite = null;
                _dernierEchec = null;
                _lueDu = null;
                _lueComplete = false;
            }
            finally { _verrouJeton.Release(); }
        }

        private async Task<JetonTiktok> DemanderJetonAsync(Dictionary<string, string> champs, CancellationToken ct)
        {
            champs["client_key"] = Conf("Tiktok:ClientKey")!;
            champs["client_secret"] = Conf("Tiktok:ClientSecret")!;
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{HoteApi}/v2/oauth/token/") { Content = new FormUrlEncodedContent(champs) };
            using var rep = await _http.CreateClient(ReseauxLive.NomClient).SendAsync(req, ct);
            var texte = await rep.Content.ReadAsStringAsync(ct);
            JsonDocument doc;
            try { doc = JsonDocument.Parse(texte); }
            catch (JsonException) { throw new HttpRequestException("réponse TikTok illisible", null, rep.StatusCode); }
            using (doc)
            {
                var r = doc.RootElement;
                if (Texte(r, "error") is { Length: > 0 } erreur)
                    throw new RefusTiktok(erreur, erreur == "invalid_grant");
                if (!rep.IsSuccessStatusCode) throw new HttpRequestException("jeton TikTok refusé", null, rep.StatusCode);
                var maintenant = _maintenant();
                return new JetonTiktok(
                    Texte(r, "access_token") ?? throw new InvalidOperationException("access_token absent"),
                    maintenant.AddSeconds(ReseauxLive.Nombre(r, "expires_in") is { } e ? (double)e : 7200),
                    Texte(r, "refresh_token") ?? throw new InvalidOperationException("refresh_token absent"),
                    maintenant.AddSeconds(ReseauxLive.Nombre(r, "refresh_expires_in") is { } re ? (double)re : 180 * 86400),
                    Texte(r, "open_id"));
            }
        }

        /// <summary>
        /// Jeton d'accès valide. SOUS VERROU : s'il reste moins de 5 min, rafraîchissement (le nouveau jeton de
        /// rafraîchissement est enregistré aussitôt, l'ancien ne marche plus). Le rafraîchissement a son PROPRE délai
        /// (15 s) et ignore l'abandon du clic : un jeton émis par TikTok mais jamais enregistré serait perdu.
        /// </summary>
        private async Task<string> JetonAccesAsync(bool forcerRafraichissement, CancellationToken ct)
        {
            await _verrouJeton.WaitAsync(ct);
            try
            {
                var jeton = _jetonNonEcrit ?? _jetons.Lire() ?? throw new RefusTiktok("aucun_jeton", true);
                if (!forcerRafraichissement && jeton.ExpireLe - _maintenant() > TimeSpan.FromMinutes(5)) return jeton.AccessToken;
                if (jeton.RefreshExpireLe <= _maintenant()) throw new RefusTiktok("refresh_expire", true);
                using var propre = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var neuf = await DemanderJetonAsync(new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token", ["refresh_token"] = jeton.RefreshToken,
                }, propre.Token);
                neuf = neuf with { OpenId = neuf.OpenId ?? jeton.OpenId };
                try
                {
                    _jetons.Ecrire(neuf);
                    _jetonNonEcrit = null;
                    _avertissementJeton = null;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // l'ancien jeton de rafraîchissement ne marche plus : on garde le neuf EN MÉMOIRE (retour Omar 09/12)
                    _jetonNonEcrit = neuf;
                    _avertissementJeton = "Nouveau jeton TikTok non enregistré sur le serveur : il sera perdu au prochain redémarrage (reconnecter TikTok si besoin).";
                    _logger.LogError("TikTok : jeton renouvelé mais non enregistré ({Type}), gardé en mémoire.", e.GetType().Name);
                }
                return neuf.AccessToken;
            }
            finally { _verrouJeton.Release(); }
        }

        /* ------------------------------------------------------------------ LECTURE EN DIRECT */

        /// <summary>
        /// Le clic. <paramref name="du"/> : début de la période (la liste des vidéos s'arrête là, ou à 10 pages) ; null = tout.
        /// <paramref name="enregistrer"/> range la lecture en base (fusion) et renvoie le nombre de relevés écrits (-1 = rien).
        /// </summary>
        public async Task<EtatTiktok> ActualiserAsync(DateOnly? du, bool forcer, Func<CorpsReleves, Task<int>> enregistrer, CancellationToken ct)
        {
            if (!Configure) return new EtatTiktok("non_configure", null, "Clés de l’app TikTok absentes (Reseaux:Live:Tiktok).", null, [], false);

            await _verrouLecture.WaitAsync(ct);
            try
            {
                var maintenant = _maintenant();
                var couvre = _derniereReussite is not null && (du == _lueDu || (_lueComplete && (_lueDu is null || (du is { } d0 && d0 >= _lueDu))));
                var fenetre = forcer ? Math.Min(15, CacheSecondes) : CacheSecondes;
                if (couvre && _derniereReussite!.LuLe is { } luLe && (maintenant - luLe).TotalSeconds < fenetre)
                    return _derniereReussite with { Etat = "cache" };
                // période NON couverte par la dernière lecture (ex. 30 j puis « Depuis le lancement ») : on relit tout de
                // suite (retour Omar 09/12) ; la garde de 15 s ne protège que les relectures d'une même période, et
                // _verrouLecture empêche déjà deux lectures en parallèle.
                if (_dernierEchec is { } ec && (maintenant - ec.Le).TotalSeconds < Math.Min(15, CacheSecondes))
                    return Repli(ec.Reconnecter ? "a_reconnecter" : "repli", ec.Message);

                using var delai = CancellationTokenSource.CreateLinkedTokenSource(ct);
                delai.CancelAfter(TimeSpan.FromSeconds(DelaiSecondes));
                (CompteTiktok Compte, List<VideoTiktok> Videos, bool Complet) lu;
                try
                {
                    lu = await LireAsync(du, delai.Token);
                }
                catch (RefusTiktok r) when (r.Reconnecter)
                {
                    _logger.LogWarning("TikTok en direct : jeton à reconnecter ({Code}).", r.Code);
                    return Echec(r.Code == "aucun_jeton" ? "TikTok n’est pas encore connecté." : "La connexion TikTok a expiré ou a été retirée : reconnecter TikTok.", true);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    _logger.LogWarning("TikTok en direct : délai de {Delai} s dépassé, repli.", DelaiSecondes);
                    return Echec($"TikTok n’a pas répondu en {DelaiSecondes} s.", false);
                }
                catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or RefusTiktok)
                {
                    _logger.LogWarning("TikTok en direct : échec ({Type} {Code}), repli.", e.GetType().Name, (e as HttpRequestException)?.StatusCode);
                    return Echec($"TikTok a refusé la lecture en direct{((e as HttpRequestException)?.StatusCode is { } sc ? $" (code {(int)sc})" : "")}.", false);
                }

                var etat = new EtatTiktok("direct", maintenant, _avertissementJeton, lu.Compte, lu.Videos, lu.Complet);
                try { await enregistrer(Corps(lu.Compte, lu.Videos, maintenant)); }
                catch (Exception e) when (e is InvalidOperationException or Microsoft.EntityFrameworkCore.DbUpdateException)
                {
                    // l'affichage en direct ne dépend jamais de l'écriture en base
                    _logger.LogWarning("TikTok en direct : relevé non enregistré ({Type}).", e.GetType().Name);
                }
                _derniereReussite = etat;
                _lueDu = du;
                _lueComplete = lu.Complet;
                _dernierEchec = null;
                return etat;
            }
            finally { _verrouLecture.Release(); }
        }

        private EtatTiktok Echec(string message, bool reconnecter)
        {
            _dernierEchec = (_maintenant(), message, reconnecter);
            return Repli(reconnecter ? "a_reconnecter" : "repli", message);
        }

        /// <summary>Repli : les dernières valeurs lues en mémoire (l'appelant complète avec la base si besoin).</summary>
        private EtatTiktok Repli(string etat, string message) =>
            _derniereReussite is { } d ? d with { Etat = etat, Raison = message } : new EtatTiktok(etat, null, message, null, [], false);

        private async Task<(CompteTiktok, List<VideoTiktok>, bool)> LireAsync(DateOnly? du, CancellationToken ct)
        {
            var jeton = await JetonAccesAsync(false, ct);
            JsonDocument info;
            try { info = await AppelerAsync(HttpMethod.Get, "/v2/user/info/?fields=open_id,display_name,avatar_url,follower_count,following_count,likes_count,video_count", jeton, null, ct); }
            catch (RefusTiktok r) when (r.Code == "access_token_invalid")
            {
                // jeton d'accès refusé avant son heure (révoqué, horloge) : un seul rafraîchissement, puis on retente
                jeton = await JetonAccesAsync(true, ct);
                info = await AppelerAsync(HttpMethod.Get, "/v2/user/info/?fields=open_id,display_name,avatar_url,follower_count,following_count,likes_count,video_count", jeton, null, ct);
            }
            CompteTiktok compte;
            using (info)
            {
                var u = info.RootElement.GetProperty("data").GetProperty("user");
                compte = new CompteTiktok(
                    Texte(u, "open_id") ?? throw new InvalidOperationException("open_id absent"), Texte(u, "display_name"), Texte(u, "avatar_url"),
                    Entier(u, "follower_count"), Entier(u, "following_count"), Entier(u, "likes_count"), Entier(u, "video_count"));
            }

            var debut = du is { } d ? new DateTimeOffset(d.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1).UtcDateTime : (DateTime?)null;
            var videos = new List<VideoTiktok>();
            long? curseur = null;
            var complet = false;
            for (var page = 0; page < MaxPages; page++)
            {
                var corps = curseur is { } c ? $"{{\"max_count\":20,\"cursor\":{c}}}" : "{\"max_count\":20}";
                using var doc = await AppelerAsync(HttpMethod.Post,
                    "/v2/video/list/?fields=id,create_time,title,video_description,duration,share_url,cover_image_url,view_count,like_count,comment_count,share_count",
                    jeton, corps, ct);
                var data = doc.RootElement.GetProperty("data");
                var avant = false;
                if (data.TryGetProperty("videos", out var liste) && liste.ValueKind == JsonValueKind.Array)
                    foreach (var v in liste.EnumerateArray())
                    {
                        var publie = Entier(v, "create_time") is { } s ? DateTimeOffset.FromUnixTimeSeconds(s).UtcDateTime : (DateTime?)null;
                        if (publie is { } p && debut is { } db && p < db) avant = true;
                        var titre = Texte(v, "title") is { Length: > 0 } t ? t : Texte(v, "video_description");
                        videos.Add(new VideoTiktok(Texte(v, "id") ?? "", titre is { Length: > 150 } ? titre[..150] : titre, publie,
                            (int?)Entier(v, "duration"), Texte(v, "share_url"), Texte(v, "cover_image_url"),
                            Entier(v, "view_count"), Entier(v, "like_count"), Entier(v, "comment_count"), Entier(v, "share_count")));
                    }
                var encore = data.TryGetProperty("has_more", out var hm) && hm.ValueKind == JsonValueKind.True;
                curseur = Entier(data, "cursor");
                // plus récentes d'abord : une vidéo avant le début de période = tout le reste est plus ancien
                if (avant || !encore || curseur is null) { complet = true; break; }
            }
            videos.RemoveAll(v => v.Id.Length == 0);
            return (compte, videos, complet);
        }

        /// <summary>Appel Display API ; <c>error.code</c> différent de « ok » → <see cref="RefusTiktok"/>.</summary>
        private async Task<JsonDocument> AppelerAsync(HttpMethod methode, string chemin, string jeton, string? json, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(methode, $"{HoteApi}{chemin}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jeton);
            if (json is not null) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            using var rep = await _http.CreateClient(ReseauxLive.NomClient).SendAsync(req, ct);
            var texte = await rep.Content.ReadAsStringAsync(ct);
            JsonDocument doc;
            try { doc = JsonDocument.Parse(texte); }
            catch (JsonException) { throw new HttpRequestException("réponse TikTok illisible", null, rep.StatusCode); }
            if (doc.RootElement.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object
                && Texte(err, "code") is { } code && code != "ok")
            {
                doc.Dispose();
                throw new RefusTiktok(code, false);
            }
            if (!rep.IsSuccessStatusCode) { doc.Dispose(); throw new HttpRequestException("refus de TikTok", null, rep.StatusCode); }
            return doc;
        }

        /* ------------------------------------------------------------------ CALCULS ET RELEVÉ */

        /// <summary>
        /// Sommes sur les vidéos PUBLIÉES entre <paramref name="du"/> et <paramref name="au"/> inclus (jours de Paris ;
        /// null = sans borne). Engagement = (j'aime + commentaires + partages) / vues ; null si aucune vue.
        /// </summary>
        public static TotauxTiktok Totaux(IEnumerable<VideoTiktok> videos, DateOnly? du, DateOnly? au)
        {
            var dans = videos.Where(v =>
            {
                if (du is null && au is null) return true;
                if (v.PublieLe is not { } p) return false;
                var j = ReseauxLive.JourParis(p);
                return (du is null || j >= du) && (au is null || j <= au);
            }).ToList();
            long vues = dans.Sum(v => v.Vues ?? 0), jaime = dans.Sum(v => v.Jaime ?? 0),
                com = dans.Sum(v => v.Commentaires ?? 0), part = dans.Sum(v => v.Partages ?? 0);
            return new TotauxTiktok(dans.Count, vues, jaime, com, part, vues > 0 ? Math.Round((decimal)(jaime + com + part) / vues, 4) : null);
        }

        /// <summary>Le relevé rangé en base comme les autres réseaux (mode fusion) : compte du jour + une ligne par vidéo.</summary>
        public static CorpsReleves Corps(CompteTiktok compte, IReadOnlyList<VideoTiktok> videos, DateTime maintenant)
        {
            var jour = ReseauxLive.JourParis(maintenant);
            return new CorpsReleves
            {
                Version = 1, Reseau = "tiktok", Source = "site-live", ReleveLe = maintenant,
                Compte = new CompteEntrant { IdExterne = compte.OpenId, Nom = compte.Nom },
                Elements = videos.Select(v => new ElementEntrant
                {
                    Type = "video", IdExterne = v.Id, Nom = v.Titre, Statut = "PUBLIE", Lien = v.Lien, VignetteUrl = v.VignetteUrl,
                    PublieLe = v.PublieLe, Cumule = true,
                }).ToList(),
                Releves = videos.Select(v => new ReleveEntrant
                {
                    IdExterne = v.Id, Jour = jour, Vues = v.Vues, Jaime = v.Jaime, Commentaires = v.Commentaires, Partages = v.Partages,
                    Autres = v.DureeS is { } ds ? JsonSerializer.SerializeToElement(new { duree_s = ds, live = true }) : JsonSerializer.SerializeToElement(new { live = true }),
                }).ToList(),
                ComptesJour =
                [
                    new CompteJourEntrant
                    {
                        Jour = jour, Abonnes = compte.Abonnes, Publications = (int?)compte.Videos,
                        Autres = JsonSerializer.SerializeToElement(new { jaime_total = compte.JaimeTotal, abonnements = compte.Abonnements }),
                    },
                ],
            };
        }

        private static string? Texte(JsonElement e, string nom) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static long? Entier(JsonElement e, string nom) =>
            e.ValueKind == JsonValueKind.Object && ReseauxLive.Nombre(e, nom) is { } d ? (long)Math.Round(d) : null;
    }
}
