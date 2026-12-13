using System.IO.Compression;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SchoolWebApp.Domain.Emails;

namespace SchoolWebApp.IdentityServer.Services
{
    /// <summary>
    /// L'IDENTITÉ AU JOURNAL DES MAILS — Min's, le 13/12/2026 (oui 7231, point 4). Jusqu'ici, les courriels du serveur
    /// d'identité (confirmation d'adresse et ses relances, mot de passe, compte Google, compte supprimé, compte créé par
    /// l'admin) n'apparaissaient nulle part dans l'historique de l'admin : la règle « un courriel par 24 h » et les
    /// avertissements de l'écran d'envoi ne pouvaient pas les voir.
    ///
    /// ÉCRITURE PARTAGÉE, AU PLUS SIMPLE : une ligne `JournalMail` insérée en SQL dans la base métier (la même connexion
    /// que les interrupteurs et la liste des bannis), avec la fiche Parent retrouvée par l'adresse. Pas d'appel à l'API :
    /// une inscription ne doit dépendre d'aucun autre service web.
    ///
    /// JAMAIS BLOQUANT : noté APRÈS l'envoi réussi ; un échec du journal est journalisé, le courriel est parti quand même.
    ///
    /// SANS LE CONTENU DES COURRIELS À LIEN SECRET : confirmation, relance de confirmation et mot de passe portent un jeton
    /// valable ; le recopier dans l'historique de l'admin le rendrait lisible à qui ouvre l'aperçu. Seuls les courriels sans
    /// jeton (<see cref="GabaritsAvecApercu"/>) gardent leur aperçu.
    /// </summary>
    public sealed class ServiceEmailJournalIdentite : IServiceEmail
    {
        public static readonly IReadOnlySet<string> GabaritsAvecApercu =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "compte-google", "compte-supprime" };

        private readonly IServiceEmail _interne;
        private readonly IJournalMailIdentite _journal;
        private readonly ILogger<ServiceEmailJournalIdentite> _logger;

        public ServiceEmailJournalIdentite(
            IServiceEmail interne, IJournalMailIdentite journal, ILogger<ServiceEmailJournalIdentite> logger)
        {
            _interne = interne;
            _journal = journal;
            _logger = logger;
        }

        public bool Disponible => _interne.Disponible;

        public async Task<bool> EnvoyerAsync(
            string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs, CancellationToken ct = default)
        {
            var parti = await _interne.EnvoyerAsync(destinataire, sujet, gabarit, valeurs, ct);
            if (parti) await NoterAsync(destinataire, sujet, gabarit, valeurs, ct);
            return parti;
        }

        public async Task<ResultatDiffusion> DiffuserAsync(
            IReadOnlyList<string> destinataires, string sujet, string gabarit, IDictionary<string, string> valeurs,
            IReadOnlyList<PieceMail>? imagesIntegrees = null, IReadOnlyList<PieceMail>? piecesJointes = null,
            IProgress<int>? avancement = null, CancellationToken ct = default, Expediteur? expediteur = null,
            IReadOnlyList<string>? copies = null, IReadOnlyList<string>? copiesCachees = null,
            IReadOnlyDictionary<string, string>? enTetes = null)
        {
            var resultat = await _interne.DiffuserAsync(destinataires, sujet, gabarit, valeurs, imagesIntegrees, piecesJointes,
                avancement, ct, expediteur, copies, copiesCachees, enTetes);

            // Échecs mêlés : on ne sait pas lesquels, rien n'est noté plutôt qu'une ligne fausse (comme l'API).
            if (resultat.Envoyes > 0 && resultat.Echecs == 0)
            {
                foreach (var d in destinataires) await NoterAsync(d, sujet, gabarit, valeurs, ct);
            }

            return resultat;
        }

        public Task<string> ComposerAsync(string sujet, string gabarit, IDictionary<string, string> valeurs) =>
            _interne.ComposerAsync(sujet, gabarit, valeurs);

        public Task<string> RendreAsync(string sujet, string gabarit, IDictionary<string, string> valeurs) =>
            _interne.RendreAsync(sujet, gabarit, valeurs);

        public ISessionEnvoi OuvrirSession() => new SessionJournal(_interne.OuvrirSession(), this);

        private async Task NoterAsync(
            string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs, CancellationToken ct)
        {
            try
            {
                string? html = null;
                if (GabaritsAvecApercu.Contains(gabarit))
                {
                    try { html = await _interne.RendreAsync(sujet, gabarit, valeurs); }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogWarning(ex, "Historique des mails : apercu non rendu pour « {Sujet} ».", sujet);
                    }
                }

                await _journal.NoterAsync(DateTime.UtcNow, destinataire, sujet, gabarit, html, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Historique des mails : envoi de « {Sujet} » non note.", sujet);
            }
        }

        private sealed class SessionJournal : ISessionEnvoi
        {
            private readonly ISessionEnvoi _session;
            private readonly ServiceEmailJournalIdentite _service;

            public SessionJournal(ISessionEnvoi session, ServiceEmailJournalIdentite service)
            {
                _session = session;
                _service = service;
            }

            public int Envoyes => _session.Envoyes;

            public int Echecs => _session.Echecs;

            public async Task<bool> EnvoyerAsync(
                string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs, CancellationToken ct = default)
            {
                var parti = await _session.EnvoyerAsync(destinataire, sujet, gabarit, valeurs, ct);
                if (parti) await _service.NoterAsync(destinataire, sujet, gabarit, valeurs, ct);
                return parti;
            }

            public async Task<bool> EnvoyerAsync(
                string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
                IReadOnlyList<PieceMail>? images, IReadOnlyList<PieceMail>? documents,
                IReadOnlyDictionary<string, string>? enTetes, CancellationToken ct = default)
            {
                var parti = await _session.EnvoyerAsync(destinataire, sujet, gabarit, valeurs, images, documents, enTetes, ct);
                if (parti) await _service.NoterAsync(destinataire, sujet, gabarit, valeurs, ct);
                return parti;
            }

            public ValueTask DisposeAsync() => _session.DisposeAsync();
        }
    }

    /// <summary>L'écriture d'une ligne du journal des mails (remplaçable dans les tests).</summary>
    public interface IJournalMailIdentite
    {
        Task NoterAsync(DateTime dateEnvoiUtc, string destinataire, string sujet, string gabarit, string? html, CancellationToken ct);
    }

    /// <summary>L'INSERT dans `JournalMail` de la base métier, mêmes tailles et même compression que l'API.</summary>
    public sealed class JournalMailIdentiteSql : IJournalMailIdentite
    {
        public const string Requete =
            "INSERT INTO JournalMail (date_envoi, destinataire, parent_id, sujet, gabarit, en_copie, fichier, contenu) "
            + "VALUES (@date, @dest, (SELECT TOP 1 id FROM Parent WHERE mail = @dest ORDER BY id), @sujet, @gabarit, 0, NULL, @contenu)";

        private readonly string? _connexion;

        public JournalMailIdentiteSql(IConfiguration configuration)
        {
            _connexion = configuration.GetConnectionString("MetierConnection");
        }

        public async Task NoterAsync(
            DateTime dateEnvoiUtc, string destinataire, string sujet, string gabarit, string? html, CancellationToken ct)
        {
            var adresse = Couper(destinataire?.Trim(), 320);
            if (adresse.Length == 0 || string.IsNullOrWhiteSpace(_connexion)) return;

            await using var connexion = new SqlConnection(_connexion);
            await connexion.OpenAsync(ct);
            await using var commande = connexion.CreateCommand();
            commande.CommandText = Requete;
            commande.Parameters.Add(new SqlParameter("@date", System.Data.SqlDbType.DateTime2) { Value = dateEnvoiUtc });
            commande.Parameters.Add(new SqlParameter("@dest", System.Data.SqlDbType.NVarChar, 320) { Value = adresse });
            commande.Parameters.Add(new SqlParameter("@sujet", System.Data.SqlDbType.NVarChar, 400) { Value = Couper(sujet, 400) });
            commande.Parameters.Add(new SqlParameter("@gabarit", System.Data.SqlDbType.NVarChar, 60) { Value = Couper(gabarit, 60) });
            commande.Parameters.Add(new SqlParameter("@contenu", System.Data.SqlDbType.VarBinary, -1)
            {
                Value = string.IsNullOrEmpty(html) ? DBNull.Value : Compresser(html),
            });
            await commande.ExecuteNonQueryAsync(ct);
        }

        private static string Couper(string? texte, int max)
        {
            var t = texte ?? string.Empty;
            return t.Length <= max ? t : t[..max];
        }

        /// <summary>La même compression que `JournalMailRepository.Compresser` (l'aperçu de l'admin la décompresse).</summary>
        public static byte[] Compresser(string html)
        {
            using var sortie = new MemoryStream();
            using (var gzip = new GZipStream(sortie, CompressionLevel.Optimal, leaveOpen: true))
            {
                var octets = Encoding.UTF8.GetBytes(html);
                gzip.Write(octets, 0, octets.Length);
            }
            return sortie.ToArray();
        }
    }
}
