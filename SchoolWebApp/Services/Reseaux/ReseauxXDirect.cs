using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace SchoolWebApp.Api.Services.Reseaux
{
    /// <summary>Résultat d'une lecture x-direct : <c>Etat</c> ∈ <see cref="ReseauxXDirect.Etats"/>, le relevé seulement si « direct ».</summary>
    public sealed record ResultatXDirect(string Etat, CorpsReleves? Corps = null, string? Cache = null);

    /// <summary>
    /// X EN DIRECT AU CLIC (10/12/2026, Min's 6089/6091 : aucun relevé programmé). X n'a pas d'API chez nous : le service
    /// x-direct du VPS de l'équipe lit le profil avec son navigateur (≈ 26 s, cache 10 min, une lecture à la fois) et rend
    /// le JSON du collecteur. Contrat : <c>revues/2026-12-10-0040-onglet-x/x-direct-contrat.md</c>.
    /// - Réglages <c>Reseaux:Live:X:{Url,Cle,Empreinte}</c> (appsettings.Serveur.json, jamais dans le code) ; un réglage
    ///   absent = « non_configure », aucun appel.
    /// - HTTPS avec certificat auto-signé ÉPINGLÉ : seule l'empreinte SHA-256 configurée est acceptée (aucune vérification
    ///   désactivée). La clé part dans l'en-tête <c>X-Cle-X-Direct</c>, masquée dans les journaux, jamais renvoyée au navigateur.
    /// - Délai 100 s (le service coupe lui-même à 90 s) ; connexion TCP bornée à 10 s (Omar 10/12 : le pare-feu du VPS JETTE
    ///   les paquets, sans borne on attendrait 100 s puis « délai » au lieu de « X injoignable »).
    /// </summary>
    public sealed class ReseauxXDirect
    {
        public const string NomClient = "reseaux-x-direct";
        public const string EnTeteCle = "X-Cle-X-Direct";
        public const string CleUrl = "Reseaux:Live:X:Url";
        public const string CleCle = "Reseaux:Live:X:Cle";
        public const string CleEmpreinte = "Reseaux:Live:X:Empreinte";
        public static readonly TimeSpan Delai = TimeSpan.FromSeconds(100);
        public static readonly TimeSpan DelaiConnexion = TimeSpan.FromSeconds(10);

        /// <summary>direct | occupe (409) | delai (504 ou 100 s) | non_connecte (502 session X) | erreur | injoignable | cle_invalide (401) | non_configure.</summary>
        public static readonly string[] Etats = ["direct", "occupe", "delai", "non_connecte", "erreur", "injoignable", "cle_invalide", "non_configure"];

        /// <summary>Client nommé : certificat épinglé par empreinte (lue dans la configuration à la création du gestionnaire), délai 100 s, connexion 10 s, clé masquée.</summary>
        public static IHttpClientBuilder AjouterClient(IServiceCollection services) =>
            services.AddHttpClient(NomClient, c => c.Timeout = Delai)
                .RedactLoggedHeaders([EnTeteCle])
                .ConfigurePrimaryHttpMessageHandler(sp => CreerGestionnaire(sp.GetRequiredService<IConfiguration>()[CleEmpreinte], DelaiConnexion));

        /// <summary>
        /// Gestionnaire HTTP de x-direct : certificat épinglé (<see cref="EmpreinteValide"/>) et connexion TCP bornée à
        /// <paramref name="delaiConnexion"/>. Une connexion qui ne s'établit pas à temps lève une <see cref="HttpRequestException"/>
        /// (→ « injoignable »), PAS une annulation (qui serait lue comme le délai de 100 s de la lecture).
        /// </summary>
        public static SocketsHttpHandler CreerGestionnaire(string? empreinte, TimeSpan delaiConnexion) => new()
        {
            SslOptions = { RemoteCertificateValidationCallback = (_, cert, _, _) => EmpreinteValide(cert, empreinte) },
            ConnectCallback = async (contexte, ct) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                using var borne = CancellationTokenSource.CreateLinkedTokenSource(ct);
                borne.CancelAfter(delaiConnexion);
                try
                {
                    await socket.ConnectAsync(contexte.DnsEndPoint, borne.Token);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    socket.Dispose();
                    throw new HttpRequestException(HttpRequestError.ConnectionError,
                        $"x-direct : connexion non établie en {delaiConnexion.TotalSeconds:0.#} s (pare-feu ?)");
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };

        /// <summary>Le certificat présenté a-t-il EXACTEMENT l'empreinte SHA-256 attendue ? (« : » et espaces ignorés, casse indifférente ; attendue vide = refus.)</summary>
        public static bool EmpreinteValide(X509Certificate? cert, string? attendue)
        {
            var a = Normaliser(attendue);
            if (cert is null || a.Length != 64) return false;
            var recue = cert.GetCertHashString(HashAlgorithmName.SHA256);
            return CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(a), System.Text.Encoding.ASCII.GetBytes(Normaliser(recue)));
        }

        private static string Normaliser(string? e) =>
            new string((e ?? "").Where(c => c != ':' && !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

        private readonly IHttpClientFactory _http;
        private readonly IConfiguration _config;
        private readonly ILogger<ReseauxXDirect> _logger;

        public ReseauxXDirect(IHttpClientFactory http, IConfiguration config, ILogger<ReseauxXDirect> logger)
        {
            _http = http;
            _config = config;
            _logger = logger;
        }

        public bool Configure =>
            !string.IsNullOrWhiteSpace(_config[CleUrl]) && !string.IsNullOrWhiteSpace(_config[CleCle]) && Normaliser(_config[CleEmpreinte]).Length == 64;

        /// <summary>Un appel <c>GET /x/stats</c>. N'écrit rien : le contrôleur range le relevé.</summary>
        public async Task<ResultatXDirect> LireAsync(CancellationToken ct)
        {
            if (!Configure) return new("non_configure");
            var url = _config[CleUrl]!.TrimEnd('/') + "/x/stats";
            using var requete = new HttpRequestMessage(HttpMethod.Get, url);
            requete.Headers.TryAddWithoutValidation(EnTeteCle, _config[CleCle]!.Trim());
            try
            {
                using var reponse = await _http.CreateClient(NomClient).SendAsync(requete, HttpCompletionOption.ResponseContentRead, ct);
                var etatService = await EtatServiceAsync(reponse, ct);
                switch (reponse.StatusCode)
                {
                    case HttpStatusCode.OK:
                        CorpsReleves? corps;
                        try { corps = await reponse.Content.ReadFromJsonAsync<CorpsReleves>(cancellationToken: ct); }
                        catch (JsonException) { corps = null; }
                        if (corps is null || !string.Equals(corps.Reseau?.Trim(), "x", StringComparison.OrdinalIgnoreCase))
                        {
                            _logger.LogWarning("x-direct : réponse 200 illisible ou d'un autre réseau.");
                            return new("erreur");
                        }
                        var cache = reponse.Headers.TryGetValues("X-Cache", out var v) ? v.FirstOrDefault() : null;
                        return new("direct", corps, cache);
                    case HttpStatusCode.Conflict:
                        return new("occupe");
                    case HttpStatusCode.GatewayTimeout:
                        return new("delai");
                    case HttpStatusCode.BadGateway when etatService == "non_connecte":
                        return new("non_connecte");
                    case HttpStatusCode.Unauthorized:
                        _logger.LogError("x-direct : clé refusée (401). Vérifier Reseaux:Live:X:Cle.");
                        return new("cle_invalide");
                    default:
                        _logger.LogWarning("x-direct : réponse {Code} ({Etat}).", (int)reponse.StatusCode, etatService);
                        return new("erreur");
                }
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning("x-direct : pas de réponse en {Delai} s.", Delai.TotalSeconds);
                return new("delai");
            }
            catch (HttpRequestException h)
            {
                // pare-feu fermé (connexion non établie en 10 s), service arrêté, ou certificat dont l'empreinte ne correspond pas
                _logger.LogWarning("x-direct injoignable ({Erreur}).", h.HttpRequestError);
                return new("injoignable");
            }
        }

        /// <summary><c>etat</c> du corps JSON d'une réponse d'erreur (<c>{"etat":"non_connecte"}</c>) ; sinon null.</summary>
        private static async Task<string?> EtatServiceAsync(HttpResponseMessage r, CancellationToken ct)
        {
            if (r.StatusCode == HttpStatusCode.OK) return null;
            try
            {
                using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
                return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("etat", out var e) && e.ValueKind == JsonValueKind.String
                    ? e.GetString() : null;
            }
            catch (JsonException) { return null; }
        }

        /// <summary>Le message affiché à l'écran pour un état (null quand la lecture a réussi).</summary>
        public static string? Message(string etat) => etat switch
        {
            "direct" => null,
            "occupe" => "X occupé, réessaie dans 1 min",
            "non_connecte" => "session X déconnectée : se reconnecter à X sur le VPS",
            "non_configure" => "lecture en direct de X non configurée sur le serveur",
            "injoignable" => "X injoignable",
            _ => "X indisponible",
        };
    }
}
