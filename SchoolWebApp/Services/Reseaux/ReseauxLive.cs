using Microsoft.Extensions.DependencyInjection;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Xml;

namespace SchoolWebApp.Api.Services.Reseaux
{
    /// <summary>Ce que l'écran reçoit après un clic sur un onglet (direct, cache ou repli sur le dernier relevé).</summary>
    public sealed record EtatLive(string Etat, DateTime? ReleveLe, string? Raison = null, int Ecrits = 0);

    /// <summary>Réponse Meta en 200 mais vide ou sans tableau « data » (11/12/2026) : repli avec un message clair.</summary>
    public sealed class ReponseMetaIllisibleException() : Exception("réponse Meta vide ou sans data");

    /// <summary>
    /// RÉSEAUX EN DIRECT (08/12/2026, Min's 5706/5708) : au clic sur l'onglet Instagram / YouTube / Pubs Meta, le site lit
    /// tout de suite les chiffres de la plateforme et les range en base comme un relevé du collecteur (même service
    /// <see cref="ReseauxReleves"/>, mode fusion : une valeur non lue garde celle du dernier relevé). Les écrans existants
    /// n'ont qu'à se recharger. DIRECT COMPLET (10/12/2026, Min's 6089, plus de relevé programmé) : insights Instagram +
    /// stories, YouTube Analytics (niveau 2), Pubs Meta J-6 → J jour par jour + jours jamais fermés de la période.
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
        /// <summary>
        /// ROTATION (Omar, 10/12) : par réseau, les éléments dont le complément (insights, Analytics) a été COUPÉ par le budget
        /// au dernier clic. Ils passent EN TÊTE au clic suivant : un gros compte finit par tout relire, au lieu de toujours
        /// relire les mêmes premiers éléments.
        /// </summary>
        private readonly ConcurrentDictionary<string, HashSet<string>> _coupes = new();
        /// <summary>Short ou vidéo, déjà tranché par youtube.com/shorts/ID (ne change pas) : un seul appel par vidéo et par démarrage.</summary>
        private readonly ConcurrentDictionary<string, bool> _shorts = new();

        /// <summary>Les éléments coupés au dernier clic d'abord, l'ordre d'origine ensuite (tri stable).</summary>
        public List<T> CoupesDAbord<T>(string reseau, IEnumerable<T> elements, Func<T, string?> id)
        {
            var coupes = _coupes.TryGetValue(reseau, out var c) ? c : [];
            return elements.OrderBy(e => id(e) is { } i && coupes.Contains(i) ? 0 : 1).ToList();
        }

        private void RetenirCoupes(string reseau, IEnumerable<string> ids) => _coupes[reseau] = ids.ToHashSet();

        public ReseauxLive(IHttpClientFactory http, IConfiguration config, ILogger<ReseauxLive> logger, Func<DateTime>? maintenant = null)
        {
            _http = http;
            _config = config;
            _logger = logger;
            _maintenant = maintenant ?? (() => DateTime.UtcNow);
        }

        private string? Conf(string cle) => _config[$"Reseaux:Live:{cle}"] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        private int ConfInt(string cle, int defaut) => int.TryParse(Conf(cle), out var v) && v > 0 ? v : defaut;
        /// <summary>L'heure du service (UTC), la même que celle des lectures (tests : horloge simulée).</summary>
        public DateTime Maintenant => _maintenant();
        public int CacheSecondes => ConfInt("CacheSecondes", 90);
        public int DelaiSecondes => ConfInt("DelaiSecondes", 8);
        /// <summary>
        /// Délai TOTAL de l'onglet, compléments compris (insights Instagram, YouTube Analytics) : au-delà, les chiffres de base
        /// (lus dans <see cref="DelaiSecondes"/>) partent quand même avec les compléments déjà arrivés, et l'écran le dit.
        /// 12 s par défaut : sous le délai de 15 s de l'écran.
        /// </summary>
        public int DelaiCompletSecondes => Math.Max(DelaiSecondes, ConfInt("DelaiCompletSecondes", 12));
        /// <summary>Appels simultanés au plus pour les compléments (un par média / vidéo) : jamais de rafale sur la plateforme.</summary>
        public const int AppelsParallelesMax = 6;
        /// <summary>Pubs Meta : jours rattrapés au plus en arrière (période de l'écran jamais relevée).</summary>
        public const int JoursMetaMax = 90;
        /// <summary>
        /// Pubs Meta : jours TOUJOURS relus à chaque clic (J-6 → J), comme le relevé programmé : Meta attribue un essai
        /// jusqu'à 7 jours après le clic sur la pub, les chiffres d'un jour bougent donc pendant 7 jours (Omar, 10/12).
        /// Même requête (une seule time_range), même coût.
        /// </summary>
        public const int JoursMetaToujours = 7;
        /// <summary>Pages de 500 lignes de chiffres Meta suivies au plus.</summary>
        public const int PagesChiffresMax = 20;
        private readonly ConcurrentDictionary<string, DateOnly> _depuisLu = new();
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
        /// <param name="depuis">Pubs Meta : 1er jour à (re)lire si la période de l'écran a des jours jamais « fermés » ;
        /// null = J-6 → J seulement. Un <paramref name="depuis"/> plus ancien que la dernière lecture passe outre le cache.</param>
        public async Task<EtatLive> ActualiserAsync(string reseau, Func<CorpsReleves, Task<int>> enregistrer, bool forcer, CancellationToken ct, DateOnly? depuis = null)
        {
            if (!Reseaux.Contains(reseau)) return new EtatLive("repli", null, "Réseau sans lecture en direct.");
            if (Manque(reseau) is { } manque) return new EtatLive("repli", null, $"Lecture en direct pas encore configurée ({manque}).");

            var verrou = _verrous.GetOrAdd(reseau, _ => new SemaphoreSlim(1, 1));
            await verrou.WaitAsync(ct);
            try
            {
                // « Actualiser » (forcer) passe outre le cache, mais jamais plus d'un appel toutes les 15 s par réseau.
                var fenetre = forcer ? Math.Min(15, CacheSecondes) : CacheSecondes;
                var plusAncien = depuis is { } dp && (!_depuisLu.TryGetValue(reseau, out var lu) || dp < lu);
                if (!plusAncien && _derniereReussite.TryGetValue(reseau, out var d) && (_maintenant() - d).TotalSeconds < fenetre)
                    return new EtatLive("cache", d, _avertissement.GetValueOrDefault(reseau));
                // Après un échec aussi : pas de nouvel appel avant 15 s (quotas des plateformes), on redonne le même repli.
                if (_dernierEchec.TryGetValue(reseau, out var echec) && (_maintenant() - echec.Le).TotalSeconds < Math.Min(15, CacheSecondes))
                    return new EtatLive("repli", null, echec.Message);

                using var delai = CancellationTokenSource.CreateLinkedTokenSource(ct);
                delai.CancelAfter(TimeSpan.FromSeconds(DelaiSecondes));
                // compléments (insights, Analytics) : budget à part, plus long ; à son terme on garde ce qui est arrivé
                using var complet = CancellationTokenSource.CreateLinkedTokenSource(ct);
                complet.CancelAfter(TimeSpan.FromSeconds(DelaiCompletSecondes));
                CorpsReleves corps;
                _avertissementLecture.TryRemove(reseau, out _);
                try
                {
                    corps = reseau switch
                    {
                        "instagram" => await LireInstagramAsync(delai.Token, complet.Token),
                        "youtube" => await LireYoutubeAsync(delai.Token, complet.Token),
                        _ => await LireMetaAdsAsync(delai.Token, depuis),
                    };
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    _logger.LogWarning("Réseaux en direct {Reseau} : délai de {Delai} s dépassé, repli sur le dernier relevé.", reseau, DelaiSecondes);
                    return Echec(reseau, $"{Libelle(reseau)} n’a pas répondu en {DelaiSecondes} s.");
                }
                catch (Exception e) when (reseau == "meta_ads" && e is ReponseMetaIllisibleException or JsonException)
                {
                    // (11/12/2026) Meta répond 200 mais vide / illisible : ce n'est pas un refus, on le dit tel quel
                    _logger.LogWarning("Réseaux en direct meta_ads : réponse vide ou illisible ({Type}), repli.", e.GetType().Name);
                    return Echec(reseau, MetaReponseIllisible);
                }
                catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
                {
                    // jamais l'URL (elle peut porter un jeton) : seulement le type et le code
                    _logger.LogWarning("Réseaux en direct {Reseau} : échec ({Type} {Code}), repli.", reseau, e.GetType().Name, (e as HttpRequestException)?.StatusCode);
                    return Echec(reseau, $"{Libelle(reseau)} a refusé la lecture en direct{((e as HttpRequestException)?.StatusCode is { } sc ? $" (code {(int)sc})" : "")}.");
                }
                catch (Exception e) when (reseau == "meta_ads" && !ct.IsCancellationRequested)
                {
                    // (11/12/2026) filet Meta : toute autre réponse inattendue donne un repli propre, jamais une erreur 500
                    _logger.LogWarning("Réseaux en direct meta_ads : réponse inattendue ({Type}), repli.", e.GetType().Name);
                    return Echec(reseau, MetaReponseInattendue);
                }

                corps.ReleveLe = _maintenant();
                var ecrits = await enregistrer(corps);
                // -1 : le compte lu n'est pas celui que le collecteur a déjà rangé (mauvais identifiant en configuration) :
                // rien d'écrit, jamais de compte fantôme créé par un clic.
                if (ecrits < 0) return new EtatLive("repli", null, $"Le compte {Libelle(reseau)} lu en direct n’est pas celui des relevés (vérifier la configuration).");
                _derniereReussite[reseau] = corps.ReleveLe.Value;
                // 1er jour couvert par cette lecture : un clic sur une période plus ancienne relira malgré le cache
                if (reseau == "meta_ads") _depuisLu[reseau] = DebutMeta(JourParis(corps.ReleveLe.Value), depuis);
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

        /// <summary>Réponse d'une plateforme lue même en erreur : code Meta (<c>error.code</c>) et message, pour décider (droit manquant, mesure refusée…).</summary>
        private sealed record Reponse(JsonDocument? Doc, HttpStatusCode Statut, int? Code, string Message) : IDisposable
        {
            public void Dispose() => Doc?.Dispose();
        }

        /// <summary>Comme <see cref="GetAsync"/>, mais une erreur HTTP ne lève pas : son code et son message sont rendus.</summary>
        private async Task<Reponse> EssayerGetAsync(string url, CancellationToken ct, string? bearer = null)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (bearer is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            using var rep = await _http.CreateClient(NomClient).SendAsync(req, ct);
            var texte = await rep.Content.ReadAsStringAsync(ct);
            if (rep.IsSuccessStatusCode) return new Reponse(JsonDocument.Parse(texte), rep.StatusCode, null, "");
            int? code = null;
            var message = "";
            try
            {
                using var e = JsonDocument.Parse(texte);
                if (e.RootElement.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
                {
                    code = (int?)Entier(err, "code");
                    message = Texte(err, "message") ?? "";
                    // Google : la raison détaillée (accessNotConfigured…) est dans errors[0].reason ou details[].reason
                    message += " " + err.GetRawText(); // Google : la raison (accessNotConfigured…) est dans errors[]/details[]
                }
            }
            catch (JsonException) { }
            return new Reponse(null, rep.StatusCode, code, message);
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

        /// <summary>Mesures demandées par type (doc Meta « IG Media Insights », v22+), comme le collecteur du VPS.</summary>
        public static readonly Dictionary<string, string[]> MesuresIg = new()
        {
            ["post"] = ["views", "reach", "likes", "comments", "saved", "shares", "total_interactions", "follows", "profile_visits"],
            ["carrousel"] = ["views", "reach", "likes", "comments", "saved", "shares", "total_interactions"],
            ["reel"] = ["views", "reach", "likes", "comments", "saved", "shares", "total_interactions", "ig_reels_avg_watch_time", "ig_reels_video_view_total_time"],
            ["story"] = ["views", "reach", "replies", "shares", "total_interactions", "follows", "profile_visits"],
        };

        private const string ChampsMediaIg = "id,caption,media_type,media_product_type,like_count,comments_count,permalink,thumbnail_url,media_url,timestamp";

        /// <summary>Droit absent (Meta : code 10, ou 200 à 299).</summary>
        public static bool RefusDroit(int? code) => code is 10 or (>= 200 and <= 299);

        /// <summary>
        /// Insights d'UN média. Mesure refusée pour ce type (erreur 100) → relance sans elle (au plus 4 essais) et mémorisée
        /// pour les autres médias du même type. Rend « ok » + valeurs, « droit_manquant » ou « indisponible ».
        /// </summary>
        private async Task<(Dictionary<string, decimal>? Valeurs, string Etat)> InsightsMediaAsync(string id, string type, string jeton,
            ConcurrentDictionary<string, byte> retirees, CancellationToken ct)
        {
            var mesures = MesuresIg[type].Where(m => !retirees.ContainsKey($"{type}:{m}")).ToList();
            for (var n = 0; mesures.Count > 0 && n < 4; n++)
            {
                using var rep = await EssayerGetAsync($"{Graph}/{id}/insights?metric={string.Join(',', mesures)}", ct, jeton);
                if (rep.Doc is { } doc)
                {
                    var valeurs = new Dictionary<string, decimal>();
                    if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                        foreach (var d in data.EnumerateArray())
                        {
                            if (Texte(d, "name") is not { } nom) continue;
                            decimal? v = d.TryGetProperty("values", out var vs) && vs.ValueKind == JsonValueKind.Array && vs.GetArrayLength() > 0 ? Nombre(vs[0], "value") : null;
                            v ??= d.TryGetProperty("total_value", out var tv) ? Nombre(tv, "value") : null;
                            valeurs[nom] = v ?? 0;
                        }
                    return (valeurs, "ok");
                }
                if (RefusDroit(rep.Code)) return (null, "droit_manquant");
                if (rep.Code != 100) throw new HttpRequestException("insights refusés", null, rep.Statut);
                var msg = rep.Message;
                bool Cite(string texte, string m) => System.Text.RegularExpressions.Regex.IsMatch(texte, $@"\b{m}\b");
                var accepte = msg.IndexOf("must be one of", StringComparison.OrdinalIgnoreCase);
                var refus = accepte >= 0 ? mesures.Where(m => !Cite(msg[accepte..], m)).ToList() : mesures.Where(m => Cite(msg, m)).ToList();
                if (refus.Count == 0)
                {
                    if (mesures.Count == 1 || System.Text.RegularExpressions.Regex.IsMatch(msg, "2108006|before", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return (null, "indisponible");
                    refus = [mesures[^1]]; // message muet : on retire la plus spécifique (fin de liste)
                }
                foreach (var m in refus) retirees.TryAdd($"{type}:{m}", 0);
                mesures = mesures.Except(refus).ToList();
            }
            return (null, "indisponible");
        }

        /// <summary>
        /// Instagram Graph : le compte (abonnés, nombre de publications), ses médias des 90 derniers jours ET (10/12/2026, Min's
        /// 6089) les stories en cours, puis les INSIGHTS de chaque média (vues, portée, enregistrements, partages, durée
        /// moyenne…), au plus <see cref="AppelsParallelesMax"/> à la fois. Les insights ont leur propre budget
        /// (<paramref name="ctComplet"/>) : s'il est dépassé, les chiffres publics partent quand même (les insights manquants
        /// gardent la valeur du dernier relevé). Droit instagram_manage_insights absent : « droit_manquant », comme le collecteur.
        /// </summary>
        private async Task<CorpsReleves> LireInstagramAsync(CancellationToken ct, CancellationToken ctComplet)
        {
            var id = Conf("Instagram:IdCompte")!;
            var jeton = Conf("Instagram:Jeton") ?? Conf("Meta:Jeton")!;
            var maintenant = _maintenant();
            var jour = JourParis(maintenant);

            var lectureCompte = GetAsync($"{Graph}/{id}?fields=username,followers_count,follows_count,media_count", ct, jeton);
            var lectureMedias = GetAsync($"{Graph}/{id}/media?fields={ChampsMediaIg}&limit=100", ct, jeton);
            var lectureStories = EssayerGetAsync($"{Graph}/{id}/stories?fields={ChampsMediaIg}&limit=50", ct, jeton);
            using var compte = await lectureCompte;
            using var medias = await lectureMedias;
            using var stories = await lectureStories;
            var avertissements = new List<string>();
            if (stories.Doc is null) avertissements.Add($"stories Instagram non lues (code {(int)stories.Statut})");

            var liste = new List<(JsonElement M, bool Story)>();
            foreach (var m in medias.RootElement.GetProperty("data").EnumerateArray())
                if (DateHeureSouple.Lire(Texte(m, "timestamp")) is not { } p || (maintenant - p).TotalDays <= 90) liste.Add((m, false));
            if (stories.Doc?.RootElement.TryGetProperty("data", out var ds) == true && ds.ValueKind == JsonValueKind.Array)
                foreach (var m in ds.EnumerateArray()) liste.Add((m, true));

            static string TypeIg(JsonElement m, bool story) =>
                story || Texte(m, "media_product_type") == "STORY" ? "story" : Texte(m, "media_product_type") == "REELS" ? "reel"
                : Texte(m, "media_type") == "CAROUSEL_ALBUM" ? "carrousel" : "post";

            // LES INSIGHTS, en parallèle borné, avec leur budget
            var insights = new ConcurrentDictionary<string, (Dictionary<string, decimal>? Valeurs, string Etat)>();
            var retirees = new ConcurrentDictionary<string, byte>();
            var droitManquant = false;
            var echecs = 0;
            using (var file = new SemaphoreSlim(AppelsParallelesMax))
            {
                var taches = CoupesDAbord("instagram", liste, x => Texte(x.M, "id")).Where(x => Texte(x.M, "id") is not null).Select(async x =>
                {
                    var idm = Texte(x.M, "id")!;
                    await file.WaitAsync(ctComplet);
                    try
                    {
                        if (Volatile.Read(ref droitManquant)) { insights[idm] = (null, "droit_manquant"); return; }
                        var r = await InsightsMediaAsync(idm, TypeIg(x.M, x.Story), jeton, retirees, ctComplet);
                        if (r.Etat == "droit_manquant") Volatile.Write(ref droitManquant, true); // inutile de redemander pour chaque média
                        insights[idm] = r;
                    }
                    catch (Exception e) when (e is HttpRequestException or JsonException) { Interlocked.Increment(ref echecs); }
                    finally { file.Release(); }
                }).ToList();
                try { await Task.WhenAll(taches); }
                catch (OperationCanceledException) when (ctComplet.IsCancellationRequested) { } // budget écoulé : on garde ce qui est arrivé
            }
            var manquants = liste.Count(x => Texte(x.M, "id") is { } i && !insights.ContainsKey(i)) - echecs;
            // les échecs (refus) ne sont pas « coupés » : seuls les médias jamais atteints passent en tête au prochain clic
            if (ctComplet.IsCancellationRequested)
                RetenirCoupes("instagram", liste.Select(x => Texte(x.M, "id")).OfType<string>().Where(i => !insights.ContainsKey(i)));
            else RetenirCoupes("instagram", []);
            if (droitManquant) avertissements.Add("insights Instagram : droit instagram_manage_insights manquant (j’aime et commentaires seulement)");
            else if (manquants > 0) avertissements.Add($"insights Instagram partiels (délai de {DelaiCompletSecondes} s) : {manquants} média(s) gardent le dernier relevé");
            if (echecs > 0) avertissements.Add($"insights Instagram refusés pour {echecs} média(s)");

            var elements = new List<ElementEntrant>();
            var releves = new List<ReleveEntrant>();
            foreach (var (m, estStory) in liste)
            {
                var idm = Texte(m, "id");
                if (idm is null) continue;
                var type = TypeIg(m, estStory);
                var produit = Texte(m, "media_product_type") ?? (estStory ? "STORY" : null);
                var typeMedia = Texte(m, "media_type");
                var legende = Texte(m, "caption");
                elements.Add(new ElementEntrant
                {
                    Type = type, IdExterne = idm, Nom = NomIg(legende, type, Texte(m, "timestamp")),
                    Statut = type == "story" ? "EN_COURS" : "PUBLIE", Lien = Texte(m, "permalink"),
                    VignetteUrl = Texte(m, "thumbnail_url") ?? (typeMedia == "VIDEO" ? null : Texte(m, "media_url")),
                    PublieLe = DateHeureSouple.Lire(Texte(m, "timestamp")), Cumule = true,
                });
                var (v, etat) = insights.TryGetValue(idm, out var ins) ? ins : (null, (string?)null);
                long? Val(string k) => v is not null && v.TryGetValue(k, out var x) ? (long)Math.Round(x) : null;
                var autres = new Dictionary<string, object?>
                {
                    ["media_type"] = typeMedia, ["media_product_type"] = produit, ["live"] = true,
                    ["total_interactions"] = Val("total_interactions"), ["follows"] = Val("follows"), ["profile_visits"] = Val("profile_visits"),
                    ["replies"] = Val("replies"), ["ig_reels_video_view_total_time_ms"] = Val("ig_reels_video_view_total_time"),
                    ["insights"] = etat,
                };
                foreach (var k in autres.Where(kv => kv.Value is null).Select(kv => kv.Key).ToList()) autres.Remove(k);
                releves.Add(new ReleveEntrant
                {
                    IdExterne = idm, Jour = jour, Portee = Val("reach"), Vues = Val("views"),
                    // story : pas de j'aime/commentaires publics
                    Jaime = Val("likes") ?? (type == "story" ? null : Entier(m, "like_count")),
                    Commentaires = Val("comments") ?? (type == "story" ? null : Entier(m, "comments_count")),
                    Enregistrements = Val("saved"), Partages = Val("shares"),
                    DureeMoyenneVueMs = Val("ig_reels_avg_watch_time") is { } dm ? (int)Math.Min(dm, int.MaxValue) : null,
                    Autres = Objet(autres),
                });
            }
            if (avertissements.Count > 0) _avertissementLecture["instagram"] = string.Join(" ; ", avertissements);

            var c = compte.RootElement;
            return new CorpsReleves
            {
                Version = 1, Reseau = "instagram", Source = "site-live",
                Compte = new CompteEntrant { IdExterne = id, Nom = Texte(c, "username") is { } u ? $"@{u}" : null },
                Elements = elements, Releves = releves,
                ComptesJour =
            [
                new CompteJourEntrant
                {
                    Jour = jour, Abonnes = Entier(c, "followers_count"), Publications = (int?)Entier(c, "media_count"),
                    Autres = Entier(c, "follows_count") is { } ab ? Objet(new { abonnements = ab }) : null,
                },
            ],
            };
        }

        /// <summary>Nom d'un média Instagram comme le collecteur : légende sur une ligne (120 caractères), sinon « reel du 2026-12-08 ».</summary>
        public static string NomIg(string? legende, string type, string? timestamp)
        {
            var l = System.Text.RegularExpressions.Regex.Replace(legende ?? "", @"\s+", " ").Trim();
            if (l.Length > 120) l = l[..120];
            return l.Length > 0 ? l : $"{type} du {(timestamp is { Length: >= 10 } t ? t[..10] : "?")}";
        }

        /// <summary>Statut d'une vidéo YouTube comme le collecteur (part=status) : programmée, publique, non répertoriée, privée.</summary>
        public static string StatutYt(JsonElement v)
        {
            if (!v.TryGetProperty("status", out var st)) return "PUBLIE"; // statut non lu : vidéo de la liste publique des envois
            var confid = Texte(st, "privacyStatus");
            if (Texte(st, "publishAt") is not null && confid == "private") return "PROGRAMME";
            return confid switch { "public" => "PUBLIE", "unlisted" => "NON_REPERTORIE", "private" => "PRIVE", _ => "INCONNU" };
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
        /// commentaires). Le type short/video d'une vidéo DÉJÀ connue ne change pas (fusion) ; une vidéo nouvelle est tranchée
        /// par youtube.com/shorts/ID (<see cref="TrancherShortsAsync"/>), sinon par la règle de repli du collecteur
        /// (≤ 180 s ET « #Shorts » dans le titre).
        /// </summary>
        private async Task<CorpsReleves> LireYoutubeAsync(CancellationToken ct, CancellationToken ctComplet)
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
            Task verifShorts = Task.CompletedTask;
            if (ids.Count > 0)
            {
                using var videos = await GetAsync($"{api}/videos?part=snippet,statistics,contentDetails,status&id={string.Join(',', ids)}", ct, bearer, cle);
                // Short ou vidéo : youtube.com/shorts/ID (le journal youtube.jsonl n'existe que sur le VPS), dans le budget
                // des compléments ; pas de réponse claire → règle de repli. Lancé ici, attendu après YouTube Analytics.
                var aTrancher = videos.RootElement.GetProperty("items").EnumerateArray().Select(v => Texte(v, "id")).OfType<string>().ToList();
                verifShorts = TrancherShortsAsync(aTrancher, ctComplet);
                foreach (var v in videos.RootElement.GetProperty("items").EnumerateArray())
                {
                    var idv = Texte(v, "id")!;
                    var snip = v.GetProperty("snippet");
                    // vidéo programmée : la date de mise en ligne prévue (comme le collecteur)
                    var programme = StatutYt(v) == "PROGRAMME" ? Texte(v.GetProperty("status"), "publishAt") : null;
                    var publie = DateHeureSouple.Lire(programme ?? Texte(snip, "publishedAt"));
                    if (publie is { } p && (maintenant - p).TotalDays > Controllers.ReseauxController.JoursYoutube) continue;
                    var titre = Texte(snip, "title");
                    var duree = DureeIso(Texte(v.GetProperty("contentDetails"), "duration"));
                    var st = v.GetProperty("statistics");
                    var miniatures = snip.TryGetProperty("thumbnails", out var th)
                        ? new[] { "medium", "high", "default", "standard", "maxres" }.Select(k => th.TryGetProperty(k, out var t) ? Texte(t, "url") : null).FirstOrDefault(u => u is not null)
                        : null;
                    elements.Add(new ElementEntrant
                    {
                        Type = duree is <= 180 && (titre ?? "").Contains("#shorts", StringComparison.OrdinalIgnoreCase) ? "short" : "video",
                        IdExterne = idv, Nom = titre, Statut = StatutYt(v), Lien = $"https://www.youtube.com/watch?v={idv}",
                        VignetteUrl = miniatures, PublieLe = publie, Cumule = true,
                    });
                    releves.Add(new ReleveEntrant
                    {
                        IdExterne = idv, Jour = jour, Vues = Entier(st, "viewCount"), Jaime = Entier(st, "likeCount"), Commentaires = Entier(st, "commentCount"),
                        Autres = Objet(new Dictionary<string, object?> { ["duree_s"] = duree, ["favoris"] = Entier(st, "favoriteCount"), ["live"] = true }
                            .Where(kv => kv.Value is not null).ToDictionary(kv => kv.Key, kv => kv.Value)),
                    });
                }
            }

            var (niveau2, videosJour, chaineJour) = await LireYoutubeAnalyticsAsync(bearer, jour, elements, ctComplet);
            await verifShorts; // ne lève jamais (budget écoulé = règle de repli)
            foreach (var e in elements)
                if (_shorts.TryGetValue(e.IdExterne!, out var estShort))
                {
                    e.Type = estShort ? "short" : "video";
                    e.Lien = estShort ? $"https://www.youtube.com/shorts/{e.IdExterne}" : $"https://www.youtube.com/watch?v={e.IdExterne}";
                }
            return new CorpsReleves
            {
                Version = 1, Reseau = "youtube", Source = "site-live", Niveau2 = niveau2,
                AnalytiqueVideosJour = videosJour, AnalytiqueChaineJour = chaineJour,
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

        /// <summary>
        /// SHORT OU VIDÉO sans le journal du VPS (Omar, 10/12) : même règle que le collecteur — youtube.com/shorts/ID répond
        /// 200 pour un Short et redirige (303) vers /watch sinon (cookie SOCS, sinon page de consentement). Redirection suivie
        /// par le client : la page finale dit le type. Pas de réponse claire, refus ou budget écoulé : rien n'est retenu
        /// (règle de repli ≤ 3 min ET « #Shorts »). Une vidéo tranchée ne l'est qu'une fois (mémoire du service).
        /// </summary>
        private async Task TrancherShortsAsync(List<string> ids, CancellationToken ctComplet)
        {
            var hote = Conf("Youtube:HoteShorts") ?? "https://www.youtube.com";
            using var file = new SemaphoreSlim(AppelsParallelesMax);
            var taches = ids.Where(i => !_shorts.ContainsKey(i)).Select(async id =>
            {
                try
                {
                    await file.WaitAsync(ctComplet);
                    try
                    {
                        using var req = new HttpRequestMessage(HttpMethod.Head, $"{hote}/shorts/{Uri.EscapeDataString(id)}");
                        req.Headers.TryAddWithoutValidation("Cookie", "SOCS=CAI");
                        using var rep = await _http.CreateClient(NomClient).SendAsync(req, ctComplet);
                        var chemin = (rep.RequestMessage ?? req).RequestUri?.AbsolutePath ?? "";
                        var code = (int)rep.StatusCode;
                        if (code is >= 300 and < 400 || (rep.IsSuccessStatusCode && chemin.StartsWith("/watch", StringComparison.Ordinal))) _shorts[id] = false;
                        else if (rep.IsSuccessStatusCode && chemin.StartsWith("/shorts/", StringComparison.Ordinal)) _shorts[id] = true;
                    }
                    finally { file.Release(); }
                }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { } // repli
            }).ToList();
            await Task.WhenAll(taches);
        }

        /// <summary>Sources de vues YouTube Analytics → noms du collecteur (mêmes clés en base).</summary>
        private static readonly Dictionary<string, string> SourcesYt = new()
        {
            ["SHORTS"] = "fil_shorts", ["YT_SEARCH"] = "recherche", ["EXT_URL"] = "externe", ["SUBSCRIBER"] = "abonnements", ["BROWSE"] = "accueil",
            ["RELATED_VIDEO"] = "suggestions", ["YT_CHANNEL"] = "chaine", ["NO_LINK_OTHER"] = "direct_inconnu", ["NOTIFICATION"] = "notifications",
            ["PLAYLIST"] = "playlists", ["YT_OTHER_PAGE"] = "autres_pages_youtube", ["ADVERTISING"] = "publicite", ["END_SCREEN"] = "ecran_de_fin",
            ["ANNOTATION"] = "fiches", ["CAMPAIGN_CARD"] = "fiches", ["HASHTAGS"] = "hashtags", ["SOUND_PAGE"] = "page_son", ["LIVE_REDIRECT"] = "live",
            ["VIDEO_REMIXES"] = "remix", ["PRODUCT_PAGE"] = "page_produit", ["IMMERSIVE_LIVE"] = "live",
        };
        public static string NomSourceYt(string? s) => s is not null && SourcesYt.TryGetValue(s, out var n) ? n : (s ?? "autre").ToLowerInvariant();

        /// <summary>Rapport YouTube Analytics { columnHeaders, rows } → lignes (nom de colonne → valeur).</summary>
        public static List<Dictionary<string, JsonElement>> LignesAnalytics(JsonElement racine)
        {
            var res = new List<Dictionary<string, JsonElement>>();
            if (!racine.TryGetProperty("columnHeaders", out var ch) || !racine.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array) return res;
            var noms = ch.EnumerateArray().Select(c => Texte(c, "name") ?? "").ToList();
            foreach (var r in rows.EnumerateArray())
            {
                var l = new Dictionary<string, JsonElement>();
                var i = 0;
                foreach (var v in r.EnumerateArray()) { if (i < noms.Count) l[noms[i]] = v.Clone(); i++; }
                res.Add(l);
            }
            return res;
        }

        private static decimal? Col(Dictionary<string, JsonElement> l, string nom) =>
            l.TryGetValue(nom, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;
        private static long? ColEntier(Dictionary<string, JsonElement> l, string nom) => Col(l, nom) is { } d ? (long)Math.Round(d) : null;

        /// <summary>
        /// YOUTUBE NIVEAU 2 EN DIRECT (10/12/2026, Min's 6089) : YouTube Analytics avec le MÊME jeton OAuth, comme le collecteur
        /// (chaîne jour par jour sur 90 jours ; par vidéo : jour par jour + sources de vues, depuis sa publication). Les vidéos
        /// passent au plus <see cref="AppelsParallelesMax"/> appels à la fois, dans le budget <paramref name="ctComplet"/> :
        /// au-delà, les vidéos déjà lues partent, les autres gardent le dernier relevé. Refus (403, API non activée, clé d'API
        /// sans OAuth) : message clair, les chiffres de base partent sans niveau 2. Jamais d'exception vers l'appelant.
        /// </summary>
        private async Task<(string Niveau2, List<AnalytiqueVideoJourEntrant>? Videos, List<AnalytiqueChaineJourEntrant>? Chaine)> LireYoutubeAnalyticsAsync(
            string? bearer, DateOnly jour, List<ElementEntrant> elements, CancellationToken ctComplet)
        {
            if (bearer is null)
            {
                _avertissementLecture["youtube"] = "statistiques détaillées (niveau 2) : connexion OAuth YouTube nécessaire";
                return ("pas_autorise", null, null);
            }
            var hote = Conf("Youtube:HoteAnalytics") ?? "https://youtubeanalytics.googleapis.com/v2/reports";
            var fin = jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var debutMin = jour.AddDays(-Controllers.ReseauxController.JoursYoutube);
            string Url(DateOnly debut, string parametres) =>
                $"{hote}?ids=channel%3D%3DMINE&startDate={debut:yyyy-MM-dd}&endDate={fin}&{parametres}";

            try
            {
                // 1) la chaîne : un seul appel, qui dit aussi si le niveau 2 est autorisé
                using var rc = await EssayerGetAsync(Url(debutMin, "dimensions=day&sort=day&metrics=views,estimatedMinutesWatched,averageViewDuration,subscribersGained,subscribersLost"), ctComplet, bearer);
                if (rc.Doc is null)
                {
                    var api = System.Text.RegularExpressions.Regex.IsMatch(rc.Message, "accessNotConfigured|SERVICE_DISABLED|has not been used|is disabled");
                    var (etat, msg) = api ? ("api_non_activee", "statistiques détaillées (niveau 2) : « YouTube Analytics API » pas encore activée dans Google Cloud")
                        : rc.Statut is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized ? ("pas_autorise", "statistiques détaillées (niveau 2) pas encore autorisées")
                        : ("erreur", $"statistiques détaillées (niveau 2) en échec (code {(int)rc.Statut})");
                    _avertissementLecture["youtube"] = msg;
                    return (etat, null, null);
                }
                var chaine = LignesAnalytics(rc.Doc.RootElement).Select(l => new AnalytiqueChaineJourEntrant
                {
                    Jour = DateOnly.TryParse(l.TryGetValue("day", out var d) ? d.GetString() : null, CultureInfo.InvariantCulture, out var j) ? j : null,
                    Vues = ColEntier(l, "views"), MinutesRegardees = Col(l, "estimatedMinutesWatched"), DureeMoyenneVueS = Col(l, "averageViewDuration"),
                    AbonnesGagnes = ColEntier(l, "subscribersGained"), AbonnesPerdus = ColEntier(l, "subscribersLost"),
                }).Where(c => c.Jour is not null).ToList();

                // 2) les vidéos, en parallèle borné
                var parVideo = new ConcurrentDictionary<string, List<AnalytiqueVideoJourEntrant>>();
                var echecs = 0;
                using (var file = new SemaphoreSlim(AppelsParallelesMax))
                {
                    var taches = CoupesDAbord("youtube", elements, e => e.IdExterne).Select(async e =>
                    {
                        var debut = e.PublieLe is { } p && JourParis(p) > debutMin ? JourParis(p) : debutMin;
                        if (debut > jour) return;
                        var filtre = $"filters=video%3D%3D{Uri.EscapeDataString(e.IdExterne!)}&sort=day";
                        await file.WaitAsync(ctComplet);
                        try
                        {
                            var lj = EssayerGetAsync(Url(debut, $"dimensions=day&{filtre}&metrics=views,estimatedMinutesWatched,averageViewDuration,averageViewPercentage,subscribersGained,subscribersLost,likes,comments,shares"), ctComplet, bearer);
                            var ls = EssayerGetAsync(Url(debut, $"dimensions=day,insightTrafficSourceType&{filtre}&metrics=views,estimatedMinutesWatched"), ctComplet, bearer);
                            using var rj = await lj;
                            using var rs = await ls;
                            if (rj.Doc is null || rs.Doc is null) { Interlocked.Increment(ref echecs); return; }
                            var sources = new Dictionary<string, Dictionary<string, long>>();
                            foreach (var l in LignesAnalytics(rs.Doc.RootElement))
                            {
                                var d = l.TryGetValue("day", out var dv) ? dv.GetString() ?? "" : "";
                                var k = NomSourceYt(l.TryGetValue("insightTrafficSourceType", out var sv) ? sv.GetString() : null);
                                if (!sources.TryGetValue(d, out var o)) sources[d] = o = [];
                                o[k] = o.GetValueOrDefault(k) + (ColEntier(l, "views") ?? 0);
                            }
                            parVideo[e.IdExterne!] = LignesAnalytics(rj.Doc.RootElement).Select(l =>
                            {
                                var d = l.TryGetValue("day", out var dv) ? dv.GetString() : null;
                                return new AnalytiqueVideoJourEntrant
                                {
                                    IdExterne = e.IdExterne, Jour = DateOnly.TryParse(d, CultureInfo.InvariantCulture, out var j) ? j : null,
                                    Vues = ColEntier(l, "views"), MinutesRegardees = Col(l, "estimatedMinutesWatched"), DureeMoyenneVueS = Col(l, "averageViewDuration"),
                                    PourcentageMoyenVu = Col(l, "averageViewPercentage"), AbonnesGagnes = ColEntier(l, "subscribersGained"), AbonnesPerdus = ColEntier(l, "subscribersLost"),
                                    Jaime = ColEntier(l, "likes"), Commentaires = ColEntier(l, "comments"), Partages = ColEntier(l, "shares"),
                                    SourcesVues = Objet(d is not null && sources.TryGetValue(d, out var o) ? o : new Dictionary<string, long>()),
                                };
                            }).Where(a => a.Jour is not null).ToList();
                        }
                        catch (Exception x) when (x is HttpRequestException or JsonException) { Interlocked.Increment(ref echecs); }
                        finally { file.Release(); }
                    }).ToList();
                    try { await Task.WhenAll(taches); }
                    catch (OperationCanceledException) when (ctComplet.IsCancellationRequested) { }
                }
                var manquantes = elements.Count - parVideo.Count - echecs;
                RetenirCoupes("youtube", ctComplet.IsCancellationRequested ? elements.Select(e => e.IdExterne!).Where(i => !parVideo.ContainsKey(i)) : []);
                if (manquantes > 0 || echecs > 0)
                    _avertissementLecture["youtube"] = $"statistiques détaillées partielles : {manquantes + echecs} vidéo(s) gardent le dernier relevé"
                        + (manquantes > 0 ? $" (délai de {DelaiCompletSecondes} s)" : "");
                return ("ok", parVideo.Values.SelectMany(v => v).ToList(), chaine);
            }
            catch (OperationCanceledException) when (ctComplet.IsCancellationRequested)
            {
                _avertissementLecture["youtube"] = $"statistiques détaillées (niveau 2) non lues en {DelaiCompletSecondes} s : dernier relevé";
                return ("erreur", null, null);
            }
            catch (Exception x) when (x is HttpRequestException or JsonException)
            {
                _avertissementLecture["youtube"] = "statistiques détaillées (niveau 2) en échec : dernier relevé";
                return ("erreur", null, null);
            }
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

        /// <summary>1er jour lu par le live Meta : J-6, ou plus tôt si l'écran a des jours jamais fermés (borné à 90 jours).</summary>
        public static DateOnly DebutMeta(DateOnly jour, DateOnly? depuis)
        {
            var debut = jour.AddDays(-(JoursMetaToujours - 1));
            if (depuis is { } d && d < debut) debut = d < jour.AddDays(-JoursMetaMax) ? jour.AddDays(-JoursMetaMax) : d;
            return debut;
        }

        /// <summary>Somme des valeurs d'une liste d'actions Meta (video_play_actions…) ; absente ou vide → null.</summary>
        public static decimal? SommeActions(JsonElement ligne, string champ) =>
            ligne.TryGetProperty(champ, out var a) && a.ValueKind == JsonValueKind.Array && a.GetArrayLength() > 0
                ? a.EnumerateArray().Sum(x => Nombre(x, "value") ?? 0) : null;

        /// <summary>Essais / abonnements : d'abord <c>conversions</c> (StartTrial/Subscribe n'y sont que là, 07/12), puis <c>actions</c>.</summary>
        public static long? Conversion(JsonElement ligne, params string[] types)
        {
            if (ligne.TryGetProperty("conversions", out var c) && c.ValueKind == JsonValueKind.Array)
                foreach (var t in types)
                    foreach (var a in c.EnumerateArray())
                        if (Texte(a, "action_type") == t && Entier(a, "value") is { } v) return v;
            return Action(ligne, types);
        }

        private static readonly string[] ChampsVitauxMeta = ["ad_id", "ad_name", "adset_id", "date_start", "spend", "impressions"];
        private static readonly string[] ChampsMeta = [.. ChampsVitauxMeta, "reach", "clicks", "inline_link_clicks", "actions", "conversions",
            "video_play_actions", "video_thruplay_watched_actions", "video_avg_time_watched_actions", "cpm", "inline_link_click_ctr", "cost_per_inline_link_click"];

        /// <summary>
        /// Les chiffres Meta jour par jour (<c>time_increment=1</c>), page par page. Champ refusé par Meta (erreur 100 qui le
        /// cite, hors champs vitaux) → relance sans lui (3 fois au plus), comme le collecteur.
        /// </summary>
        private async Task<List<JsonDocument>> LireChiffresMetaAsync(string compte, string plage, string jeton, CancellationToken ct)
        {
            var champs = ChampsMeta.ToList();
            for (var essai = 0; ; essai++)
            {
                var pages = new List<JsonDocument>();
                var relancer = false;
                string? suivante = $"{Graph}/{compte}/insights?level=ad&time_increment=1&time_range={plage}&limit=500&fields={string.Join(',', champs)}";
                try
                {
                    while (suivante is not null && pages.Count < PagesChiffresMax)
                    {
                        var rep = await EssayerGetAsync(suivante, ct, jeton);
                        if (rep.Doc is null)
                        {
                            var refuses = rep.Code == 100 && essai < 3 && pages.Count == 0
                                ? champs.Where(c => !ChampsVitauxMeta.Contains(c) && System.Text.RegularExpressions.Regex.IsMatch(rep.Message, $@"\b{c}\b")).ToList() : [];
                            if (refuses.Count == 0) throw new HttpRequestException("refus de la plateforme", null, rep.Statut);
                            _logger.LogWarning("Réseaux en direct meta_ads : champs refusés par Meta ({Champs}), relance sans eux.", string.Join(',', refuses));
                            champs = champs.Except(refuses).ToList();
                            relancer = true;
                            break;
                        }
                        pages.Add(rep.Doc);
                        // (11/12/2026) réponse 200 sans tableau « data » ({}, null, {"error":…}) : message propre, pas de KeyNotFound plus loin
                        if (!AvecData(rep.Doc)) throw new ReponseMetaIllisibleException();
                        suivante = rep.Doc.RootElement.TryGetProperty("paging", out var pg) && Texte(pg, "next") is { } n
                            && n.StartsWith(Graph, StringComparison.Ordinal) ? n : null;
                    }
                    if (relancer) continue;
                    if (suivante is not null) _avertissementLecture["meta_ads"] = $"chiffres Meta tronqués à {PagesChiffresMax * 500} lignes";
                    return pages;
                }
                catch
                {
                    foreach (var pg in pages) pg.Dispose();
                    throw;
                }
            }
        }

        /// <summary>
        /// Meta Ads (10/12/2026, Min's 6089 : plus de relevé programmé) : les chiffres JOUR PAR JOUR de J-6 → J (jour de
        /// Paris, fenêtre d'attribution du relevé programmé), ou depuis <paramref name="depuis"/> quand la période de l'écran a des jours jamais fermés (UNE requête pour
        /// toute la période, jamais une par jour), avec les mêmes champs que le collecteur ; ET (Camara, 08/12) la liste des
        /// pubs avec leur STATUT, leur ensemble et leur campagne.
        /// </summary>
        private async Task<CorpsReleves> LireMetaAdsAsync(CancellationToken ct, DateOnly? depuis)
        {
            var compte = Conf("MetaAds:IdCompte")!;
            if (!compte.StartsWith("act_", StringComparison.Ordinal)) compte = $"act_{compte}";
            var jeton = Conf("MetaAds:Jeton") ?? Conf("Meta:Jeton")!;
            var jour = JourParis(_maintenant());
            var debut = DebutMeta(jour, depuis);
            var plage = Uri.EscapeDataString($"{{\"since\":\"{debut:yyyy-MM-dd}\",\"until\":\"{jour:yyyy-MM-dd}\"}}");

            // Les deux lectures en parallèle : le délai maximal (8 s) couvre l'ensemble.
            var lectureChiffres = LireChiffresMetaAsync(compte, plage, jeton, ct);
            var lecturePubs = LirePubsMetaAsync($"{Graph}/{compte}/ads?limit=500"
                + "&fields=id,name,effective_status,created_time,creative{thumbnail_url},adset{id,name,effective_status,campaign{id,name,effective_status,start_time}}", ct, jeton);
            List<JsonDocument> chiffres;
            try { chiffres = await lectureChiffres; }
            catch
            {
                // (11/12/2026) chiffres en échec : on attend quand même la liste des pubs (elle ne lève pas) pour libérer
                // ses pages, au lieu de laisser une lecture orpheline tourner après la réponse.
                foreach (var pg in (await lecturePubs).Pages) pg.Dispose();
                throw;
            }
            var (pages, avertissement) = await lecturePubs;
            if (avertissement is not null)
                _avertissementLecture["meta_ads"] = _avertissementLecture.TryGetValue("meta_ads", out var a0) ? $"{a0} ; {avertissement}" : avertissement;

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
                        campagnes.TryAdd(idc, new ElementEntrant { Type = "campagne", IdExterne = idc, Nom = Texte(ca, "name"), Statut = Texte(ca, "effective_status"), PublieLe = DateHeureSouple.Lire(Texte(ca, "start_time")) });
                    }
                    ensembles.TryAdd(ide, new ElementEntrant { Type = "ensemble", IdExterne = ide, ParentIdExterne = idCampagne, Nom = Texte(es, "name"), Statut = Texte(es, "effective_status") });
                }
                // comme le collecteur : vignette de la créa et date de création de la pub
                pubsListees[id] = new ElementEntrant
                {
                    Type = "pub", IdExterne = id, ParentIdExterne = idEnsemble, Nom = Texte(a, "name"), Statut = Texte(a, "effective_status"),
                    VignetteUrl = a.TryGetProperty("creative", out var cr) ? Texte(cr, "thumbnail_url") : null, PublieLe = DateHeureSouple.Lire(Texte(a, "created_time")),
                };
            }

            foreach (var pg in pages) pg.Dispose();

            var elements = new List<ElementEntrant>();
            elements.AddRange(campagnes.Values);
            elements.AddRange(ensembles.Values);
            elements.AddRange(pubsListees.Values);
            var releves = new List<ReleveEntrant>();
            var connus = elements.Select(e => e.IdExterne!).ToHashSet();
            try
            {
                foreach (var l in chiffres.SelectMany(pg => pg.RootElement.GetProperty("data").EnumerateArray()))
                {
                    var id = Texte(l, "ad_id");
                    if (id is null) continue;
                    // jour de la ligne (time_increment=1) ; absent → jour courant (réponse sans date)
                    var jourLigne = DateOnly.TryParseExact(Texte(l, "date_start"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dj) ? dj : jour;
                    if (connus.Add(id))
                        elements.Add(new ElementEntrant { Type = "pub", IdExterne = id, ParentIdExterne = Texte(l, "adset_id"), Nom = Texte(l, "ad_name") });
                    var duree = SommeActions(l, "video_avg_time_watched_actions");
                    var actions = l.TryGetProperty("actions", out var ac) && ac.ValueKind == JsonValueKind.Array
                        ? ac.EnumerateArray().Where(x => Texte(x, "action_type") is not null).GroupBy(x => Texte(x, "action_type")!).ToDictionary(g => g.Key, g => Nombre(g.First(), "value") ?? 0) : null;
                    var conversions = l.TryGetProperty("conversions", out var cv) && cv.ValueKind == JsonValueKind.Array
                        ? cv.EnumerateArray().Where(x => Texte(x, "action_type") is not null).GroupBy(x => Texte(x, "action_type")!).ToDictionary(g => g.Key, g => Nombre(g.First(), "value") ?? 0) : null;
                    releves.Add(new ReleveEntrant
                    {
                        IdExterne = id, Jour = jourLigne, Depense = Nombre(l, "spend"), Impressions = Entier(l, "impressions"), Portee = Entier(l, "reach"),
                        Clics = Entier(l, "clicks"), ClicsLien = Entier(l, "inline_link_clicks"), Vues3s = Action(l, "video_view"),
                        Vues = SommeActions(l, "video_play_actions") is { } vu ? (long)Math.Round(vu) : null,
                        DureeMoyenneVueMs = duree is { } du ? (int)Math.Round(du * 1000) : null,
                        EssaisMeta = (int?)Conversion(l, "start_trial_total", "start_trial_website", "offsite_conversion.fb_pixel_start_trial", "start_trial"),
                        AbonnementsMeta = (int?)Conversion(l, "subscribe_total", "subscribe_website", "offsite_conversion.fb_pixel_subscribe", "subscribe"),
                        Autres = Objet(new
                        {
                            live = true, thruplay = SommeActions(l, "video_thruplay_watched_actions"), cpm = Nombre(l, "cpm"),
                            ctr_lien = Nombre(l, "inline_link_click_ctr"), cpc_lien = Nombre(l, "cost_per_inline_link_click"), actions, conversions,
                        }),
                    });
                }
            }
            finally { foreach (var pg in chiffres) pg.Dispose(); }

            return new CorpsReleves
            {
                Version = 1, Reseau = "meta_ads", Source = "site-live",
                Compte = new CompteEntrant { IdExterne = compte },
                Elements = elements, Releves = releves, ComptesJour = [],
            };
        }

        /// <summary>Page Meta lisible : un OBJET JSON avec un tableau « data » ([] ou null en racine ne lèvent plus, 11/12/2026).</summary>
        private static bool AvecData(JsonDocument p) =>
            p.RootElement.ValueKind == JsonValueKind.Object && p.RootElement.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Array;

        public const string MetaReponseIllisible = "Meta a renvoyé une réponse vide ou illisible : dernier relevé affiché.";
        public const string MetaReponseInattendue = "Meta a renvoyé une réponse inattendue : dernier relevé affiché.";

        public const string PubsIndisponibles ="liste des pubs Meta indisponible : statuts et structure du dernier relevé";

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
                    if (!AvecData(page))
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
                var valides = pages.Where(AvecData).ToList();
                foreach (var p in pages.Except(valides)) p.Dispose();
                var code = (e as HttpRequestException)?.StatusCode is { } sc ? $" (code {(int)sc})" : "";
                return (valides, valides.Count == 0 ? PubsIndisponibles + code : $"liste des pubs Meta incomplète{code}");
            }
        }
    }
}
