using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.Notifications
{
    /// <summary>
    /// L'HISTORIQUE DES COURRIELS ENVOYÉS — Camara, le 06/12/2026 : « quand j'envoie des mails, en automatique ou à la
    /// main, je n'ai pas d'historique ». Une enveloppe autour du service d'envoi : TOUT ce qui part par `IServiceEmail`
    /// (diffusions, envois à un parent, bilans, courriels automatiques, alertes) est noté, destinataire par destinataire,
    /// avec le HTML rendu pour l'aperçu.
    ///
    /// JAMAIS BLOQUANT : noter vient APRÈS l'envoi réussi ; un échec de l'historique est journalisé, le courriel est
    /// parti quand même. Ce qui n'est pas parti (refusé, adresse bannie, panne) n'est pas noté.
    /// </summary>
    public class ServiceEmailJournal : IServiceEmail
    {
        private readonly IServiceEmail _service;
        private readonly IJournalMailRepository _journal;
        private readonly ILogger<ServiceEmailJournal> _logger;

        public ServiceEmailJournal(IServiceEmail service, IJournalMailRepository journal, ILogger<ServiceEmailJournal> logger)
        {
            _service = service;
            _journal = journal;
            _logger = logger;
        }

        public bool Disponible => _service.Disponible;

        public async Task<bool> EnvoyerAsync(
            string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs, CancellationToken ct = default)
        {
            var parti = await _service.EnvoyerAsync(destinataire, sujet, gabarit, valeurs, ct);
            if (parti) await NoterAsync([(destinataire, false)], sujet, gabarit, valeurs, ct);
            return parti;
        }

        public async Task<ResultatDiffusion> DiffuserAsync(
            IReadOnlyList<string> destinataires,
            string sujet,
            string gabarit,
            IDictionary<string, string> valeurs,
            IReadOnlyList<PieceMail>? imagesIntegrees = null,
            IReadOnlyList<PieceMail>? piecesJointes = null,
            IProgress<int>? avancement = null,
            CancellationToken ct = default,
            Expediteur? expediteur = null,
            IReadOnlyList<string>? copies = null,
            IReadOnlyList<string>? copiesCachees = null,
            IReadOnlyDictionary<string, string>? enTetes = null)
        {
            var resultat = await _service.DiffuserAsync(
                destinataires, sujet, gabarit, valeurs, imagesIntegrees, piecesJointes, avancement, ct, expediteur,
                copies, copiesCachees, enTetes);

            // UN SEUL MESSAGE, PLUSIEURS ADRESSES : noté pour chacune s'il est parti. Avec des échecs mêlés, on ne sait
            // pas lesquels : rien n'est noté plutôt qu'une ligne fausse.
            if (resultat.Envoyes > 0 && resultat.Echecs == 0)
            {
                var lignes = destinataires.Select(d => (d, false))
                    .Concat((copies ?? []).Select(c => (c, true)))
                    .Concat((copiesCachees ?? []).Select(c => (c, true)))
                    .ToList();
                await NoterAsync(lignes, sujet, gabarit, valeurs, ct);
            }

            return resultat;
        }

        public Task<string> ComposerAsync(string sujet, string gabarit, IDictionary<string, string> valeurs) =>
            _service.ComposerAsync(sujet, gabarit, valeurs);

        public Task<string> RendreAsync(string sujet, string gabarit, IDictionary<string, string> valeurs) =>
            _service.RendreAsync(sujet, gabarit, valeurs);

        public ISessionEnvoi OuvrirSession() => new SessionJournal(_service.OuvrirSession(), this);

        private async Task NoterAsync(
            IReadOnlyList<(string Adresse, bool EnCopie)> destinataires, string sujet, string gabarit,
            IDictionary<string, string> valeurs, CancellationToken ct)
        {
            try
            {
                string? html = null;
                try
                {
                    html = await _service.RendreAsync(sujet, gabarit, valeurs);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Historique des mails : apercu non rendu pour « {Sujet} ».", sujet);
                }

                var maintenant = DateTime.UtcNow;
                foreach (var (adresse, enCopie) in destinataires.DistinctBy(d => d.Adresse.Trim().ToLowerInvariant()))
                {
                    await _journal.NoterAsync(maintenant, adresse, sujet, gabarit, enCopie, html, ct);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Historique des mails : envoi de « {Sujet} » non note.", sujet);
            }
        }

        /// <summary>La session d'envoi (plusieurs courriels sur une connexion), notée courriel par courriel.</summary>
        private sealed class SessionJournal : ISessionEnvoi
        {
            private readonly ISessionEnvoi _session;
            private readonly ServiceEmailJournal _journal;

            public SessionJournal(ISessionEnvoi session, ServiceEmailJournal journal)
            {
                _session = session;
                _journal = journal;
            }

            public int Envoyes => _session.Envoyes;

            public int Echecs => _session.Echecs;

            public async Task<bool> EnvoyerAsync(
                string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs, CancellationToken ct = default)
            {
                var parti = await _session.EnvoyerAsync(destinataire, sujet, gabarit, valeurs, ct);
                if (parti) await _journal.NoterAsync([(destinataire, false)], sujet, gabarit, valeurs, ct);
                return parti;
            }

            public async Task<bool> EnvoyerAsync(
                string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
                IReadOnlyList<PieceMail>? images, IReadOnlyList<PieceMail>? documents,
                IReadOnlyDictionary<string, string>? enTetes, CancellationToken ct = default)
            {
                var parti = await _session.EnvoyerAsync(destinataire, sujet, gabarit, valeurs, images, documents, enTetes, ct);
                if (parti) await _journal.NoterAsync([(destinataire, false)], sujet, gabarit, valeurs, ct);
                return parti;
            }

            public ValueTask DisposeAsync() => _session.DisposeAsync();
        }
    }
}
