using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.IdentityServer.Data;

namespace SchoolWebApp.IdentityServer.Services
{
    /// <summary>
    /// Note l'heure de chaque lien de confirmation envoyé (inscription, bouton « Renvoyer le lien »), pour que la
    /// relance automatique attende une heure après un lien tout frais.
    ///
    /// UN DÉCORATEUR plutôt qu'une ligne dans AccountController : le contrôleur reste intact, et tout chemin qui
    /// envoie le gabarit « confirmation » est couvert, présent ou futur.
    ///
    /// La note ne doit JAMAIS empêcher le mail de partir : elle vient après l'envoi, et une erreur de base est
    /// journalisée puis ignorée (au pire, la relance part sans attendre l'heure).
    /// </summary>
    public sealed class ServiceEmailNoteLien : IServiceEmail
    {
        public const string GabaritConfirmation = "confirmation";

        private readonly IServiceEmail _interne;
        private readonly IServiceScopeFactory _portees;
        private readonly ILogger<ServiceEmailNoteLien> _logger;

        public ServiceEmailNoteLien(IServiceEmail interne, IServiceScopeFactory portees, ILogger<ServiceEmailNoteLien> logger)
        {
            _interne = interne ?? throw new ArgumentNullException(nameof(interne));
            _portees = portees ?? throw new ArgumentNullException(nameof(portees));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public bool Disponible => _interne.Disponible;

        public async Task<bool> EnvoyerAsync(
            string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
            CancellationToken ct = default)
        {
            var ok = await _interne.EnvoyerAsync(destinataire, sujet, gabarit, valeurs, ct);

            if (ok && string.Equals(gabarit, GabaritConfirmation, StringComparison.Ordinal))
            {
                await NoterAsync(destinataire, DateTime.UtcNow, ct);
            }

            return ok;
        }

        internal async Task NoterAsync(string destinataire, DateTime quand, CancellationToken ct)
        {
            try
            {
                // UN CONTEXTE À PART : la note ne doit pas enregistrer au passage ce que l'appelant a en cours.
                using var portee = _portees.CreateScope();
                var db = portee.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                var normalise = destinataire.Trim().ToUpperInvariant();
                var id = await db.Users.AsNoTracking()
                    .Where(u => u.NormalizedEmail == normalise)
                    .Select(u => u.Id)
                    .FirstOrDefaultAsync(ct);

                if (id is null) return;

                var suivi = await db.RelancesConfirmation.FirstOrDefaultAsync(s => s.UserId == id, ct);
                if (suivi is null)
                {
                    db.RelancesConfirmation.Add(new RelanceConfirmationSuivi { UserId = id, DernierLien = quand, SuiviDepuis = quand });
                }
                else
                {
                    suivi.DernierLien = quand;
                }

                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Heure du lien de confirmation non notee (la relance n'attendra pas l'heure).");
            }
        }

        public Task<ResultatDiffusion> DiffuserAsync(
            IReadOnlyList<string> destinataires, string sujet, string gabarit, IDictionary<string, string> valeurs,
            IReadOnlyList<PieceMail>? imagesIntegrees = null, IReadOnlyList<PieceMail>? piecesJointes = null,
            IProgress<int>? avancement = null, CancellationToken ct = default, Expediteur? expediteur = null,
            IReadOnlyList<string>? copies = null, IReadOnlyList<string>? copiesCachees = null,
            IReadOnlyDictionary<string, string>? enTetes = null) =>
            _interne.DiffuserAsync(destinataires, sujet, gabarit, valeurs, imagesIntegrees, piecesJointes, avancement,
                ct, expediteur, copies, copiesCachees, enTetes);

        public Task<string> ComposerAsync(string sujet, string gabarit, IDictionary<string, string> valeurs) =>
            _interne.ComposerAsync(sujet, gabarit, valeurs);

        public Task<string> RendreAsync(string sujet, string gabarit, IDictionary<string, string> valeurs) =>
            _interne.RendreAsync(sujet, gabarit, valeurs);

        public ISessionEnvoi OuvrirSession() => _interne.OuvrirSession();
    }
}
