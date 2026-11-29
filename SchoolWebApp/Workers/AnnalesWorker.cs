using SchoolWebApp.Api.Services.AnnalesExamens;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;

namespace SchoolWebApp.Api.Workers
{
    /// <summary>
    /// LES ANNALES, UNE FOIS PAR AN — Camara, le 29/11/2026 : « je veux que tu cherches automatiquement, avec la
    /// possibilité de mettre un lien si la recherche échoue » ; « l'alerte Telegram est très importante, une fois par
    /// an ». Toutes les six heures :
    ///
    /// 1. le dossier <c>annales/</c> est créé s'il manque (dès le démarrage : « que le dossier se crée bien tout seul ») ;
    /// 2. tant que les sujets de l'année ne sont pas trouvés, une recherche par jour au plus ;
    /// 3. les fiches pas encore écrites le sont (≈ 0,06 $ pièce, une soixantaine par an) ;
    /// 4. UNE alerte quand tout est prêt à valider ; UNE alerte si la page reste introuvable après le 15 juillet.
    ///
    /// EN DÉVELOPPEMENT, RIEN D'AUTOMATIQUE : la clé Claude de développement paierait une campagne entière à chaque
    /// lancement local. Les boutons de l'onglet « Les annales » font tout à la demande.
    /// </summary>
    public class AnnalesWorker : BackgroundService
    {
        private static readonly TimeSpan Verification = TimeSpan.FromHours(6);
        private static readonly TimeSpan EntreDeuxRecherches = TimeSpan.FromHours(20);

        private readonly IServiceScopeFactory _scopes;
        private readonly AnnalesTravaux _travaux;
        private readonly IStockageAnnales _stockage;
        private readonly IHostEnvironment _environnement;
        private readonly ILogger<AnnalesWorker> _logger;

        public AnnalesWorker(
            IServiceScopeFactory scopes, AnnalesTravaux travaux, IStockageAnnales stockage,
            IHostEnvironment environnement, ILogger<AnnalesWorker> logger)
        {
            _scopes = scopes;
            _travaux = travaux;
            _stockage = stockage;
            _environnement = environnement;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            // LE DOSSIER D'ABORD, même en développement.
            _stockage.Preparer();

            if (_environnement.IsDevelopment())
            {
                _logger.LogInformation("Annales : recherche automatique coupee en developpement (boutons de l'onglet Les annales).");
                return;
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(3), ct);

                while (!ct.IsCancellationRequested)
                {
                    await TourAsync(ct);
                    await Task.Delay(Verification, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
            }
        }

        private async Task TourAsync(CancellationToken ct)
        {
            try
            {
                using var portee = _scopes.CreateScope();
                var services = portee.ServiceProvider;

                var reglages = services.GetRequiredService<IReglageRepository>();
                if (!await reglages.EstActifAsync(Controllers.ReglagesController.TachesDeFond, true, ct)) return;

                _stockage.Preparer();

                var annales = services.GetRequiredService<IAnnaleRepository>();
                var maintenant = DateTime.UtcNow;
                var annee = Annales.AnneeCible(maintenant);

                var campagne = await annales.GetCampagneAsync(annee, ct);

                if (campagne?.TraiteeLe is null
                    && (campagne?.DerniereTentativeLe is null || maintenant - campagne.DerniereTentativeLe > EntreDeuxRecherches))
                {
                    await _travaux.ExecuterAsync($"recherche {annee}", (s, c) => s.ChercherAsync(annee, null, c), ct);
                }

                await _travaux.ExecuterAsync($"fiches {annee}", (s, c) => s.GenererFichesManquantesAsync(annee, false, c), ct);

                await AlerterAsync(annales, services.GetRequiredService<ITelegramService>(), annee, maintenant, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Annales : tour en echec.");
            }
        }

        /// <summary>Les deux alertes de l'année, chacune UNE fois (la date d'envoi est gardée sur la campagne).</summary>
        private async Task AlerterAsync(IAnnaleRepository annales, ITelegramService telegram, int annee, DateTime maintenant, CancellationToken ct)
        {
            var campagne = await annales.GetCampagneAsync(annee, ct) ?? new AnnaleCampagne { Annee = annee };

            if (campagne.TraiteeLe is not null && campagne.AlerteTrouveeLe is null)
            {
                var siens = (await annales.GetSujetsAsync(ct)).Where(s => s.Annee == annee).ToList();

                // On attend que les fiches soient écrites (ou en erreur) : l'alerte dit ce qu'il y a à valider.
                if (siens.Any(s => s.Statut == Annales.AGenerer && s.Erreur is null)) return;

                var aValider = siens.Count(s => s.Statut == Annales.AValider);
                var enErreur = siens.Count(s => s.Statut == Annales.AGenerer);

                await telegram.NotifierAnnalesAsync($"Annales {annee} : sujets trouvés", new List<string>
                {
                    $"{siens.Count} épreuve(s) rattachée(s), {aValider} fiche(s) à valider"
                        + (enErreur > 0 ? $", {enErreur} en erreur (à relancer)" : string.Empty) + ".",
                    "Tant qu'une fiche n'est pas validée, les professeurs gardent celle de l'an dernier.",
                });

                campagne.AlerteTrouveeLe = maintenant;
                await annales.EnregistrerCampagneAsync(campagne, ct);
                return;
            }

            if (campagne.TraiteeLe is null && maintenant >= Annales.AlerteIntrouvableApres(annee) && campagne.AlerteIntrouvableLe is null)
            {
                await telegram.NotifierAnnalesAsync($"Annales {annee} : page des sujets introuvable", new List<string>
                {
                    campagne.Erreur ?? "La recherche automatique n'a rien trouvé.",
                    "Collez le lien de la page « Brevet, Bac et CAP : les sujets des examens " + annee
                        + " » (education.gouv.fr) dans l'onglet, puis « Chercher ».",
                });

                campagne.AlerteIntrouvableLe = maintenant;
                await annales.EnregistrerCampagneAsync(campagne, ct);
            }
        }
    }
}
