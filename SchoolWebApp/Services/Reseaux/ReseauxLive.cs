using Microsoft.Extensions.DependencyInjection;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Xml;

namespace SchoolWebApp.Api.Services.Reseaux
{
    /// <summary>Ce que l'écran reçoit après un clic sur un onglet (direct, cache ou repli sur le dernier relevé).</summary>
    public sealed record EtatLive(string Etat, DateTime? ReleveLe, string? Raison = null, int Ecrits = 0);

    /// <summary>
    /// RÉSEAUX EN DIRECT (08/12/2026, Min's 5706/5708) : au clic sur l'onglet Instagram / YouTube / Pubs Meta, le site lit
    /// tout de suite les chiffres publics de la plateforme et les range en base comme un relevé du collecteur (même service
    /// <see cref="ReseauxReleves"/>, mode fusion : les insights du relevé planifié sont gardés). Les écrans existants
    /// n'ont qu'à se recharger.
    /// <list type="bullet">
    /// <item>Cache par réseau (<c>Reseaux:Live:CacheSecondes</c>, 90 s par défaut) : quotas des plateformes.</item>
    /// <item>Délai max (<c>Reseaux:Live:DelaiSecondes</c>, 8 s) puis repli : l'écran garde le dernier relevé et le dit.</item>
    /// <item>Jetons lus dans la configuration (<c>Reseaux:Live:…</c>, appsettings.Production.json ou variables
    /// d'environnement <c>Reseaux__Live__…</c>) : jamais dans le code ni dans git, jamais renvoyés ni journalisés.</item>
    /// </list>
    /// Singleton : il ne garde aucun DbContext (l'écriture est passée par l'appelant).
    /// </summary>
    public sealed class ReseauxLive
    {
        public static readonly string[] Reseaux = ["instagram", "youtube", "meta_ads"];

        public const string NomClient = "reseaux-live";

        /// <summary>
        /// Enregistre le client HTTP « reseaux-live » (Program.cs ET tests) : valeurs des en-têtes secrets masquées dans les
        /// journaux (en .NET 8, le niveau Trace écrit les en-têtes en clair). Avec le filtre Warning de Program.cs et les
        /// secrets en en-tête (jamais dans l'URL), aucun jeton ni clé n'atteint les journaux.
        /// </summary>
        public static IHttpClientBuilder AjouterClient(IServiceCollection services) =>
            services.AddHttpClient(NomClient).RedactLoggedHeaders(["Authorization", "X-Goog-Api-Key"]);

        private readonly IHttpClientFactory _http;
        private readonly IConfiguration _config;
        private readonly ILogger<ReseauxLive> _logger;
        private readonly Func<DateTime> _maintenant;
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _verrous = new();
        private readonly ConcurrentDictionary<string, DateTime> _derniereReussite = new();
        private readonly ConcurrentDictionary<string, (DateTime Le, string Message)> _dernierEchec = new();
        /// <summary>Une lecture réussie MAIS incomplète (ex. liste des pubs Meta indisponible) : redit tant que le cache sert.</summary>
        private readonly ConcurrentDictionary<string, string?> _avertissement = new();
        /// <summary>Le message de la lecture en cours, par réseau (un seul appel à la fois par réseau : verrou).</summary>
        private readonly ConcurrentDictionary<string, string> _avertissementLecture = new();
        /// <summary>Pages de 500 pubs suivies au plus (paging.next) : borne contre une boucle sans fin.</summary>
        public const int PagesPubsMax = 10;
        private (string Jeton, DateTime Expire)? _jetonGoogle;

        public ReseauxLive(IHttpClientFactory http, IConfiguration config, ILogger<ReseauxLive> logger, Func<DateTime>? maintenant = null)
        {
            _http = http;
            _config = config;
            _logger = logger;
            _maintenant = maintenant ?? (() => DateTime.UtcNow);
        }

        private string? Conf(string cle) => _config[$"Reseaux:Live:{cle}"] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        private int ConfInt(string cle, int defaut) => int.TryParse(Conf(cle), out var v) && v > 0 ? v : defaut;
        public int CacheSecondes => ConfInt("CacheSecondes", 90);
        public int DelaiSecondes => ConfInt("DelaiSecondes", 8);
        private string Graph => $"{Conf("HoteGraph") ?? "https://graph.facebook.com"}/{Conf("VersionGraph") ?? "v21.0"}";

        /// <summary>Nom de la clé de configuration manquante, ou null si le réseau est configuré.</summary>
        public string? Manque(string reseau) => reseau switch
        {
            "instagram" => Conf("Instagram:IdCompte") is null ? "Reseaux:Live:Instagram:IdCompte"
                : (Conf("Instagram:Jeton") ?? Conf("Meta:Jeton")) is null ? "Reseaux:Live:Instagram:Jeton" : null,
            "meta_ads" => Conf("MetaAds:IdCompte") is null ? "Reseaux:Live:MetaAds:IdCompte"
                : (Conf("MetaAds:Jeton") ?? Conf("Meta:Jeton")) is null ? "Reseaux:Live:MetaAds:Jeton" : null,
            // OAuth (refresh token du VPS, chaîne « mine ») prioritaire ; sinon clé d'API publique + identifiant de chaîne
            "youtube" => Conf("Youtube:RefreshToken") is not null && Conf("Youtube:ClientId") is not null && Conf("Youtube:ClientSecret") is not null ? null
                : Conf("Youtube:CleApi") is null ? "Reseaux:Live:Youtube:ClientId + ClientSecret + RefreshToken (ou CleApi + IdChaine)"
                : Conf("Youtube:IdChaine") is null ? "Reseaux:Live:Youtube:IdChaine" : null,
            _ => "réseau inconnu",
        };

        /// <summary>
        /// Le clic : cache encore frais → « cache » sans appel ; sinon lecture de la plateforme (délai max), écriture par
        /// <paramref name="enregistrer"/> → « direct » ; échec, délai dépassé ou jeton absent → « repli » (rien d'écrit).
        /// Deux clics simultanés : le second attend le premier puis profite de son cache.
        /// </summary>
        public async Task<EtatLive> ActualiserAsync(string reseau, Func<CorpsReleves, Task<int>> enregistrer, bool forcer, CancellationToken ct)
        {
            if (!Reseaux.Contains(reseau)) return new EtatLive("repli", null, "Réseau sans lecture en direct.");
            if (Manque(reseau) is { } manque) return new EtatLive("repli", null, $"Lecture en direct pas encore configurée ({manque}).");

            var verrou = _verrous.GetOrAdd(reseau, _ => new SemaphoreSlim(1, 1));
            await verrou.WaitAsync(ct);
            try
            {
                // « Actualiser » (forcer) passe outre le cache, mais jamais plus d'un appel toutes les 15 s par réseau.
                var fenetre = forcer ? Math.Min(15, CacheSecondes) : CacheSecondes;
                if (_derniereReussite.TryGetValue(reseau, out var d) && (_maintenant() - d).TotalSeconds < fenetre)
                    return new EtatLive("cache", d, _avertissement.GetValueOrDefault(reseau));
                // Après un échec aussi : pas de nouvel appel avant 15 s (quotas des plateformes), on redonne le même repli.
                if (_dernierEchec.TryGetValue(reseau, out var echec) && (_maintenant() - echec.Le).TotalSeconds < Math.Min(15, CacheSecondes))
                    return new EtatLive("repli", null, echec.Message);

                using var delai = CancellationTokenSource.CreateLinkedTokenSource(ct);
                delai.CancelAfter(TimeSpan.FromSeconds(DelaiSecondes));
                CorpsReleves corps;
                _avertissementLecture.TryRemove(reseau, out _);
                try
                {
                    corps = reseau switch
                    {
                        "instagram" => await LireInstagramAsync(delai.Token),
                        "youtube" => await LireYoutubeAsync(delai.Token),
                        _ => await LireMetaAdsAsync(delai.Token),
                    };
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    _logger.LogWarning("Réseaux en direct {Reseau} : délai de {Delai} s dépassé, repli sur le dernier relevé.", reseau, DelaiSecondes);
                    return Echec(reseau, $"{Libelle(reseau)} n’a pas répondu en {DelaiSecondes} s.");
                }
                catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
                {
                    // jamais l'URL (elle peut porter un jeton) : seulement le type et le code
                    _logger.LogWarning("Réseaux en direct {Reseau} : échec ({Type} {Code}), repli.", reseau, e.GetType().Name, (e as HttpRequestException)?.StatusCode);
                    return Echec(reseau, $"{Libelle(reseau)} a refusé la lecture en direct{((e as HttpRequestException)?.StatusCode is { } sc ? $" (code {(int)sc})" : "")}.");
                }

                corps.ReleveLe = _maintenant();
                var ecrits = await enregistrer(corps);
                // -1 : le compte lu n'est pas celui que le collecteur a déjà rangé (mauvais identifiant en configuration) :
                // rien d'écrit, jamais de compte fantôme créé par un clic.
                if (ecrits < 0) return new EtatLive("repli", null, $"Le compte {Libelle(reseau)} lu en direct n’est pas celui des relevés (vérifier la configuration).");
                _derniereReussite[reseau] = corps.ReleveLe.Value;
                _avertissementLecture.TryRemove(reseau, out var avertissement);
                _avertissement[reseau] = avertissement;
                return new EtatLive("direct", corps.ReleveLe, avertissement, ecrits);
            }
            finally { verrou.Release(); }
        }

        private EtatLive Echec(string reseau, string message)
        {
            _dernierEchec[reseau] = (_maintenant(), message);
            return new EtatLive("repli", null, message);
        }

        public static string Libelle(string reseau) => reseau switch { "instagram" => "Instagram", "youtube" => "YouTube", _ => "Meta" };

        public static DateOnly JourParis(DateTime utc) =>
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Controllers.ReseauxController.FuseauParis()));

        /// <summary>
        /// GET JSON. Les secrets passent UNIQUEMENT en en-tête (jeton → <c>Authorization: Bearer</c>, clé Google →
        /// <c>X-Goog-Api-Key</c>), jamais dans l'URL : en .NET 8 le HttpClient journalise l'URL complète (chaîne de requête comprise).
        /// </summary>
        private async Task<JsonDocument> GetAsync(string url, CancellationToken ct, string? bearer = null, string? cleGoogle = null)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (bearer is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            if (cleGoogle is not null) req.Headers.TryAddWithoutValidation("X-Goog-Api-Key", cleGoogle);
            using var rep = await _http.CreateClient(NomClient).SendAsync(req, ct);
            if (!rep.IsSuccessStatusCode) throw new HttpRequestException("refus de la plateforme", null, rep.StatusCode);
            await using var flux = await rep.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(flux, cancellationToken: ct);
        }

        private static string? Texte(JsonElement e, string nom) =>
            e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        /// <summary>Nombre JSON ou texte numérique (YouTube et Meta envoient des nombres en texte) ; sinon null.</summary>
        public static decimal? Nombre(JsonElement e, string nom)
        {
            if (!e.TryGetProperty(nom, out var v)) return null;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d)) return d;
            if (v.ValueKind == JsonValueKind.String && decimal.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return null;
        }

        private static long? Entier(JsonElement e, string nom) => Nombre(e, nom) is { } d ? (long)Math.Round(d) : null;

        private static JsonElement Objet(object o) => JsonSerializer.SerializeToElement(o);

        /* ------------------------------------------------------------------ INSTAGRAM */

        /// <summary>
        /// Instagram Graph : le compte (abonnés, nombre de publications) et ses médias des 90 derniers jours avec j'aime et
        /// commentaires (chiffres publics, sans droit insights). Les insights restent ceux du relevé planifié.
        /// </summary>
        private async Task<CorpsReleves> LireInstagramAsync(CancellationToken ct)
        {
            var id = Conf("Instagram:IdCompte")!;
            var jeton = Conf("Instagram:Jeton") ?? Conf("Meta:Jeton")!;
            var maintenant = _maintenant();
            var jour = JourParis(maintenant);

            using var compte = await GetAsync($"{Graph}/{id}?fields=username,followers_count,media_count", ct, jeton);
            using var medias = await GetAsync($"{Graph}/{id}/media?fields=id,caption,media_type,media_product_type,like_count,comments_count,permalink,thumbnail_url,media_url,timestamp&limit=100", ct, jeton);

            var elements = new List<ElementEntrant>();
            var releves = new List<ReleveEntrant>();
            foreach (var m in medias.RootElement.GetProperty("data").EnumerateArray())
            {
                var idm = Texte(m, "id");
                var publie = DateHeureSouple.Lire(Texte(m, "timestamp"));
                if (idm is null || (publie is { } p && (maintenant - p).TotalDays > 90)) continue;
                var produit = Texte(m, "media_product_type");
                var typeMedia = Texte(m, "media_type");
                var type = produit == "REELS" ? "reel" : produit == "STORY" ? "story" : typeMedia == "CAROUSEL_ALBUM" ? "carrousel" : "post";
                var legende = Texte(m, "caption");
                elements.Add(new ElementEntrant
                {
                    Type = type, IdExterne = idm, Nom = legende is null ? null : legende.Length > 120 ? legende[..120] : legende,
                    Statut = "PUBLIE", Lien = Texte(m, "permalink"), VignetteUrl = Texte(m, "thumbnail_url") ?? (typeMedia == "VIDEO" ? null : Texte(m, "media_url")),
                    PublieLe = publie, Cumule = true,
                });
                releves.Add(new ReleveEntrant
                {
                    IdExterne = idm, Jour = jour, Jaime = Entier(m, "like_count"), Commentaires = Entier(m, "comments_count"),
                    Autres = Objet(new { media_type = typeMedia, media_product_type = produit, live = true }),
                });
            }

            var c = compte.RootElement;
            return new CorpsReleves
            {
                Version = 1, Reseau = "instagram", Source = "site-live",
                Compte = new CompteEntrant { IdExterne = id, Nom = Texte(c, "username") is { } u ? $"@{u}" : null },
                Elements = elements, Releves = releves,
                ComptesJour = [new CompteJourEntrant { Jour = jour, Abonnes = Entier(c, "followers_count"), Publications = (int?)Entier(c, "media_count") }],
            };
        }

        /* ------------------------------------------------------------------ YOUTUBE */

        private async Task<(string? CleApi, string? Bearer)> AccesYoutubeAsync(CancellationToken ct)
        {
            if (Conf("Youtube:RefreshToken") is { } refresh && Conf("Youtube:ClientId") is { } client && Conf("Youtube:ClientSecret") is { } secret)
            {
                if (_jetonGoogle is { } j && j.Expire > _maintenant()) return (null, j.Jeton);
                using var req = new HttpRequestMessage(HttpMethod.Post, Conf("Youtube:HoteJeton") ?? "https://oauth2.googleapis.com/token")
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["grant_type"] = "refresh_token", ["refresh_token"] = refresh, ["client_id"] = client, ["client_secret"] = secret,
                    }),
                };
                using var rep = await _http.CreateClient(NomClient).SendAsync(req, ct);
                if (!rep.IsSuccessStatusCode) throw new HttpRequestException("jeton Google refusé", null, rep.StatusCode);
                using var doc = await JsonDocument.ParseAsync(await rep.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                var jeton = Texte(doc.RootElement, "access_token") ?? throw new InvalidOperationException("access_token absent");
                var duree = Entier(doc.RootElement, "expires_in") ?? 3600;
                _jetonGoogle = (jeton, _maintenant().AddSeconds(Math.Max(60, duree - 120)));
                return (null, jeton);
            }
            return (Conf("Youtube:CleApi")!, null);
        }

        /// <summary>Durée ISO 8601 (« PT45S ») → secondes ; illisible → null.</summary>
        public static int? DureeIso(string? iso)
        {
            if (string.IsNullOrWhiteSpace(iso)) return null;
            try { return (int)Math.Round(XmlConvert.ToTimeSpan(iso).TotalSeconds); } catch (FormatException) { return null; }
        }

        /// <summary>
        /// YouTube Data v3 : la chaîne (abonnés, vidéos, vues totales) et les vidéos des 90 derniers jours (vues, j'aime,
        /// commentaires). Le type short/video d'une vidéo DÉJÀ connue ne change pas (fusion) ; une vidéo nouvelle prend la
        /// règle de repli du collecteur (≤ 180 s ET « #Shorts » dans le titre).
        /// </summary>
        private async Task<CorpsReleves> LireYoutubeAsync(CancellationToken ct)
        {
            var (cle, bearer) = await AccesYoutubeAsync(ct);
            var api = Conf("Youtube:HoteApi") ?? "https://www.googleapis.com/youtube/v3";
            var filtreChaine = bearer is null && Conf("Youtube:IdChaine") is { } idc ? $"id={Uri.EscapeDataString(idc)}" : "mine=true";
            var maintenant = _maintenant();
            var jour = JourParis(maintenant);

            using var chaines = await GetAsync($"{api}/channels?part=snippet,statistics,contentDetails&{filtreChaine}", ct, bearer, cle);
            var chaine = chaines.RootElement.GetProperty("items").EnumerateArray().First();
            var idChaine = Texte(chaine, "id")!;
            var stats = chaine.GetProperty("statistics");
            var uploads = chaine.GetProperty("contentDetails").GetProperty("relatedPlaylists").GetProperty("uploads").GetString()!;
            var titreChaine = chaine.GetProperty("snippet") is var sn ? Texte(sn, "customUrl") ?? Texte(sn, "title") : null;

            using var liste = await GetAsync($"{api}/playlistItems?part=contentDetails&maxResults=50&playlistId={Uri.EscapeDataString(uploads)}", ct, bearer, cle);
            var ids = liste.RootElement.GetProperty("items").EnumerateArray()
                .Select(i => Texte(i.GetProperty("contentDetails"), "videoId")).Where(v => v is not null).ToList();

            var elements = new List<ElementEntrant>();
            var releves = new List<ReleveEntrant>();
            if (ids.Count > 0)
            {
                using var videos = await GetAsync($"{api}/videos?part=snippet,statistics,contentDetails&id={string.Join(',', ids)}", ct, bearer, cle);
                foreach (var v in videos.RootElement.GetProperty("items").EnumerateArray())
                {
                    var idv = Texte(v, "id")!;
                    var snip = v.GetProperty("snippet");
                    var publie = DateHeureSouple.Lire(Texte(snip, "publishedAt"));
                    if (publie is { } p && (maintenant - p).TotalDays > Controllers.ReseauxController.JoursYoutube) continue;
                    var titre = Texte(snip, "title");
                    var duree = DureeIso(Texte(v.GetProperty("contentDetails"), "duration"));
                    var st = v.GetProperty("statistics");
                    var miniatures = snip.TryGetProperty("thumbnails", out var th) && th.TryGetProperty("medium", out var md) ? Texte(md, "url") : null;
                    elements.Add(new ElementEntrant
                    {
                        Type = duree is <= 180 && (titre ?? "").Contains("#shorts", StringComparison.OrdinalIgnoreCase) ? "short" : "video",
                        IdExterne = idv, Nom = titre, Statut = "PUBLIE", Lien = $"https://www.youtube.com/watch?v={idv}",
                        VignetteUrl = miniatures, PublieLe = publie, Cumule = true,
                    });
                    releves.Add(new ReleveEntrant
                    {
                        IdExterne = idv, Jour = jour, Vues = Entier(st, "viewCount"), Jaime = Entier(st, "likeCount"), Commentaires = Entier(st, "commentCount"),
                        Autres = duree is { } ds ? Objet(new { duree_s = ds, live = true }) : Objet(new { live = true }),
                    });
                }
            }

            return new CorpsReleves
            {
                Version = 1, Reseau = "youtube", Source = "site-live",
                Compte = new CompteEntrant { IdExterne = idChaine, Nom = titreChaine },
                Elements = elements, Releves = releves,
                ComptesJour =
                [
                    new CompteJourEntrant
                    {
                        Jour = jour, Abonnes = Entier(stats, "subscriberCount"), Publications = (int?)Entier(stats, "videoCount"),
                        Autres = Entier(stats, "viewCount") is { } vt ? Objet(new { vues_totales = vt }) : null,
                    },
                ],
            };
        }

        /* ------------------------------------------------------------------ PUBS META */

        /// <summary>Valeur d'une action Meta (<c>actions[]</c>), premier type trouvé dans l'ordre donné ; absente → null.</summary>
        public static long? Action(JsonElement ligne, params string[] types)
        {
            if (!ligne.TryGetProperty("actions", out var actions) || actions.ValueKind != JsonValueKind.Array) return null;
            foreach (var t in types)
                foreach (var a in actions.EnumerateArray())
                    if (Texte(a, "action_type") == t && Entier(a, "value") is { } v) return v;
            return null;
        }

        /// <summary>
        /// Meta Ads : les chiffres DU JOUR (jour de Paris) de chaque pub qui a diffusé aujourd'hui, ET (Camara, 08/12/2026)
        /// la liste des pubs avec leur STATUT, leur ensemble et leur campagne : une pub coupée ou importée chez Meta se voit
        /// dès « Actualiser », sans attendre le relevé planifié (toutes les 6 h). Les jours précédents restent ceux du relevé.
        /// </summary>
        private async Task<CorpsReleves> LireMetaAdsAsync(CancellationToken ct)
        {
            var compte = Conf("MetaAds:IdCompte")!;
            if (!compte.StartsWith("act_", StringComparison.Ordinal)) compte = $"act_{compte}";
            var jeton = Conf("MetaAds:Jeton") ?? Conf("Meta:Jeton")!;
            var jour = JourParis(_maintenant());
            var j = jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var plage = Uri.EscapeDataString($"{{\"since\":\"{j}\",\"until\":\"{j}\"}}");

            // Les deux lectures en parallèle : le délai maximal (8 s) couvre l'ensemble.
            var lectureChiffres = GetAsync($"{Graph}/{compte}/insights?level=ad&time_range={plage}&limit=500"
                + $"&fields=ad_id,ad_name,adset_id,spend,impressions,reach,clicks,inline_link_clicks,actions", ct, jeton);
            var lecturePubs = LirePubsMetaAsync($"{Graph}/{compte}/ads?limit=500"
                + "&fields=id,name,effective_status,adset{id,name,effective_status,campaign{id,name,effective_status}}", ct, jeton);
            using var doc = await lectureChiffres;
            var (pages, avertissement) = await lecturePubs;
            if (avertissement is not null) _avertissementLecture["meta_ads"] = avertissement;

            // LA STRUCTURE D'ABORD, parents avant enfants (campagne → ensemble → pub) : l'enregistrement rattache un
            // élément à son parent déjà rencontré dans le même envoi.
            var campagnes = new Dictionary<string, ElementEntrant>();
            var ensembles = new Dictionary<string, ElementEntrant>();
            var pubsListees = new Dictionary<string, ElementEntrant>();
            foreach (var a in pages.SelectMany(pg => pg.RootElement.GetProperty("data").EnumerateArray()))
            {
                var id = Texte(a, "id");
                if (id is null) continue;
                string? idEnsemble = null;
                if (a.TryGetProperty("adset", out var es) && Texte(es, "id") is { } ide)
                {
                    idEnsemble = ide;
                    string? idCampagne = null;
                    if (es.TryGetProperty("campaign", out var ca) && Texte(ca, "id") is { } idc)
                    {
                        idCampagne = idc;
                        campagnes.TryAdd(idc, new ElementEntrant { Type = "campagne", IdExterne = idc, Nom = Texte(ca, "name"), Statut = Texte(ca, "effective_status") });
                    }
                    ensembles.TryAdd(ide, new ElementEntrant { Type = "ensemble", IdExterne = ide, ParentIdExterne = idCampagne, Nom = Texte(es, "name"), Statut = Texte(es, "effective_status") });
                }
                pubsListees[id] = new ElementEntrant { Type = "pub", IdExterne = id, ParentIdExterne = idEnsemble, Nom = Texte(a, "name"), Statut = Texte(a, "effective_status") };
            }

            foreach (var pg in pages) pg.Dispose();

            var elements = new List<ElementEntrant>();
            elements.AddRange(campagnes.Values);
            elements.AddRange(ensembles.Values);
            elements.AddRange(pubsListees.Values);
            var releves = new List<ReleveEntrant>();
            foreach (var l in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                var id = Texte(l, "ad_id");
                if (id is null) continue;
                if (!pubsListees.ContainsKey(id))
                    elements.Add(new ElementEntrant { Type = "pub", IdExterne = id, ParentIdExterne = Texte(l, "adset_id"), Nom = Texte(l, "ad_name") });
                releves.Add(new ReleveEntrant
                {
                    IdExterne = id, Jour = jour, Depense = Nombre(l, "spend"), Impressions = Entier(l, "impressions"), Portee = Entier(l, "reach"),
                    Clics = Entier(l, "clicks"), ClicsLien = Entier(l, "inline_link_clicks"), Vues3s = Action(l, "video_view"),
                    EssaisMeta = (int?)Action(l, "start_trial_website", "offsite_conversion.fb_pixel_start_trial", "start_trial_total"),
                    AbonnementsMeta = (int?)Action(l, "subscribe_website", "offsite_conversion.fb_pixel_subscribe", "subscribe_total"),
                    Autres = Objet(new { live = true }),
                });
            }

            return new CorpsReleves
            {
                Version = 1, Reseau = "meta_ads", Source = "site-live",
                Compte = new CompteEntrant { IdExterne = compte },
                Elements = elements, Releves = releves, ComptesJour = [],
            };
        }

        public const string PubsIndisponibles = "liste des pubs Meta indisponible : statuts et structure du dernier relevé";

        /// <summary>
        /// La LISTE DES PUBS (/ads), page par page (<c>paging.next</c>, au plus <see cref="PagesPubsMax"/> pages de 500).
        /// Son échec ne fait plus tomber tout le live Meta (09/12/2026) : les chiffres du jour (/insights) passent quand
        /// même, la structure et les statuts restent ceux du dernier relevé, et l'écran le dit. Une page suivante en échec
        /// garde les pages déjà lues (liste incomplète, signalée). Le délai global reste celui de l'appelant.
        /// </summary>
        private async Task<(List<JsonDocument> Pages, string? Avertissement)> LirePubsMetaAsync(string url, CancellationToken ct, string jeton)
        {
            var pages = new List<JsonDocument>();
            string? suivante = url;
            try
            {
                while (suivante is not null)
                {
                    if (pages.Count >= PagesPubsMax)
                        return (pages, $"liste des pubs Meta tronquée à {PagesPubsMax * 500} pubs");
                    var page = await GetAsync(suivante, ct, jeton);
                    pages.Add(page);
                    if (!page.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                        throw new JsonException("réponse /ads sans data");
                    suivante = page.RootElement.TryGetProperty("paging", out var pg) && Texte(pg, "next") is { } n
                        && n.StartsWith(Graph, StringComparison.Ordinal) ? n : null;
                }
                return (pages, null);
            }
            catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or JsonException or InvalidOperationException or OperationCanceledException)
            {
                // jamais l'URL (paging.next peut porter un jeton) : seulement le type et le code
                _logger.LogWarning("Réseaux en direct meta_ads : /ads en échec ({Type} {Code}), chiffres du jour seuls.", e.GetType().Name, (e as HttpRequestException)?.StatusCode);
                var valides = pages.Where(p => p.RootElement.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Array).ToList();
                foreach (var p in pages.Except(valides)) p.Dispose();
                var code = (e as HttpRequestException)?.StatusCode is { } sc ? $" (code {(int)sc})" : "";
                return (valides, valides.Count == 0 ? PubsIndisponibles + code : $"liste des pubs Meta incomplète{code}");
            }
        }
    }
}
