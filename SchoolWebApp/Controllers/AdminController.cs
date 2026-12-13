using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SchoolWebApp.Api.Request;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Api.ViewModels;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;
using Swashbuckle.AspNetCore.Annotations;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// Tableau de bord d'administration.
    /// Toutes les routes exigent le rôle Admin, attribué au démarrage du
    /// serveur d'identité aux comptes listés dans `Admin:Emails`.
    /// </summary>
    [ApiController]
    [Authorize(Policy = "EstAdmin")]
    [Route("admin")]
    public class AdminController : Controller
    {
        private readonly IAdminService _adminService;
        private readonly ILogger<AdminController> _logger;
        private readonly ComptesProteges _comptesProteges;
        private readonly ExemptionFacturation _exemptions;

        public AdminController(
            IAdminService adminService,
            ILogger<AdminController> logger,
            ComptesProteges comptesProteges,
            IOptions<ExemptionFacturation> exemptions)
        {
            _exemptions = exemptions?.Value ?? throw new ArgumentNullException(nameof(exemptions));
            _adminService = adminService ?? throw new ArgumentNullException(nameof(adminService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _comptesProteges = comptesProteges ?? throw new ArgumentNullException(nameof(comptesProteges));
        }

        /// <summary>
        /// Refuse toute reprise du compte super-administrateur.
        ///
        /// LE MÊME VERROU POUR LES TROIS ROUTES — modifier, supprimer,
        /// changer le rôle — parce que les trois mènent au même endroit.
        /// Supprimer le compte le fait disparaître ; changer son adresse le
        /// fait disparaître aussi, puisque c'est l'adresse qui porte le
        /// rôle. Le site se retrouverait alors sans personne pour rouvrir
        /// les Modes ni pour nommer un administrateur, et on ne ressortirait
        /// de cet état qu'en SQL sur le serveur.
        ///
        /// Rend null quand la route peut continuer.
        /// </summary>
        /// <summary>
        /// Les comptes de l'exploitant sont-ils cachés à cet appelant ?
        ///
        /// LE COMPTE DE DÉMONSTRATION N'EST PAS UN CLIENT. Il apparaissait
        /// dans la liste des parents et dans le fichier clients comme une
        /// famille ordinaire, ce qui gonflait les chiffres et donnait à tout
        /// administrateur la possibilité d'agir dessus.
        ///
        /// LA MÊME LISTE QUE L'EXEMPTION DE FACTURATION, et c'est voulu :
        /// « ne paie jamais » et « n'est pas un client » sont la même idée.
        /// Une seconde liste divergerait au premier compte ajouté.
        ///
        /// Le super-administrateur, lui, voit tout : sans quoi il ne pourrait
        /// plus administrer les comptes qui sont précisément les siens.
        /// </summary>
        private IReadOnlyCollection<string> MailsCaches() =>
            EstSuperAdministrateur()
                ? Array.Empty<string>()
                : _exemptions.ComptesExemptes
                      .Where(m => !string.IsNullOrWhiteSpace(m))
                      .Select(m => m.Trim())
                      .ToArray();

        /// <summary>
        /// LES COMPTES QUI NE SONT PAS DES CLIENTS, POUR LES CHIFFRES — Camara, le 17/11/2026 : le super-administrateur
        /// et le compte de démonstration (la liste des comptes exemptés de facturation) ne comptent ni dans ce que le
        /// produit rapporte, ni dans le fichier clients, QUI QUE SOIT L'ADMINISTRATEUR qui regarde. Ils restent dans la
        /// liste des parents pour le super-administrateur (MailsCaches), et dans ce que le produit coûte.
        /// </summary>
        private IReadOnlyCollection<string> ComptesNonClients() =>
            _exemptions.ComptesExemptes
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(m => m.Trim())
                .ToArray();

        private bool EstSuperAdministrateur() =>
            User.HasClaim("role", "SuperAdmin") || User.IsInRole("SuperAdmin");

        private async Task<IActionResult?> RefuserSiCompteProtegeAsync(int parentId, string geste)
        {
            var mail = await _adminService.MailDuParentAsync(parentId);
            if (!_comptesProteges.Protege(mail)) return null;

            _logger.LogWarning(
                "Tentative de {Geste} sur le compte super-administrateur {ParentId}, refusee.",
                geste, parentId);

            return StatusCode(403, new
            {
                message = "Le compte super-administrateur ne peut être ni modifié, ni supprimé, "
                        + "ni changé de rôle. Son adresse se règle dans la configuration du serveur."
            });
        }

        // ------------------------------------------------------------------
        // Échéances de référentiel
        //
        // Voir EcheanceReferentielWorker : il alerte tout seul, il ne peut
        // pas constater qu'une vérification a réellement eu lieu — seul un
        // humain le peut, via GetEcheancesReferentiel puis MarquerTraitee.
        // ------------------------------------------------------------------
        [HttpGet("echeances-referentiel")]
        [SwaggerResponse(200, "Les échéances de révision du référentiel.", typeof(IEnumerable<EcheanceReferentielDetail>))]
        public async Task<IActionResult> GetEcheancesReferentiel(
            [FromServices] IEcheanceReferentielRepository echeances, CancellationToken ct) =>
            Ok(await echeances.GetToutesAsync(ct));

        /// <summary>
        /// Le programme scolaire entier, classe par classe, avec le statut de
        /// chaque notion et les échéances officielles rangées sous leur
        /// matière — l'onglet « Programme scolaire » de l'administration.
        /// </summary>
        [HttpGet("programme-scolaire")]
        [SwaggerResponse(200, "Le programme, classe par classe.", typeof(ProgrammeScolaireAdmin))]
        public async Task<IActionResult> GetProgrammeScolaire(
            [FromServices] IProgrammeScolaireRepository programme, CancellationToken ct) =>
            Ok(await programme.GetProgrammeAsync(ct));

        /// <summary>
        /// La vérification des cartes d'examen : notions retenues par matière, et
        /// tout ce qui viderait une carte en silence. Voir `VerificationExamen`.
        /// </summary>
        [HttpGet("examens/verification")]
        [SwaggerResponse(200, "Les examens actifs, carte par carte.", typeof(IEnumerable<VerificationExamen>))]
        public async Task<IActionResult> VerifierExamens(
            [FromServices] IExamenRepository examens, CancellationToken ct) =>
            Ok(await examens.VerifierAsync(ct));

        [HttpPost("echeances-referentiel/{id:int}/traiter")]
        [SwaggerResponse(204, "Marquée traitée : le worker cesse d'alerter dessus.")]
        [SwaggerResponse(404, "Cette échéance n'existe pas.")]
        public async Task<IActionResult> TraiterEcheanceReferentiel(
            int id, [FromServices] IEcheanceReferentielRepository echeances, CancellationToken ct) =>
            await echeances.MarquerTraiteeAsync(id, DateTime.UtcNow, ct) ? NoContent() : NotFound();

        // ------------------------------------------------------------------
        // Statistiques
        // ------------------------------------------------------------------
        [HttpGet("resume")]
        [SwaggerResponse(200, "Chiffres de tête.", typeof(ResumeAdmin))]
        public async Task<IActionResult> GetResume() => await Executer(() => _adminService.GetResumeAsync());

        /// <param name="granularite">jour | semaine | mois | annee</param>
        /// <param name="eleveId">Null = tous les élèves.</param>
        [HttpGet("stats/requetes")]
        [SwaggerResponse(200, "Requêtes envoyées à l'agent, par période.", typeof(IEnumerable<PointSerie>))]
        public async Task<IActionResult> GetRequetes(
            [FromQuery] string granularite = "jour",
            [FromQuery] DateTime? debut = null,
            [FromQuery] DateTime? fin = null,
            [FromQuery] int? eleveId = null)
        {
            var (g, d, f) = Fenetre(granularite, debut, fin);
            return await Executer(() => _adminService.GetSerieRequetesAsync(g, d, f, eleveId));
        }

        /// <summary>
        /// Le parc d'abonnements par période : actifs en fin de période,
        /// résiliations demandées, abonnements arrivés à terme.
        ///
        /// Une seule route pour les trois : ils se lisent ensemble, et trois
        /// appels séparés pourraient se désynchroniser au changement de filtre.
        /// </summary>
        /// <param name="eleveId">
        /// Null = tout le parc. Sinon, l'abonnement de la FAMILLE de cet
        /// élève : un contrat appartient à un parent, pas à un enfant.
        /// </param>
        [HttpGet("stats/abonnements")]
        [SwaggerResponse(200, "État des abonnements, par période.", typeof(IEnumerable<PointAbonnements>))]
        public async Task<IActionResult> GetAbonnements(
            [FromQuery] string granularite = "jour",
            [FromQuery] DateTime? debut = null,
            [FromQuery] DateTime? fin = null,
            [FromQuery] int? eleveId = null)
        {
            var (g, d, f) = Fenetre(granularite, debut, fin);
            return await Executer(() => _adminService.GetSerieAbonnementsAsync(g, d, f, eleveId));
        }

        /// <summary>
        /// LES PARENTS DERRIÈRE LES BARRES — Camara, le 12/11/2026 : sous « Entrées et sorties », qui a pris un
        /// abonnement, qui a demandé à résilier, dont la résiliation a pris effet. Même fenêtre que la série, mêmes
        /// règles de comptage.
        /// </summary>
        [HttpGet("stats/abonnements/mouvements")]
        [SwaggerResponse(200, "Mouvements d'abonnement de la fenêtre, avec le parent.", typeof(IEnumerable<MouvementAbonnement>))]
        public async Task<IActionResult> GetMouvementsAbonnements(
            [FromQuery] string granularite = "jour",
            [FromQuery] DateTime? debut = null,
            [FromQuery] DateTime? fin = null)
        {
            var (_, d, f) = Fenetre(granularite, debut, fin);
            return await Executer(() => _adminService.GetMouvementsAbonnementsAsync(d, f));
        }

        /// <summary>
        /// La fréquentation du site public : combien de personnes distinctes,
        /// et comment elles se répartissent dans la période.
        ///
        /// LES DEUX CHIFFRES VIENNENT ENSEMBLE, ET C'EST NÉCESSAIRE. Le total
        /// n'est PAS la somme de la série : quelqu'un qui vient lundi et jeudi
        /// compte une fois sur la semaine et deux fois dans le détail par
        /// jour. Les calculer séparément, depuis deux appels, laisserait le
        /// bandeau et la courbe se contredire au moindre changement de fenêtre.
        /// </summary>
        /// <summary>
        /// Le tunnel de conversion sur une fenêtre : combien sont venus,
        /// combien ont lancé un essai, combien sont allés plus loin.
        /// </summary>
        [HttpGet("stats/tunnel")]
        [SwaggerResponse(200, "Visiteurs, essais, conversions.", typeof(Tunnel))]
        public async Task<IActionResult> GetTunnel(
            [FromQuery] string granularite = "jour",
            [FromQuery] DateTime? debut = null,
            [FromQuery] DateTime? fin = null)
        {
            var (_, d, f) = Fenetre(granularite, debut, fin);
            return await Executer(() => _adminService.GetTunnelAsync(d, f));
        }

        [HttpGet("stats/visites")]
        [SwaggerResponse(200, "Visiteurs uniques du site public.", typeof(object))]
        public async Task<IActionResult> GetVisites(
            [FromQuery] string granularite = "jour",
            [FromQuery] DateTime? debut = null,
            [FromQuery] DateTime? fin = null)
        {
            var (g, d, f) = Fenetre(granularite, debut, fin);

            return await Executer(async () => new
            {
                points = await _adminService.GetSerieVisitesAsync(g, d, f),
                visiteurs = await _adminService.CompterVisiteursAsync(d, f),
            });
        }

        [HttpGet("stats/parents")]
        [SwaggerResponse(200, "Inscriptions de parents, par période.", typeof(IEnumerable<PointSerie>))]
        public async Task<IActionResult> GetParentsSerie(
            [FromQuery] string granularite = "jour",
            [FromQuery] DateTime? debut = null,
            [FromQuery] DateTime? fin = null)
        {
            var (g, d, f) = Fenetre(granularite, debut, fin);
            return await Executer(() => _adminService.GetSerieParentsAsync(g, d, f));
        }

        [HttpGet("stats/eleves")]
        [SwaggerResponse(200, "Créations de profils élèves, par période.", typeof(IEnumerable<PointSerie>))]
        public async Task<IActionResult> GetElevesSerie(
            [FromQuery] string granularite = "jour",
            [FromQuery] DateTime? debut = null,
            [FromQuery] DateTime? fin = null)
        {
            var (g, d, f) = Fenetre(granularite, debut, fin);
            return await Executer(() => _adminService.GetSerieElevesAsync(g, d, f));
        }

        // ------------------------------------------------------------------
        // Comptes
        // ------------------------------------------------------------------
        /// <summary>
        /// La répartition du fichier clients, à cet instant.
        ///
        /// SANS FENÊTRE, contrairement au reste de l'onglet : « trois
        /// familles en Solo mensuel » est un état, pas un événement daté.
        ///
        /// LE DROIT « FICHIER CLIENTS » (Min's, 12/12/2026) : sans lui, 403 — le
        /// bloc caché à l'écran ne suffit pas, la route se lit aussi à la main.
        /// Le super-administrateur passe toujours.
        /// </summary>
        [HttpGet("parents/repartition")]
        [SwaggerResponse(200, "Répartition des comptes.", typeof(RepartitionParents))]
        [SwaggerResponse(403, "Pas le droit « Fichier clients ».")]
        public async Task<IActionResult> GetRepartitionParents(
            [FromServices] Api.Utils.ICurrentUserAccessor utilisateur)
        {
            if (!EstSuperAdministrateur())
            {
                var droits = await _adminService.GetOngletsAdminParMailAsync(utilisateur?.Mail);
                if (!droits.Contains(OngletsAdmin.FichierClients))
                {
                    _logger.LogWarning(
                        "Fichier clients REFUSE a {Admin} : droit non accorde.", utilisateur?.Mail);

                    return StatusCode(403, new { message = "Vous n'avez pas le droit de voir le fichier clients." });
                }
            }

            return await Executer(() => _adminService.GetRepartitionParentsAsync(ComptesNonClients()));
        }

        [HttpGet("parents")]
        [SwaggerResponse(200, "Comptes parents.", typeof(IEnumerable<ParentAdmin>))]
        public async Task<IActionResult> GetParents(
            [FromQuery] string? recherche = null,
            [FromQuery] string periode = "mois",
            [FromQuery] int decalage = 0)
        {
            var (debut, fin) = FenetreNommee(periode, decalage);

            return await Executer(async () =>
            {
                var parents = await _adminService.GetParentsAsync(recherche, debut, fin);

                // Le filtrage a lieu ICI, pas dans le navigateur : une ligne
                // qu'on masque à l'affichage pendant que l'API l'envoie reste
                // lisible dans les outils de développement, et ses
                // identifiants restent utilisables sur les autres routes.
                var caches = MailsCaches();

                if (caches.Count > 0)
                {
                    parents = parents.Where(p => p.Mail is null
                                                 || !caches.Contains(p.Mail, StringComparer.OrdinalIgnoreCase));
                }

                // LE DRAPEAU EST POSÉ ICI, PAS EN BASE. La configuration est
                // la seule à savoir quelle adresse porte le rôle ; la
                // recopier dans une colonne la rendrait modifiable, et donc
                // fausse dès le premier changement d'adresse.
                foreach (var parent in parents)
                {
                    parent.EstSuperAdministrateur = _comptesProteges.Protege(parent.Mail);
                }

                return parents;
            });
        }

        /// <summary>
        /// Ce que le produit a coûté sur une période.
        ///
        /// La période est nommée plutôt que datée — « jour », « semaine »,
        /// « mois », « annee ». C'est une question qu'on se pose en ces termes
        /// (« combien ce mois-ci ? »), et un intervalle de dates obligerait
        /// l'écran à calculer des bornes que le serveur connaît mieux que lui.
        ///
        /// La période est ENTIÈRE et non glissante : « mois » va du 1er au
        /// dernier jour, pas des trente derniers jours. C'est ce qu'on compare
        /// à des abonnements encaissés au mois.
        ///
        /// `decalage` recule ou avance d'autant de périodes : 0 pour la période
        /// courante, -1 pour la précédente. C'est ce que font les chevrons de
        /// l'écran. Un décalage plutôt que deux dates : le serveur sait seul où
        /// commence un mois ou une semaine, et deux écrans qui calculeraient
        /// ces bornes chacun de leur côté finiraient par ne plus s'accorder.
        /// </summary>
        [HttpGet("cout")]
        [SwaggerResponse(200, "Coût de la période.", typeof(CoutPeriode))]
        public async Task<IActionResult> GetCout(
            [FromQuery] string periode = "mois",
            [FromQuery] int decalage = 0)
        {
            var (debut, fin) = FenetreNommee(periode, decalage);
            return await Executer(() => _adminService.GetCoutAsync(debut, fin));
        }

        /// <summary>
        /// Ce que le produit a rapporté sur la période — la même fenêtre que
        /// `cout`, pour que l'écran puisse soustraire l'un de l'autre.
        ///
        /// AU MOIS ET À L'ANNÉE SEULEMENT. Au jour ou à la semaine, la réponse
        /// dit « non disponible » plutôt qu'un chiffre : un abonnement ne se
        /// découpe pas en jours, et un revenu inventé rassurerait à tort.
        /// </summary>
        [HttpGet("revenu")]
        [SwaggerResponse(200, "Revenu de la période.", typeof(RevenuPeriode))]
        public async Task<IActionResult> GetRevenu(
            [FromQuery] string periode = "mois",
            [FromQuery] int decalage = 0)
        {
            var (debut, fin) = FenetreNommee(periode, decalage);
            var calculable = periode?.ToLowerInvariant() is "mois" or "annee" or "année";

            if (!calculable)
            {
                return Ok(new RevenuPeriode { Debut = debut, Fin = fin, Disponible = false });
            }

            return await Executer(() => _adminService.GetRevenuAsync(debut, fin, ComptesNonClients()));
        }

        /// <summary>
        /// La place occupée par la base, et la part des documents.
        ///
        /// SANS CET ÉCRAN, LE CHIFFRE DEMANDE UN CLIENT SQL SUR LA PRODUCTION.
        /// Personne ne fait ça toutes les semaines — or sur Express, une base
        /// pleine n'accepte plus une écriture et l'application s'arrête net.
        /// </summary>
        [HttpGet("base")]
        [SwaggerResponse(200, "Place occupée par la base.", typeof(EtatBase))]
        public async Task<IActionResult> GetEtatBase() =>
            await Executer(() => _adminService.GetEtatBaseAsync());

        /// <summary>
        /// L'état d'Anthropic et d'OpenAI, tel que la dernière vérification
        /// l'a constaté — sans rappeler personne.
        ///
        /// CE N'EST PAS LE SOLDE. Aucune des deux API ne le donne avec une clé
        /// ordinaire ; on sait seulement si un appel payant passe, et sinon
        /// pourquoi. Le solde se lit sur leurs sites, dont l'écran donne le lien.
        /// </summary>
        /// <summary>
        /// La grille tarifaire des fournisseurs d'IA : le prix officiel relevé,
        /// le prix appliqué dans nos calculs, et le statut qui les compare.
        /// </summary>
        [HttpGet("tarifs")]
        [SwaggerResponse(200, "La grille tarifaire.", typeof(IEnumerable<LigneTarif>))]
        public async Task<IActionResult> GetTarifs() =>
            await Executer(() => _adminService.GetTarifsAsync());

        /// <summary>Le corps de la modification d'un prix officiel.</summary>
        public sealed class RequeteTarif
        {
            public decimal? PrixEntree { get; set; }

            public decimal? PrixSortie { get; set; }

            public decimal? PrixMinute { get; set; }
        }

        /// <summary>
        /// Corrige un prix à la main, en secours de la veille automatique : il est
        /// appliqué aussitôt à nos calculs, et la date de mise à jour change.
        /// </summary>
        [HttpPut("tarifs/{id:int}")]
        [SwaggerResponse(200, "La ligne mise à jour.", typeof(LigneTarif))]
        [SwaggerResponse(400, "Un prix négatif.")]
        [SwaggerResponse(404, "Ligne introuvable.")]
        public async Task<IActionResult> ModifierTarif(int id, [FromBody] RequeteTarif requete)
        {
            if (requete is null) return BadRequest(new { message = "Aucun prix reçu." });

            if (requete.PrixEntree < 0 || requete.PrixSortie < 0 || requete.PrixMinute < 0)
            {
                return BadRequest(new { message = "Un prix ne peut pas être négatif." });
            }

            var ligne = await _adminService.ModifierTarifAsync(
                id, requete.PrixEntree, requete.PrixSortie, requete.PrixMinute);

            return ligne is null ? NotFound() : Ok(ligne);
        }

        [HttpGet("fournisseurs")]
        [SwaggerResponse(200, "L'état des fournisseurs d'IA.", typeof(IEnumerable<SchoolWebApp.Api.Services.Fournisseurs.EtatFournisseur>))]
        public IActionResult GetFournisseurs(
            [FromServices] SchoolWebApp.Api.Services.Fournisseurs.EtatFournisseurs etats,
            [FromServices] SchoolWebApp.Api.Services.Voix.CompteurGemini compteur,
            [FromServices] IOptions<SchoolWebApp.Api.Services.Voix.OptionsVoix> voix) =>
            Ok(AvecJauges(etats.Tous(), compteur, voix.Value));

        /// <summary>
        /// Ajoute à la carte de Google ses jauges de quota, lues à l'instant — le
        /// reste de l'état vient de la sonde, qui ne passe que toutes les trente
        /// minutes ; les jauges, elles, bougent à chaque phrase.
        /// </summary>
        private static IEnumerable<SchoolWebApp.Api.Services.Fournisseurs.EtatFournisseur> AvecJauges(
            IEnumerable<SchoolWebApp.Api.Services.Fournisseurs.EtatFournisseur> etats,
            SchoolWebApp.Api.Services.Voix.CompteurGemini compteur,
            SchoolWebApp.Api.Services.Voix.OptionsVoix voix)
        {
            var maintenant = DateTime.UtcNow;

            return etats.Select(e =>
                e.Code == SchoolWebApp.Api.Services.Fournisseurs.EtatFournisseurs.Gemini
                && !string.IsNullOrWhiteSpace(voix.GeminiApiKey)
                    ? e with
                    {
                        Jauges = compteur.Jauges(voix, maintenant),
                        RefusDuJour = compteur.RefusDuJour(maintenant),
                        BloqueJusqua = compteur.BloqueJusqua(maintenant),
                    }
                    : e).ToList();
        }

        /// <summary>
        /// Vérifie tout de suite, sans attendre le worker — le bouton qu'on
        /// presse juste après avoir rechargé un compte.
        /// </summary>
        [HttpPost("fournisseurs/verifier")]
        [SwaggerResponse(200, "L'état des fournisseurs d'IA, à l'instant.", typeof(IEnumerable<SchoolWebApp.Api.Services.Fournisseurs.EtatFournisseur>))]
        public async Task<IActionResult> VerifierFournisseurs(
            [FromServices] SchoolWebApp.Api.Services.Fournisseurs.SurveillanceFournisseurs surveillance,
            [FromServices] SchoolWebApp.Api.Services.Voix.CompteurGemini compteur,
            [FromServices] IOptions<SchoolWebApp.Api.Services.Voix.OptionsVoix> voix,
            CancellationToken ct) =>
            Ok(AvecJauges(await surveillance.VerifierAsync(ct), compteur, voix.Value));

        /// <summary>
        /// Les bornes d'une période nommée, décalée d'autant de crans.
        ///
        /// PARTAGÉE ENTRE LE RÉSUMÉ ET LE TABLEAU, et c'est tout son intérêt :
        /// le bandeau annonce « 22,87 $ ce mois-ci » et les lignes en dessous
        /// détaillent la même fenêtre. Deux calculs séparés finiraient par
        /// diverger d'un jour, et personne ne verrait lequel a raison.
        /// </summary>
        private static (DateTime Debut, DateTime Fin) FenetreNommee(string? periode, int decalage)
        {
            // Borné : un décalage arbitraire venu de l'URL ferait calculer des
            // fenêtres absurdes, et `AddYears(-100000)` lève une exception.
            decalage = Math.Clamp(decalage, -600, 0);

            // LE JOUR DE PARIS, PAS CELUI DE GREENWICH — relevé par Camara le
            // 15/10/2026 : une fiche créée à 0 h 13 n'apparaissait nulle part.
            // Les bornes sont des jours de Paris (le dépôt les convertit), mais
            // « aujourd'hui » était la date UTC : de minuit à 2 h, le tableau
            // affichait encore la veille, et ce qui venait de se passer tombait
            // dans un jour qu'il ne laissait pas ouvrir.
            var aujourdhui = HeureFrance.Locale(DateTime.UtcNow).Date;

            return periode?.ToLowerInvariant() switch
            {
                "jour" => (
                    aujourdhui.AddDays(decalage),
                    aujourdhui.AddDays(decalage + 1)),

                // Lundi : la semaine scolaire commence là, et `DayOfWeek`
                // compte le dimanche comme zéro.
                "semaine" => (
                    aujourdhui.AddDays(-(((int)aujourdhui.DayOfWeek + 6) % 7) + 7 * decalage),
                    aujourdhui.AddDays(-(((int)aujourdhui.DayOfWeek + 6) % 7) + 7 * (decalage + 1))),

                "annee" or "année" => (
                    new DateTime(aujourdhui.Year + decalage, 1, 1),
                    new DateTime(aujourdhui.Year + decalage + 1, 1, 1)),

                _ => (
                    new DateTime(aujourdhui.Year, aujourdhui.Month, 1).AddMonths(decalage),
                    new DateTime(aujourdhui.Year, aujourdhui.Month, 1).AddMonths(decalage + 1)),
            };
        }

        [HttpGet("eleves")]
        [SwaggerResponse(200, "Profils élèves.", typeof(IEnumerable<EleveAdmin>))]
        public async Task<IActionResult> GetEleves(
            [FromQuery] int? parentId = null, [FromQuery] string? recherche = null) =>
            await Executer(() => _adminService.GetElevesAsync(parentId, recherche));

        /// <summary>
        /// Fiche détaillée d'un élève : identité, activité par matière,
        /// derniers cours et état des compétences.
        /// </summary>
        /// <summary>
        /// Accorde ou retire le droit d'administrer à un compte parent.
        ///
        /// RÉSERVÉE AU SUPER-ADMINISTRATEUR. Un administrateur qui pourrait
        /// promouvoir se donnerait un successeur, puis pourrait être retiré
        /// sans perdre la main : le droit de distribuer les droits est le seul
        /// qui ne se distribue pas.
        /// </summary>
        [HttpPut("parents/{id:int}/administrateur")]
        [Authorize(Policy = "EstSuperAdmin")]
        [SwaggerResponse(204, "Droit mis à jour.")]
        [SwaggerResponse(404, "Parent inexistant.")]
        public async Task<IActionResult> DefinirAdministrateur(
            int id, [FromBody] DefinirAdministrateurRequest requete)
        {
            var refus = await RefuserSiCompteProtegeAsync(id, "changement de rôle");
            if (refus is not null) return refus;

            try
            {
                var fait = await _adminService.DefinirAdministrateurAsync(id, requete?.Actif ?? false);
                return fait ? NoContent() : NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Echec de la mise a jour du droit d administration du parent {ParentId}.", id);

                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <param name="Actif">Vrai pour accorder, faux pour retirer.</param>
        public record DefinirAdministrateurRequest(bool Actif);

        /// <summary>
        /// Les sections du tableau de bord ouvertes à un administrateur, et la
        /// liste complète de celles qui existent — c'est elle qui dessine les
        /// cases à cocher.
        ///
        /// RENDRE LES DEUX DANS LE MÊME APPEL évite que l'écran tienne sa propre
        /// copie de la liste : une section ajoutée au produit apparaît dans la
        /// fenêtre sans qu'on y touche, décochée pour tout le monde.
        /// </summary>
        [HttpGet("parents/{id:int}/onglets")]
        [Authorize(Policy = "EstSuperAdmin")]
        [SwaggerResponse(200, "Sections ouvertes, et sections possibles.")]
        [SwaggerResponse(404, "Parent inexistant.")]
        public async Task<IActionResult> LireOnglets(int id)
        {
            var accordes = await _adminService.GetOngletsAdminAsync(id);
            if (accordes is null) return NotFound();

            return Ok(new { accordes, toutes = Domain.Models.OngletsAdmin.Toutes });
        }

        /// <summary>
        /// Remplace les sections ouvertes à un administrateur — voulu par Camara
        /// le 17/09/2026.
        ///
        /// RÉSERVÉE AU SUPER-ADMINISTRATEUR, pour la même raison que le droit
        /// d'administrer lui-même : un administrateur qui pourrait s'ouvrir une
        /// section de plus n'aurait aucune limite, et la délégation ne voudrait
        /// plus rien dire.
        /// </summary>
        [HttpPut("parents/{id:int}/onglets")]
        [Authorize(Policy = "EstSuperAdmin")]
        [SwaggerResponse(204, "Sections mises à jour.")]
        [SwaggerResponse(404, "Parent inexistant.")]
        public async Task<IActionResult> DefinirOnglets(
            int id, [FromBody] DefinirOngletsRequest requete)
        {
            var refus = await RefuserSiCompteProtegeAsync(id, "changement de droits");
            if (refus is not null) return refus;

            try
            {
                var fait = await _adminService.DefinirOngletsAdminAsync(id, requete?.Onglets);
                if (!fait) return NotFound();

                // TRACÉ EN AVERTISSEMENT, comme les autres changements de pouvoir :
                // ce sont les lignes qu'on relit quand on se demande qui a eu accès
                // à quoi, et quand.
                _logger.LogWarning(
                    "Droits du parent {ParentId} redefinis : {Onglets}.",
                    id,
                    Domain.Models.OngletsAdmin.Ecrire(requete?.Onglets) is { Length: > 0 } l
                        ? l
                        : "AUCUN");

                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Echec de la mise a jour des droits du parent {ParentId}.", id);

                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <param name="Onglets">Les clés cochées. Vide ou absent = aucune section.</param>
        public record DefinirOngletsRequest(string[]? Onglets);

        /// <summary>
        /// Les sections que la personne connectée a le droit de voir.
        ///
        /// POURQUOI UN APPEL ET NON UN CLAIM DANS LE JETON. Un claim se fige à la
        /// connexion : le super-administrateur cocherait une section, et
        /// l'intéressé ne la verrait qu'après s'être déconnecté et reconnecté —
        /// sans savoir pourquoi, ni que c'est ce qu'il faut faire.
        ///
        /// LE SUPER-ADMINISTRATEUR REÇOIT TOUT. Ses droits ne sont écrits nulle
        /// part : il est le seul à pouvoir se les rendre, donc les lui retirer
        /// n'aurait aucun sens — et fermerait la maison sur une fausse manœuvre.
        /// </summary>
        [HttpGet("mes-onglets")]
        [SwaggerResponse(200, "Les sections ouvertes à la personne connectée.")]
        public async Task<IActionResult> MesOnglets(
            [FromServices] Api.Utils.ICurrentUserAccessor utilisateur)
        {
            if (User.IsInRole("SuperAdmin"))
            {
                return Ok(new { onglets = Domain.Models.OngletsAdmin.Toutes });
            }

            var onglets = await _adminService.GetOngletsAdminParMailAsync(utilisateur?.Mail);

            return Ok(new { onglets });
        }

        /// <summary>
        /// Autorise ou interdit à un parent d'enregistrer un enfant de plus —
        /// voulu par Camara le 17/09/2026.
        ///
        /// ADMINISTRATEUR ET NON SUPER-ADMINISTRATEUR, contrairement au droit
        /// d'administration juste au-dessus : celui-ci donne les clés du site,
        /// celui-là règle un compte client. Les deux ne se protègent pas de la
        /// même manière.
        ///
        /// PAS DE GARDE SUR LES COMPTES PROTÉGÉS : retirer à un administrateur
        /// le droit d'ajouter un enfant ne lui ôte aucun pouvoir sur le site, et
        /// il peut se le rendre lui-même. Le verrou n'aurait rien verrouillé.
        /// </summary>
        [HttpPut("parents/{id:int}/ajout-enfant")]
        [SwaggerResponse(204, "Droit mis à jour.")]
        [SwaggerResponse(404, "Parent inexistant.")]
        public async Task<IActionResult> DefinirAjoutEnfant(
            int id, [FromBody] DefinirAjoutEnfantRequest requete)
        {
            try
            {
                var fait = await _adminService.DefinirAjoutEnfantAsync(id, requete?.Autorise ?? true);
                return fait ? NoContent() : NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Echec de la mise a jour du droit d ajout d enfant du parent {ParentId}.", id);

                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <param name="Autorise">Vrai pour autoriser, faux pour interdire.</param>
        public record DefinirAjoutEnfantRequest(bool Autorise);

        /// <summary>
        /// Crée le profil d'un enfant POUR un parent — voulu par Camara le
        /// 16/10/2026 : « un bouton qui permet de créer un enfant pour le parent
        /// sélectionné ».
        ///
        /// LE SUPER-ADMINISTRATEUR, TOUJOURS ; un administrateur, seulement si
        /// la case « Création d'enfant » de ses droits est cochée. Le bouton
        /// est caché aux autres, mais un bouton caché n'interdit rien : la
        /// route vérifie elle-même.
        ///
        /// QUI A LE DROIT CRÉE SANS LIMITE — Camara, le 16/10/2026 : « je suis
        /// super admin, je dois pouvoir créer des enfants sans limite », puis
        /// « un admin qui a le droit de créer un enfant peut créer des enfants
        /// pour les autres parents ». Ni la colonne « Peut ajouter » du parent
        /// (elle règle ce que LE PARENT peut faire) ni sa formule n'arrêtent le
        /// super-administrateur ou l'administrateur coché.
        ///
        /// Au-delà de la formule, la réponse le dit (`horsFormule`) : à
        /// l'usage, les séances restent comptées en places
        /// (`PlaceDisponibleAsync`), et l'enfant en trop serait refusé — ou
        /// prendrait la place d'un frère. Le compte de l'exploitant n'a pas de
        /// limite de places (`CapaciteAsync`) : jamais hors formule.
        /// </summary>
        [HttpPost("parents/{id:int}/enfants")]
        [SwaggerResponse(201, "Profil créé, et s'il dépasse la formule du parent.")]
        [SwaggerResponse(400, "Requête invalide ou niveau scolaire inexistant.")]
        [SwaggerResponse(403, "Pas le droit « Création d'enfant ».")]
        [SwaggerResponse(404, "Parent inexistant.")]
        public async Task<IActionResult> CreerEnfant(
            int id,
            [FromBody] EleveRequest model,
            [FromServices] IParentService parents,
            [FromServices] IAbonnementRepository abonnements,
            [FromServices] Builders.IEleveViewModelBuilder eleves,
            [FromServices] Api.Utils.ICurrentUserAccessor utilisateur)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            try
            {
                if (!User.IsInRole("SuperAdmin"))
                {
                    var droits = await _adminService.GetOngletsAdminParMailAsync(utilisateur?.Mail);
                    if (!droits.Contains(OngletsAdmin.CreationEnfant))
                    {
                        _logger.LogWarning(
                            "Creation d'enfant REFUSEE a {Admin} pour le parent {ParentId} : droit non accorde.",
                            utilisateur?.Mail, id);

                        return StatusCode(403, new { message = "Vous n'avez pas le droit de créer un enfant." });
                    }
                }

                var parent = await parents.GetParentByIdAsync(id);
                if (parent is null) return NotFound();

                // Lue AVANT la création : la place qu'il restait. Elle ne refuse
                // rien — elle dit seulement si l'enfant dépasse la formule.
                var capacite = await abonnements.CapaciteAsync(parent.Id);
                var horsFormule = capacite.Actuels >= capacite.Maximum;

                var eleve = await eleves.AddEleveAsync(model, parent.Id);
                if (eleve is null)
                {
                    return BadRequest(new { message = "Le niveau scolaire indiqué n'existe pas." });
                }

                // TRACÉ EN AVERTISSEMENT : un profil créé par quelqu'un d'autre
                // que le parent est la ligne qu'on relit en cas de question.
                _logger.LogWarning(
                    "Enfant {EleveId} cree par l'administration ({Admin}) pour le parent {ParentId}{HorsFormule}.",
                    eleve.Id, utilisateur?.Mail, parent.Id,
                    horsFormule ? $", AU-DELA de la formule ({capacite.Actuels + 1}/{capacite.Maximum})" : "");

                return StatusCode(201, new
                {
                    eleve,
                    horsFormule,
                    maximum = horsFormule ? capacite.Maximum : (int?)null,
                    offre = capacite.OffreLibelle,
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de la creation d'un enfant pour le parent {ParentId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// L'ÉTABLISSEMENT D'UN ENFANT, POSÉ PAR L'ADMINISTRATION — Camara, le
        /// 20/10/2026 : « comme de l'autre côté, en deux temps ». La route du
        /// parent (`PUT eleves/{id}/etablissement`) n'ouvre que ses propres
        /// enfants ; celle-ci fait la même chose pour n'importe quel enfant, avec
        /// le droit « Création d'enfant ». Le code seul vient du navigateur, le
        /// nom et la position sont relus dans l'Annuaire ; un code vide efface.
        /// </summary>
        [HttpPut("eleves/{id:int}/etablissement")]
        [SwaggerResponse(200, "Établissement enregistré (ou effacé).")]
        [SwaggerResponse(400, "Code inconnu de l'Annuaire.")]
        [SwaggerResponse(403, "Pas le droit « Création d'enfant ».")]
        [SwaggerResponse(404, "Enfant inexistant.")]
        [SwaggerResponse(502, "L'Annuaire ne répond pas.")]
        public async Task<IActionResult> DefinirEtablissementEnfant(
            int id,
            [FromBody] EtablissementRequest requete,
            [FromServices] IEleveRepository eleves,
            [FromServices] Services.Orientation.IAnnuaireEtablissementsService annuaire,
            [FromServices] Api.Utils.ICurrentUserAccessor utilisateur,
            CancellationToken ct)
        {
            if (!User.IsInRole("SuperAdmin"))
            {
                var droits = await _adminService.GetOngletsAdminParMailAsync(utilisateur?.Mail);
                if (!droits.Contains(OngletsAdmin.CreationEnfant))
                {
                    return StatusCode(403, new { message = "Vous n'avez pas le droit de modifier un enfant." });
                }
            }

            if (string.IsNullOrWhiteSpace(requete?.Uai))
            {
                return await eleves.DefinirEtablissementAsync(id, null, null, null, null, null, ct)
                    ? Ok(new { etablissement = (object?)null })
                    : NotFound();
            }

            Services.Orientation.EtablissementTrouve? trouve;
            try
            {
                trouve = await annuaire.GetParUaiAsync(requete.Uai.Trim(), ct);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Annuaire de l'education injoignable (administration).");
                return StatusCode(502, new { message = "L'annuaire officiel ne répond pas. Réessayez dans un instant." });
            }

            if (trouve is null) return BadRequest(new { message = "Cet établissement est inconnu de l'annuaire officiel." });

            var enregistre = await eleves.DefinirEtablissementAsync(
                id, trouve.Uai, trouve.Nom, trouve.Commune, trouve.Latitude, trouve.Longitude, ct);
            if (!enregistre) return NotFound();

            _logger.LogWarning(
                "Etablissement {Uai} pose sur l'enfant {EleveId} par l'administration ({Admin}).",
                trouve.Uai, id, utilisateur?.Mail);

            return Ok(new { etablissement = trouve });
        }

        /// <summary>
        /// L'ESPACE PARENT ET SES FICHES (16/10/2026) — Camara : « dans les droits,
        /// il faut cette option à cocher pour donner l'autorisation ». Pour TOUT
        /// parent, comme l'ajout d'enfant : un administrateur coché n'a ni limite
        /// ni quota, un autre puise dans les crédits de sa famille.
        /// </summary>
        [HttpPut("parents/{id:int}/fiches-parent")]
        [SwaggerResponse(204, "Droit mis à jour.")]
        [SwaggerResponse(404, "Parent inexistant.")]
        public async Task<IActionResult> DefinirFichesParent(int id, [FromBody] DefinirAjoutEnfantRequest requete)
        {
            try
            {
                var fait = await _adminService.DefinirFichesParentAsync(id, requete?.Autorise ?? false);
                return fait ? NoContent() : NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de la mise a jour du droit aux fiches du parent {ParentId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// LA FICHE D'UN PARENT CRÉÉ PAR L'ADMINISTRATION — Camara, le
        /// 16/09/2026. Le navigateur enchaîne, comme pour la suppression mais
        /// dans l'autre sens : l'identité d'abord (serveur d'identité), la
        /// fiche ensuite (ici), le rôle enfin si demandé.
        ///
        /// Sans cette route, la fiche n'apparaîtrait qu'à la première
        /// connexion du parent (`GetOrCreateAsync`) : l'administrateur
        /// venait de créer un compte qu'il ne voyait pas dans sa liste.
        ///
        /// L'ESSAI S'OUVRE AVEC LE COMPTE — Camara, le 16/10/2026 : un parent
        /// créé ici n'avait aucun abonnement, donc pas de séance d'essai tant
        /// qu'il n'allait pas la chercher sur les tarifs. Mêmes gardes que
        /// partout (`SouscrireAsync`) : essais fermés dans les Modes, ou
        /// adresse qui a déjà eu le sien, et il ne s'ouvre pas. Un échec
        /// n'annule pas le compte : la réponse dit seulement `essai = false`.
        /// Les comptes de l'exploitant, exemptés de facturation, n'en ont pas
        /// besoin.
        /// </summary>
        [HttpPost("parents")]
        [SwaggerResponse(201, "Fiche créée.")]
        [SwaggerResponse(409, "Un parent existe déjà avec cette adresse ou cette identité.")]
        public async Task<IActionResult> CreerParent(
            [FromBody] CreerParentRequest requete,
            [FromServices] IParentService parents,
            [FromServices] IAbonnementRepository abonnements,
            [FromServices] IRolesRepository roles)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var mail = requete.Mail!.Trim();

            try
            {
                if (await parents.GetParentByMailAsync(mail) is not null
                    || await parents.GetParentByIdentityUserIdAsync(requete.IdentityUserId!) is not null)
                {
                    return Conflict(new { message = "Un parent existe déjà avec cette adresse." });
                }

                var cree = await parents.AddParentAsync(new Parent
                {
                    IdentityUserId = requete.IdentityUserId!,
                    Mail = mail,
                    Prenom = requete.Prenom?.Trim(),
                    Nom = requete.Nom?.Trim(),
                    DateCreation = DateTime.UtcNow,
                });

                _logger.LogWarning("Fiche parent {ParentId} creee par un administrateur.", cree.Id);

                // LE RÔLE CHOISI DANS LE FORMULAIRE (17/10/2026) : pour le seul
                // super-administrateur — un rôle porte des droits. Ailleurs, le
                // compte naît « Utilisateur ».
                if (requete.RoleId is int roleId && User.IsInRole("SuperAdmin"))
                {
                    var (_, erreurRole) = await roles.AttribuerAsync(cree.Id, roleId);
                    if (erreurRole is not null)
                    {
                        _logger.LogWarning("Role {RoleId} non attribue au parent {ParentId} : {Erreur}", roleId, cree.Id, erreurRole);
                    }
                }

                var essai = false;
                if (!_exemptions.EstExempte(cree.Mail))
                {
                    try
                    {
                        var etat = await abonnements.OuvrirEssaiAsync(cree.Id);
                        essai = etat?.EstEssai == true;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Essai non ouvert pour le parent {ParentId} cree par l'administration.", cree.Id);
                    }

                    _logger.LogInformation(
                        essai
                            ? "Essai ouvert pour le parent {ParentId} cree par l'administration."
                            : "Pas d'essai pour le parent {ParentId} (essais fermes ou adresse deja servie).",
                        cree.Id);
                }

                return StatusCode(201, new { id = cree.Id, mail = cree.Mail, essai });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de la creation d'une fiche parent par l'administration.");
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        [HttpGet("eleves/{id:int}/fiche")]
        [SwaggerResponse(200, "Fiche de l'élève.", typeof(FicheEleve))]
        [SwaggerResponse(404, "Élève inexistant.")]
        public async Task<IActionResult> GetFicheEleve(int id, [FromQuery] int? niveau = null)
        {
            try
            {
                var fiche = await _adminService.GetFicheEleveAsync(id, niveau);
                return fiche is null ? NotFound() : Ok(fiche);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors du chargement de la fiche de l'eleve {EleveId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Le calendrier d'un élève, pour l'administration — vacances,
        /// séances par matière, évaluations passées et à venir.
        ///
        /// MÊME CONTENU QUE `ElevesController.GetCalendrier`, MAIS SANS LA
        /// PROPRIÉTÉ À VÉRIFIER. Celle-ci passe par
        /// `IChatContexteResolver.ResoudreEleveAsync`, qui rend null si
        /// l'élève n'appartient pas au parent du jeton — une garde qui n'a
        /// pas de sens ici : l'administration doit justement pouvoir ouvrir
        /// le calendrier de n'importe quel enfant. `IEleveService.GetEleveByIdAsync`
        /// est la version SANS cette vérification, réservée aux lectures déjà
        /// protégées en amont par `EstAdmin` — voir son commentaire.
        /// </summary>
        [HttpGet("eleves/{id:int}/calendrier")]
        [SwaggerResponse(200, "Le calendrier.", typeof(CalendrierEleveViewModel))]
        [SwaggerResponse(404, "Élève inexistant.")]
        public async Task<IActionResult> GetCalendrierEleve(
            int id,
            [FromQuery] int annee,
            [FromQuery] int mois,
            [FromServices] IEleveService eleveService,
            [FromServices] IReferentielService referentiel,
            [FromServices] IRapportRepository rapports,
            [FromServices] IEvaluationRepository evaluations,
            CancellationToken ct)
        {
            if (mois < 1 || mois > 12) return BadRequest();

            try
            {
                var eleve = await eleveService.GetEleveByIdAsync(id);
                if (eleve is null) return NotFound();

                var debutMois = new DateTime(annee, mois, 1, 0, 0, 0, DateTimeKind.Utc);
                var finMoisExclusif = debutMois.AddMonths(1);

                var vacances = await referentiel.GetPeriodesVacancesAsync(eleve.Zone, debutMois, finMoisExclusif);
                var prochaineVacances = await referentiel.GetProchainePeriodeVacancesAsync(eleve.Zone, DateTime.UtcNow.Date);

                var seances = await rapports.GetEntreAsync(id, debutMois, finMoisExclusif, ct);
                var evaluationsDuMois = await evaluations.GetEntreAsync(id, debutMois, finMoisExclusif, ct);

                return Ok(new CalendrierEleveViewModel
                {
                    Zone = eleve.Zone,
                    Vacances = vacances.Select(v => new PeriodeVacancesViewModel
                    {
                        Libelle = v.Libelle,
                        DateDebut = v.DateDebut,
                        DateFin = v.DateFin,
                    }),
                    ProchaineVacances = prochaineVacances is null ? null : new PeriodeVacancesViewModel
                    {
                        Libelle = prochaineVacances.Libelle,
                        DateDebut = prochaineVacances.DateDebut,
                        DateFin = prochaineVacances.DateFin,
                    },
                    Seances = seances.Select(s => new SeanceJourViewModel
                    {
                        Date = s.DateCreation,
                        MatiereId = s.MatiereId,
                        MatiereLibelle = s.MatiereLibelle,
                        ProfCouleur = s.ProfCouleur,
                        DureeChoisieMinutes = s.DureeChoisieMinutes,
                    }),
                    Evaluations = evaluationsDuMois.Select(e => new EvaluationJourViewModel
                    {
                        Date = e.DateCreation,
                        MatiereId = e.MatiereId,
                        MatiereLibelle = e.MatiereLibelle,
                        Note = e.Note,
                    }),
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors du chargement du calendrier de l'eleve {EleveId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Une tranche de l'historique des évaluations d'un élève.
        ///
        /// Le pendant administrateur de la route parent : la fiche ne porte que
        /// la première page, et l'écran est le même des deux côtés — sans ces
        /// deux routes, « voir plus » n'aurait rien à appeler en admin.
        /// </summary>
        [HttpGet("eleves/{id:int}/evaluations/historique")]
        [SwaggerResponse(200, "Une tranche d'évaluations.", typeof(PageHistorique<EvaluationEleve>))]
        public async Task<IActionResult> GetHistoriqueEvaluations(
            int id,
            [FromQuery] string? curseur,
            [FromQuery] int taille,
            [FromQuery] int? matiereId,
            [FromQuery] bool ancien,
            [FromServices] IEvaluationRepository evaluations) =>
            await Executer(() => evaluations.GetHistoriqueAsync(
                id, curseur, Borner(taille), matiereId, ancien));

        /// <summary>Une tranche de l'historique des comptes rendus d'un élève.</summary>
        [HttpGet("eleves/{id:int}/rapports/historique")]
        [SwaggerResponse(200, "Une tranche de comptes rendus.", typeof(PageHistorique<RapportEleve>))]
        public async Task<IActionResult> GetHistoriqueRapports(
            int id,
            [FromQuery] string? curseur,
            [FromQuery] int taille,
            [FromQuery] int? matiereId,
            [FromQuery] bool ancien,
            [FromServices] IRapportRepository rapports) =>
            await Executer(() => rapports.GetHistoriqueAsync(
                id, curseur, Borner(taille), matiereId, ancien));

        /// <summary>
        /// Le détail d'un compte rendu de séance.
        /// </summary>
        /// <remarks>
        /// POURQUOI UN DOUBLON DE LA ROUTE PARENT.
        ///
        /// La fiche est le MÊME composant des deux côtés. Ses listes étaient
        /// déjà paramétrées — l'administration y injecte ses propres routes —
        /// mais l'ouverture du détail restait figée sur `/eleves/...`, dont la
        /// première ligne vérifie que l'enfant appartient au parent du jeton.
        ///
        /// Un administrateur consultant une autre famille échouait donc à cette
        /// garde : la liste des séances s'affichait, et le bouton « Voir le
        /// rapport » renvoyait 404. Le symptôme désignait mal sa cause — on
        /// cherchait un rapport manquant, c'était un contrôle d'accès.
        ///
        /// La garde n'est pas relâchée pour autant : elle est simplement la
        /// bonne ici — `[Authorize]` d'administrateur au lieu de l'appartenance
        /// au parent. Le filtre sur l'élève reste dans la requête.
        /// </remarks>
        [HttpGet("eleves/{id:int}/rapports/{rapportId:int}")]
        [SwaggerResponse(200, "Le rapport.", typeof(RapportEleve))]
        [SwaggerResponse(404, "Rapport inexistant, ou n'appartenant pas à cet élève.")]
        /// <remarks>
        /// ÉCRITE À LA MAIN PLUTÔT QU'AVEC `Executer`, qui renvoie toujours 200
        /// — même sur un résultat nul. Un rapport introuvable arriverait alors
        /// au front comme un corps vide : le clic ne ferait rien, sans erreur ni
        /// message. Un 404 franc est plus honnête, et c'est déjà ce que fait la
        /// route parent.
        /// </remarks>
        public async Task<IActionResult> GetRapportEleve(
            int id, int rapportId, [FromServices] IRapportRepository rapports)
        {
            try
            {
                var rapport = await rapports.GetDetailAsync(rapportId, id);
                return rapport is null ? NotFound() : Ok(rapport);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex, "Erreur lors du chargement du rapport {RapportId} de l'eleve {EleveId}.",
                    rapportId, id);

                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// La copie d'une évaluation. Même raison que ci-dessus : le bouton
        /// « Voir la copie » souffrait exactement du même défaut.
        /// </summary>
        [HttpGet("eleves/{id:int}/evaluations/{evaluationId:int}/copie")]
        [SwaggerResponse(200, "La copie.", typeof(EvaluationEleve))]
        [SwaggerResponse(404, "Évaluation inexistante, ou n'appartenant pas à cet élève.")]
        public async Task<IActionResult> GetCopieEleve(
            int id, int evaluationId, [FromServices] IEvaluationRepository evaluations)
        {
            try
            {
                var copie = await evaluations.GetCopieAsync(evaluationId, id);
                return copie is null ? NotFound() : Ok(copie);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex, "Erreur lors du chargement de la copie {EvaluationId} de l'eleve {EleveId}.",
                    evaluationId, id);

                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Une dictée corrigée. Même raison que les deux routes ci-dessus : le
        /// bouton « Voir la dictée » de la fiche souffrirait exactement du
        /// même défaut sans elle — un administrateur qui consulte une autre
        /// famille se heurterait à la garde d'appartenance de la route
        /// parent.
        /// </summary>
        [HttpGet("eleves/{id:int}/dictees/{dicteeId:int}")]
        [SwaggerResponse(200, "La dictée.", typeof(DicteeEleve))]
        [SwaggerResponse(404, "Dictée inexistante, ou n'appartenant pas à cet élève.")]
        public async Task<IActionResult> GetDicteeEleve(
            int id, int dicteeId, [FromServices] IDicteeRepository dictees)
        {
            try
            {
                var dictee = await dictees.GetDetailAsync(dicteeId, id);
                return dictee is null ? NotFound() : Ok(dictee);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex, "Erreur lors du chargement de la dictee {DicteeId} de l'eleve {EleveId}.",
                    dicteeId, id);

                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// La taille de tranche demandée, ramenée dans le raisonnable : zéro
        /// (paramètre absent) retombe sur dix, et rien ne dépasse cinquante.
        /// </summary>
        private static int Borner(int taille) =>
            taille <= 0 ? 10 : Math.Min(taille, 50);

        /// <summary>
        /// Déclenche l'envoi des bilans sans attendre lundi.
        ///
        /// Réservé à l'administrateur, et volontairement paramétrable par élève :
        /// tester sur toute la base enverrait un vrai mail à chaque parent.
        /// </summary>
        [HttpPost("bilans/envoyer")]
        [SwaggerResponse(200, "Bilans traités.")]
        public async Task<IActionResult> EnvoyerBilans(
            [FromServices] IEnvoiBilansService envoi,
            [FromQuery] int? eleveId = null,
            [FromQuery] DateTime? finSemaine = null,
            CancellationToken ct = default)
        {
            try
            {
                var resultat = await envoi.EnvoyerAsync(finSemaine, eleveId, ct: ct);
                return Ok(resultat);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec du declenchement manuel des bilans.");
                return StatusCode(500, new { message = "L'envoi a échoué, voir les journaux." });
            }
        }

        /// <summary>
        /// Rend le bilan d'un élève en HTML, sans l'envoyer. Permet de relire
        /// la mise en page dans un navigateur sans écrire à un vrai parent.
        /// </summary>
        [HttpGet("bilans/apercu")]
        [Produces("text/html")]
        public async Task<IActionResult> ApercuBilan(
            [FromServices] IEnvoiBilansService envoi,
            [FromQuery] int eleveId,
            [FromQuery] DateTime? finSemaine = null,
            CancellationToken ct = default)
        {
            var html = await envoi.ApercuAsync(eleveId, finSemaine, ct);
            return html is null ? NotFound() : Content(html, "text/html; charset=utf-8");
        }

        /// <summary>
        /// Lance une passe d'observation sans attendre le worker, en abaissant
        /// le seuil d'inactivité. Sert à vérifier la chaîne sur une séance
        /// qu'on vient tout juste de terminer.
        /// </summary>
        [HttpPost("observation/lancer")]
        [SwaggerResponse(200, "Séances analysées.")]
        public async Task<IActionResult> LancerObservation(
            [FromServices] IConversationRepository conversations,
            [FromServices] IObservateurCompetencesService observateur,
            [FromQuery] int inactiviteMinutes = 25,
            [FromQuery] int limite = 20,
            CancellationToken ct = default)
        {
            try
            {
                var seances = (await conversations.GetSeancesAObserverAsync(
                    TimeSpan.FromMinutes(inactiviteMinutes), limite, ct)).ToList();

                var total = 0;
                var detail = new List<object>();

                foreach (var seance in seances)
                {
                    var exploitable = observateur.Exploitable(seance);
                    var appliquees = 0;

                    if (exploitable)
                    {
                        appliquees = await observateur.ObserverAsync(seance, ct);
                        await conversations.MarquerObserveeAsync(seance.ConversationId, seance.Jusqua, ct);
                    }

                    total += appliquees;

                    var duree = seance.Messages.Count > 1
                        ? seance.Messages[^1].Date - seance.Messages[0].Date
                        : TimeSpan.Zero;

                    detail.Add(new
                    {
                        seance.ConversationId,
                        seance.ElevePrenom,
                        seance.NiveauLibelle,
                        Messages = seance.Messages.Count,
                        DureeMinutes = (int)duree.TotalMinutes,
                        Exploitable = exploitable,
                        Observations = appliquees,
                    });
                }

                return Ok(new { Seances = seances.Count, Observations = total, Detail = detail });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec du declenchement manuel de l'observation.");
                return StatusCode(500, new { message = "L'observation a échoué, voir les journaux." });
            }
        }

        [HttpPut("parents/{id:int}")]
        [SwaggerResponse(200, "Compte mis à jour.", typeof(ParentAdmin))]
        [SwaggerResponse(404, "Compte inexistant.")]
        public async Task<IActionResult> ModifierParent(int id, [FromBody] ParentAdminRequest model)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var refus = await RefuserSiCompteProtegeAsync(id, "modification");
            if (refus is not null) return refus;

            try
            {
                var parent = await _adminService.ModifierParentAsync(id, model.Prenom, model.Nom, model.Mail);
                return parent is null ? NotFound() : Ok(parent);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la modification du parent {ParentId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// LES ADRESSES EN COPIE D'UN PARENT, depuis sa fiche (Camara, 13/12/2026) — la jumelle de
        /// `PUT /profil/adresses-copie`, même validation. La liste complète : une adresse absente est supprimée.
        /// </summary>
        [HttpPut("parents/{id:int}/adresses-copie")]
        [SwaggerOperation(Summary = "Définit les adresses (0 à 2) qui reçoivent en copie tous les courriels envoyés au compte")]
        public async Task<IActionResult> DefinirAdressesCopie(
            int id,
            [FromBody] ProfilController.AdressesCopieRequest model,
            [FromServices] IParentService parents,
            CancellationToken ct)
        {
            var refus = await RefuserSiCompteProtegeAsync(id, "modification");
            if (refus is not null) return refus;

            var parent = await parents.GetParentByIdAsync(id);
            if (parent is null) return NotFound();

            var (adresses, erreur) = SchoolWebApp.Domain.Emails.AdressesCopie.Valider(model?.Adresses, parent.Mail);
            if (erreur is not null) return BadRequest(new { message = erreur });

            if (!await parents.DefinirAdressesCopieAsync(id, adresses, ct)) return NotFound();

            _logger.LogInformation("Admin : parent {ParentId}, {Nombre} adresse(s) en copie.", id, adresses.Length);
            return Ok(new { AdressesCopie = adresses });
        }

        /// <summary>
        /// L'historique du pot d'heures supplémentaires d'un compte.
        ///
        /// CE QU'ON OUVRE QUAND UN PARENT CONTESTE. Achats payés et
        /// ajustements manuels, chacun daté et motivé. Sans cet écran, le
        /// motif saisi à l'ajustement n'était lisible qu'en SQL — autant dire
        /// jamais, et il ne justifiait donc rien.
        /// </summary>
        [HttpGet("parents/{id:int}/heures")]
        [SwaggerResponse(200, "Historique du pot d'heures.", typeof(IEnumerable<LigneHeures>))]
        public async Task<IActionResult> HistoriqueHeures(
            int id,
            [FromServices] IAbonnementRepository abonnements,
            CancellationToken ct) =>
            await Executer(() => abonnements.HistoriqueHeuresAsync(id, ct));

        /// <summary>
        /// Ajoute ou retire des heures à un compte, à la main.
        ///
        /// POURQUOI CETTE ROUTE EXISTE
        /// ---------------------------
        /// Trois situations qu'aucun automatisme ne couvre : dédommager après
        /// un incident, corriger une erreur de manipulation, et solder un
        /// remboursement PARTIEL — que le webhook laisse volontairement de
        /// côté, parce qu'un montant partiel ne dit pas combien d'heures
        /// retirer.
        ///
        /// Sans elle, la seule issue était une écriture SQL sur la production.
        ///
        /// LE MOTIF EST OBLIGATOIRE. Six mois plus tard, une ligne de
        /// +180 minutes sans explication est un cadeau que personne ne
        /// s'explique — et si un parent conteste, on n'a rien à lui opposer.
        /// </summary>
        [HttpPost("parents/{id:int}/heures")]
        [SwaggerResponse(200, "Heures ajustées.", typeof(EtatQuota))]
        [SwaggerResponse(400, "Minutes à zéro, motif absent, ou retrait supérieur aux heures ajoutées.")]
        [SwaggerResponse(404, "Compte sans abonnement en cours.")]
        public async Task<IActionResult> AjusterHeures(
            int id,
            [FromBody] AjustementHeuresRequest model,
            [FromServices] IAbonnementRepository abonnements,
            [FromServices] IParentRepository parents,
            [FromServices] SchoolWebApp.Domain.Emails.IServiceEmail email,
            CancellationToken ct)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            if (model.Minutes == 0)
            {
                return BadRequest(new { message = "Indiquez un nombre de minutes non nul." });
            }

            if (string.IsNullOrWhiteSpace(model.Motif))
            {
                return BadRequest(new { message = "Le motif est obligatoire." });
            }

            try
            {
                var etat = await abonnements.AjusterHeuresAsync(id, model.Minutes, model.Motif, ct);

                if (etat is null)
                {
                    // Deux causes, et le message doit les couvrir sans mentir :
                    // le dépôt rend null pour un compte sans abonnement comme
                    // pour un retrait trop grand.
                    return BadRequest(new
                    {
                        message = "Ajustement refusé : compte sans abonnement en cours, "
                                  + "ou retrait supérieur aux heures supplémentaires disponibles. "
                                  + "Le forfait de la formule n'est jamais entamé.",
                    });
                }

                _logger.LogWarning(
                    "Heures ajustees A LA MAIN : {Minutes} min sur le compte {ParentId}. Motif : {Motif}",
                    model.Minutes, id, model.Motif);

                if (model.PrevenirLeParent)
                {
                    await PrevenirDeLAjustementAsync(id, model, etat, parents, email);
                }

                return Ok(etat);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de l'ajustement des heures du parent {ParentId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// OFFRIR UN ABONNEMENT À UN PARENT, SANS LE FAIRE PAYER — Camara, le 13/11/2026. Choix validés : la durée se
        /// choisit à chaque fois (1 à 60 mois, ou sans fin) ; refus si le parent a un abonnement payant en cours ; le
        /// courriel part seulement si la case est cochée. Le motif est obligatoire, comme pour les heures.
        /// </summary>
        [HttpPost("parents/{id:int}/abonnement-offert")]
        [SwaggerResponse(200, "Abonnement offert.", typeof(EtatQuota))]
        [SwaggerResponse(400, "Formule inconnue, durée invalide, motif absent, ou abonnement payant en cours.")]
        public async Task<IActionResult> OffrirAbonnement(
            int id,
            [FromBody] AbonnementOffertRequest model,
            [FromServices] IAbonnementRepository abonnements,
            [FromServices] IParentRepository parents,
            [FromServices] SchoolWebApp.Domain.Emails.IServiceEmail email,
            CancellationToken ct)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (string.IsNullOrWhiteSpace(model.Motif)) return BadRequest(new { message = "Le motif est obligatoire." });

            try
            {
                var parent = await parents.GetParentByIdAsync(id);
                if (parent is null) return NotFound(new { message = "Ce parent n'existe pas." });

                var resultat = await abonnements.OffrirAbonnementAsync(id, model.CodeOffre, model.Mois, model.Motif, ct);
                if (resultat.Refus is not null) return BadRequest(new { message = resultat.Refus });

                _logger.LogWarning(
                    "Abonnement OFFERT : {Offre} au compte {ParentId}, {Duree}. Motif : {Motif}",
                    model.CodeOffre, id, model.Mois is int m ? $"{m} mois" : "sans fin", model.Motif);

                if (model.PrevenirLeParent && !string.IsNullOrWhiteSpace(parent.Mail))
                {
                    try
                    {
                        var jusqua = resultat.Jusquau is DateTime fin
                            ? $"jusqu'au {fin:dd/MM/yyyy}"
                            : "sans limite de durée";
                        await email.EnvoyerAsync(
                            parent.Mail!,
                            $"Mimia vous offre votre abonnement {resultat.OffreLibelle}",
                            "abonnement-offert",
                            new Dictionary<string, string>
                            {
                                ["titre"] = $"Votre abonnement {resultat.OffreLibelle} vous est offert",
                                ["offre"] = resultat.OffreLibelle ?? "—",
                                ["duree"] = jusqua,
                                ["explication"] = model.Motif.Trim(),
                                ["lien"] = "https://mimia.fr/profil",
                            });
                        _logger.LogInformation("Courriel d'abonnement offert envoye au parent {ParentId}.", id);
                    }
                    catch (Exception ex)
                    {
                        // L'abonnement est offert : un courriel en panne ne le défait pas.
                        _logger.LogError(ex, "Courriel d'abonnement offert NON ENVOYE au parent {ParentId}.", id);
                    }
                }

                return Ok(resultat.Etat);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de l'offre d'un abonnement au parent {ParentId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>Arrête tout de suite l'abonnement offert d'un parent (13/11/2026).</summary>
        [HttpDelete("parents/{id:int}/abonnement-offert")]
        [SwaggerResponse(204, "Abonnement offert arrêté.")]
        [SwaggerResponse(404, "Aucun abonnement offert en cours.")]
        public async Task<IActionResult> ArreterAbonnementOffert(
            int id, [FromServices] IAbonnementRepository abonnements, CancellationToken ct)
        {
            try
            {
                if (!await abonnements.ArreterAbonnementOffertAsync(id, ct))
                {
                    return NotFound(new { message = "Ce parent n'a pas d'abonnement offert en cours." });
                }

                _logger.LogWarning("Abonnement offert ARRETE pour le compte {ParentId}.", id);
                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de l'arret de l'abonnement offert du parent {ParentId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// L'historique des crédits de fiches de révision d'une famille, avec
        /// son solde (16/10/2026) : achats, crédits offerts, ajustements.
        /// </summary>
        [HttpGet("parents/{id:int}/credits-fiches")]
        [SwaggerResponse(200, "Solde et historique des crédits de fiches.")]
        public async Task<IActionResult> HistoriqueCreditsFiches(
            int id,
            [FromServices] ICreditsFichesRepository credits,
            CancellationToken ct)
        {
            try
            {
                return Ok(new
                {
                    solde = await credits.SoldeAsync(id, ct),
                    lignes = await credits.HistoriqueAsync(id, ct),
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la lecture des credits de fiches du parent {ParentId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// AJOUTE OU RETIRE DES CRÉDITS DE FICHES À LA MAIN — Camara, le
        /// 16/10/2026, « un peu comme pour les heures ». Même règles : un motif
        /// obligatoire, un retrait qui ne descend jamais sous zéro. Le parent
        /// est prévenu par courriel d'un ajout comme d'un retrait, quand la
        /// case est cochée.
        ///
        /// Aucun abonnement n'est exigé : les crédits tiennent à la famille, pas
        /// à une période.
        /// </summary>
        [HttpPost("parents/{id:int}/credits-fiches")]
        [SwaggerResponse(200, "Le nouveau solde.")]
        [SwaggerResponse(400, "Crédits à zéro, motif absent, ou retrait supérieur au solde.")]
        public async Task<IActionResult> AjusterCreditsFiches(
            int id,
            [FromBody] AjustementCreditsFichesRequest model,
            [FromServices] ICreditsFichesRepository credits,
            [FromServices] IParentRepository parents,
            [FromServices] SchoolWebApp.Domain.Emails.IServiceEmail email,
            CancellationToken ct)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (model.Credits == 0) return BadRequest(new { message = "Indiquez un nombre de crédits non nul." });
            if (string.IsNullOrWhiteSpace(model.Motif)) return BadRequest(new { message = "Le motif est obligatoire." });

            try
            {
                var solde = await credits.AjusterAsync(id, model.Credits, model.Motif, ct);
                if (solde is null)
                {
                    return BadRequest(new { message = "Retrait refusé : il est supérieur aux crédits de la famille." });
                }

                _logger.LogWarning(
                    "Credits de fiches ajustes A LA MAIN : {Credits} sur le compte {ParentId}. Motif : {Motif}",
                    model.Credits, id, model.Motif);

                if (model.PrevenirLeParent)
                {
                    await PrevenirDesCreditsAsync(id, model, solde.Value, parents, email);
                }

                return Ok(new { solde });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de l'ajustement des credits de fiches du parent {ParentId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Écrit au parent que ses crédits de fiches ont bougé, dans un sens ou
        /// dans l'autre. Comme pour les heures : le motif est le corps du
        /// message — un solde qui baisse sans explication se lit comme une
        /// panne —, et un échec d'envoi est avalé : le geste est fait, le
        /// refaire le doublerait.
        /// </summary>
        private async Task PrevenirDesCreditsAsync(
            int parentId,
            AjustementCreditsFichesRequest model,
            int solde,
            IParentRepository parents,
            SchoolWebApp.Domain.Emails.IServiceEmail email)
        {
            try
            {
                var parent = await parents.GetParentByIdAsync(parentId);
                if (string.IsNullOrWhiteSpace(parent?.Mail)) return;

                static string Credits(int n) => n > 1 ? $"{n} crédits" : $"{n} crédit";

                var ajout = model.Credits > 0;
                var nombre = Credits(Math.Abs(model.Credits));

                await email.EnvoyerAsync(
                    parent.Mail!,
                    ajout
                        ? $"{nombre} de fiches de révision ajoutés à votre compte"
                        : $"{nombre} de fiches de révision retirés de votre compte",
                    "ajustement-credits-fiches",
                    new Dictionary<string, string>
                    {
                        ["titre"] = ajout
                            ? $"Nous avons ajouté {nombre} de fiches de révision à votre compte"
                            : $"Nous avons retiré {nombre} de fiches de révision de votre compte",
                        ["date"] = DateTime.UtcNow.ToString("dd/MM/yyyy"),
                        ["explication"] = model.Motif.Trim(),
                        ["mouvement"] = ajout
                            ? $"<strong>+{nombre}</strong> ajoutés"
                            : $"<strong>−{nombre}</strong> retirés",
                        ["solde"] = Credits(solde),
                        ["lien"] = "https://mimia.fr/profil?onglet=forfait",
                    });

                _logger.LogInformation(
                    "Courriel de credits de fiches envoye a {Mail} ({Credits}).", parent.Mail, model.Credits);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Courriel de credits de fiches NON ENVOYE au parent {ParentId}.", parentId);
            }
        }

        /// <summary>
        /// Écrit au parent qu'on a touché à son forfait.
        ///
        /// POURQUOI DANS LES DEUX SENS
        /// ---------------------------
        /// Un ajout que personne ne voit n'est pas un geste : on aurait payé
        /// sans rien acheter. Un retrait que personne n'explique est pire — un
        /// solde qui baisse tout seul ne se lit pas comme une régularisation
        /// mais comme une panne, ou comme quelque chose qu'on a pris.
        ///
        /// LE MOTIF DEVIENT LE CORPS DU MESSAGE. Il est déjà obligatoire et
        /// déjà écrit ; demander un second texte pour le parent ajouterait de
        /// la friction à chaque geste, et ce second champ finirait recopié du
        /// premier.
        ///
        /// L'ÉCHEC EST AVALÉ. L'ajustement est enregistré et rendu à l'écran ;
        /// un SMTP en panne ne doit pas faire croire à l'administrateur que
        /// son geste a échoué, ni l'inciter à le refaire — ce qui doublerait
        /// les heures.
        /// </summary>
        private async Task PrevenirDeLAjustementAsync(
            int parentId,
            AjustementHeuresRequest model,
            EtatQuota etat,
            IParentRepository parents,
            SchoolWebApp.Domain.Emails.IServiceEmail email)
        {
            try
            {
                var parent = await parents.GetParentByIdAsync(parentId);
                if (string.IsNullOrWhiteSpace(parent?.Mail)) return;

                var ajout = model.Minutes > 0;
                var duree = EnHeures(Math.Abs(model.Minutes));

                await email.EnvoyerAsync(
                    parent.Mail!,
                    ajout
                        ? $"{duree} ajoutées à votre forfait"
                        : $"{duree} retirées de votre forfait",
                    "ajustement-heures",
                    new Dictionary<string, string>
                    {
                        ["titre"] = ajout
                            ? $"Nous avons ajouté {duree} à votre forfait"
                            : $"Nous avons retiré {duree} de votre forfait",

                        ["offre"] = etat.OffreLibelle ?? "—",
                        ["date"] = DateTime.UtcNow.ToString("dd/MM/yyyy"),

                        // Le motif tel qu'il a été saisi : c'est lui qui porte
                        // l'explication, et le reformuler ici le rendrait vague.
                        ["explication"] = model.Motif.Trim(),

                        ["mouvement"] = ajout
                            ? $"<strong>+{duree}</strong> ajoutées"
                            : $"<strong>−{duree}</strong> retirées",

                        ["restantes"] = EnHeures(etat.MinutesRestantes),
                        ["renouvellement"] = etat.PeriodeFin.ToString("dd/MM/yyyy"),
                        ["lien"] = "https://mimia.fr/profil",
                    });

                _logger.LogInformation(
                    "Courriel d'ajustement envoye a {Mail} ({Minutes} min).",
                    parent.Mail, model.Minutes);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Courriel d'ajustement NON ENVOYE au parent {ParentId}.", parentId);
            }
        }

        /// <summary>« 1 h 30 », « 45 min » — la même lecture que les écrans.</summary>
        private static string EnHeures(int minutes)
        {
            var h = minutes / 60;
            var m = minutes % 60;

            if (h == 0) return $"{m} min";
            return m == 0 ? $"{h} h" : $"{h} h {m:00}";
        }

        // ------------------------------------------------------------------
        // Messagerie : la boîte de support, lue et répondue depuis l'écran
        // ------------------------------------------------------------------

        /// <summary>
        /// Pourquoi la boîte de la personne connectée n'est pas prête : 409 et un
        /// code que l'écran sait lire — il demande alors l'adresse et le mot de
        /// passe (première visite), ou dit que la clé manque sur le serveur.
        /// </summary>
        private IActionResult BoiteIndisponible(SchoolWebApp.Api.Services.BoiteResolue? b)
        {
            if (b is null) return StatusCode(403, new { code = "sans_compte", message = "Aucun compte parent pour cette connexion." });

            return StatusCode(409, new
            {
                code = b.Raison ?? "a_configurer",
                message = b.Raison switch
                {
                    "cle_absente" => "La clé de chiffrement des boîtes manque sur le serveur (MIMIA_CLE_BOITES) : aucune boîte ne peut être connectée.",
                    "illisible" => "Le mot de passe enregistré ne peut plus être lu : saisissez-le de nouveau.",
                    _ => "Connectez d'abord votre boîte mail (Mails › Messagerie) pour lire et envoyer vos messages.",
                },
                adresse = b.Adresse ?? AdresseSuggeree(b.Qui.Mail),
            });
        }

        /// <summary>
        /// DEUX BOÎTES (17/10/2026) : « Ma boîte », celle de la personne connectée
        /// (sa boîte LWS), ou « Support », la boîte commune, toujours branchée, à
        /// laquelle on répond depuis support@mimia.fr. `Auteur` : le compte
        /// connecté, à qui sont ses brouillons — sur l'une comme sur l'autre.
        /// </summary>
        private async Task<(SchoolWebApp.Domain.Emails.IMessagerieService Messagerie,
            SchoolWebApp.Api.Services.BoiteResolue? Boite, int? Auteur, IActionResult? Refus)> ChoisirBoiteAsync(
            string? boite,
            SchoolWebApp.Api.Services.IBoitesAdminService boites,
            SchoolWebApp.Domain.Emails.IMessagerieService support,
            CancellationToken ct)
        {
            var resolue = await boites.ResoudreAsync(ct);

            if (EstSupport(boite)) return (support, null, resolue?.Qui.ParentId, null);
            if (resolue?.Boite is null) return (support, resolue, null, BoiteIndisponible(resolue));
            return (resolue.Boite, resolue, resolue.Qui.ParentId, null);
        }

        private static bool EstSupport(string? boite) =>
            string.Equals(boite, "support", StringComparison.OrdinalIgnoreCase);

        /// <summary>La clé d'une boîte pour ses brouillons : « support » ou « moi ».</summary>
        private static string CleBoite(string? boite) => EstSupport(boite) ? "support" : "moi";

        /// <summary>Dix messages par page dans la liste de gauche (Camara, le 17/10/2026).</summary>
        private const int MessagesParPage = 10;

        /// <summary>L'adresse de connexion si elle est au nom du site : c'est sans doute sa boîte LWS.</summary>
        private static string? AdresseSuggeree(string? mail) =>
            mail is not null && mail.EndsWith("@mimia.fr", StringComparison.OrdinalIgnoreCase) ? mail : null;

        /// <summary>L'état de la boîte de la personne connectée.</summary>
        [HttpGet("messagerie/boite")]
        [SwaggerResponse(200, "Connectée ou non, et à quelle adresse.")]
        public async Task<IActionResult> EtatBoite(
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] IOptions<SchoolWebApp.Domain.Emails.OptionsEmail> optionsEmail,
            CancellationToken ct)
        {
            var b = await boites.ResoudreAsync(ct);
            if (b is null) return StatusCode(403, new { code = "sans_compte" });

            return Ok(new
            {
                connectee = b.Boite is not null,
                code = b.Raison,
                adresse = b.Adresse ?? AdresseSuggeree(b.Qui.Mail),

                // L'ADRESSE D'UNE DIFFUSION (17/10/2026) : les annonces et les
                // courriels automatiques partent de l'adresse d'envoi du site, pas
                // d'une boîte personnelle — l'écran le dit au-dessus du formulaire.
                diffusion = new
                {
                    adresse = optionsEmail.Value.SenderEmail,
                    nom = optionsEmail.Value.SenderNom,
                },
            });
        }

        /// <summary>
        /// CONNECTER SA BOÎTE (17/10/2026) : l'adresse et le mot de passe sont
        /// ESSAYÉS chez LWS avant d'être gardés — un mot de passe faux n'est
        /// jamais enregistré. Le mot de passe est gardé chiffré.
        /// </summary>
        [HttpPut("messagerie/boite")]
        [SwaggerResponse(204, "Boîte connectée.")]
        [SwaggerResponse(400, "Adresse invalide, ou refusée par la boîte mail.")]
        public async Task<IActionResult> ConnecterBoite(
            [FromBody] BoiteMailRequest requete,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService messagerie,
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            [FromServices] SchoolWebApp.Api.Services.IChiffrementBoites chiffrement,
            [FromServices] Api.Utils.ICurrentUserAccessor utilisateur,
            CancellationToken ct)
        {
            if (!chiffrement.Disponible)
            {
                return StatusCode(409, new { code = "cle_absente", message = "La clé de chiffrement des boîtes manque sur le serveur (MIMIA_CLE_BOITES)." });
            }

            var qui = await depot.SignataireAsync(utilisateur.Mail, ct);
            if (qui is null) return StatusCode(403, new { code = "sans_compte" });

            var adresse = requete?.Adresse?.Trim() ?? string.Empty;
            try
            {
                _ = new System.Net.Mail.MailAddress(adresse);
            }
            catch (FormatException)
            {
                return BadRequest(new { message = "L'adresse de la boîte n'est pas valide." });
            }

            if (string.IsNullOrEmpty(requete?.MotDePasse))
            {
                return BadRequest(new { message = "Le mot de passe de la boîte est obligatoire." });
            }

            var refus = await messagerie
                .Pour(new SchoolWebApp.Domain.Emails.CompteMessagerie(adresse, requete.MotDePasse, null))
                .VerifierAsync(ct);
            if (refus is not null) return BadRequest(new { message = refus });

            await depot.EnregistrerBoiteAsync(qui.ParentId, adresse, chiffrement.Chiffrer(requete.MotDePasse), ct);
            _logger.LogWarning("Boite mail {Adresse} connectee par le parent {ParentId}.", adresse, qui.ParentId);
            return NoContent();
        }

        /// <summary>Oublie la boîte de la personne connectée (son mot de passe chiffré est effacé).</summary>
        [HttpDelete("messagerie/boite")]
        [SwaggerResponse(204, "Boîte déconnectée.")]
        public async Task<IActionResult> DeconnecterBoite(
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            [FromServices] Api.Utils.ICurrentUserAccessor utilisateur,
            CancellationToken ct)
        {
            var qui = await depot.SignataireAsync(utilisateur.Mail, ct);
            if (qui is null) return StatusCode(403, new { code = "sans_compte" });

            await depot.SupprimerBoiteAsync(qui.ParentId, ct);
            _logger.LogWarning("Boite mail deconnectee par le parent {ParentId}.", qui.ParentId);
            return NoContent();
        }

        /// <param name="Adresse">L'adresse de la boîte chez LWS.</param>
        /// <param name="MotDePasse">Son mot de passe — essayé, puis gardé chiffré.</param>
        public record BoiteMailRequest(string? Adresse, string? MotDePasse);

        /// <summary>Les derniers messages reçus dans la boîte de la personne connectée.</summary>
        [HttpGet("messagerie")]
        [SwaggerResponse(200, "Messages reçus.", typeof(IEnumerable<SchoolWebApp.Domain.Emails.MessageRecu>))]
        public async Task<IActionResult> Messagerie(
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            CancellationToken ct,
            [FromQuery] string? boite = null,
            [FromQuery] string? dossier = null,
            [FromQuery] int page = 1)
        {
            var (messagerie, b, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;

            if (!messagerie.Disponible)
            {
                // 200 et non 503 : une boîte non configurée n'est pas une
                // panne, c'est un état de déploiement. L'écran l'explique au
                // lieu d'afficher une erreur rouge.
                return Ok(new { configuree = false, messages = Array.Empty<object>() });
            }

            // TROIS DOSSIERS (Camara, le 17/10/2026) : réception, envoyés,
            // brouillons — dix messages par page.
            var d = SchoolWebApp.Domain.Emails.DossiersMessagerie.Normaliser(dossier);
            page = Math.Max(1, page);

            if (d == SchoolWebApp.Domain.Emails.DossiersMessagerie.Brouillons)
            {
                if (auteur is not int a) return StatusCode(403, new { code = "sans_compte" });

                var (brouillons, nombre) = await depot.BrouillonsAsync(a, CleBoite(boite), page, MessagesParPage, ct);
                return Ok(new
                {
                    configuree = true,
                    adresse = b?.Adresse,
                    dossier = d,
                    page,
                    taille = MessagesParPage,
                    total = nombre,
                    nonLus = 0,
                    messages = brouillons.Select(x => new
                    {
                        identifiant = x.Id,
                        messageOrigine = x.MessageOrigine,
                        aAdresse = x.Destinataire,
                        sujet = x.Sujet,
                        extrait = Tronquer(System.Text.RegularExpressions.Regex.Replace(x.Texte, @"\s+", " ").Trim(), 160),
                        date = x.DateModification,
                        lu = true,
                    }),
                });
            }

            var resultat = await messagerie.ListerAsync(d, page, MessagesParPage, ct);

            // Les messages auxquels une réponse attend en brouillon : une étiquette dans la liste.
            var enBrouillon = d == SchoolWebApp.Domain.Emails.DossiersMessagerie.Reception && auteur is int moi
                ? await depot.MessagesAvecBrouillonAsync(moi, CleBoite(boite), resultat.Messages.Select(m => (long)m.Identifiant), ct)
                : new HashSet<long>();

            return Ok(new
            {
                configuree = true,
                adresse = b?.Adresse,
                dossier = d,
                page,
                taille = MessagesParPage,
                total = resultat.Total,
                nonLus = resultat.NonLus,
                messages = resultat.Messages.Select(m => new
                {
                    m.Identifiant, m.DeNom, m.DeAdresse, m.ANom, m.AAdresse, m.Sujet, m.Date,
                    m.Lu, m.Repondu, m.Extrait, m.AvecPiecesJointes,
                    aUnBrouillon = enBrouillon.Contains(m.Identifiant),
                }),
                erreur = resultat.Erreur,
            });
        }

        /// <summary>
        /// L'ÉQUIPE, POUR LES COPIES — Camara, le 19/10/2026 : « l'autocomplétion
        /// des adresses des admins pour les personnes à mettre en copie ». Chaque
        /// administrateur (super-administrateurs compris) avec l'adresse de sa
        /// boîte Mimia quand il l'a connectée, et son adresse de connexion.
        /// </summary>
        [HttpGet("messagerie/contacts")]
        [SwaggerResponse(200, "[{ nom, mail, boite }] — `boite` vrai pour l'adresse de sa boîte mail.")]
        public async Task<IActionResult> ContactsEquipe(
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            [FromServices] IConfiguration configuration,
            CancellationToken ct)
        {
            var superAdmins = configuration.GetSection("Admin:Emails").Get<string[]>() ?? [];
            var vues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var contacts = new List<object>();

            foreach (var s in await depot.SignatairesAsync(superAdmins, ct))
            {
                var nom = string.Join(' ', new[] { s.Prenom, s.Nom }.Where(p => !string.IsNullOrWhiteSpace(p))).Trim();
                foreach (var (mail, boite) in new[] { (s.AdresseBoite, true), (s.Mail, false) })
                {
                    if (string.IsNullOrWhiteSpace(mail) || !vues.Add(mail)) continue;
                    contacts.Add(new { nom = nom.Length == 0 ? null : nom, mail, boite });
                }
            }

            return Ok(contacts);
        }

        /// <summary>
        /// LES PASTILLES DES ONGLETS (Camara, le 17/10/2026) : reçus et non lus,
        /// envoyés, brouillons — en une requête.
        /// </summary>
        [HttpGet("messagerie/compteurs")]
        [SwaggerResponse(200, "Les compteurs des trois dossiers.")]
        public async Task<IActionResult> CompteursMessagerie(
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            CancellationToken ct,
            [FromQuery] string? boite = null)
        {
            var (messagerie, _, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;

            var imap = await messagerie.CompterAsync(ct);
            var brouillons = auteur is int a
                ? (await depot.BrouillonsAsync(a, CleBoite(boite), 1, 1, ct)).Total
                : 0;

            return Ok(new
            {
                reception = imap.Reception,
                nonLus = imap.NonLus,
                envoyes = imap.Envoyes,
                brouillons,
                erreur = imap.Erreur,
            });
        }

        /// <summary>
        /// SUPPRIMER DES MESSAGES (Camara, le 17/10/2026), un par un ou toute la
        /// page : vers la corbeille de la boîte pour la réception et les envoyés,
        /// définitivement pour ses brouillons.
        /// </summary>
        [HttpPost("messagerie/supprimer")]
        [SwaggerResponse(200, "Le nombre de messages supprimés.")]
        public async Task<IActionResult> SupprimerMessages(
            [FromBody] SuppressionMessagesRequest model,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            CancellationToken ct,
            [FromQuery] string? boite = null,
            [FromQuery] string? dossier = null)
        {
            var (messagerie, _, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;

            var ids = (model?.Identifiants ?? []).Where(i => i > 0).Distinct().Take(200).ToList();
            if (ids.Count == 0) return BadRequest(new { message = "Aucun message choisi." });

            var d = SchoolWebApp.Domain.Emails.DossiersMessagerie.Normaliser(dossier);
            if (d == SchoolWebApp.Domain.Emails.DossiersMessagerie.Brouillons)
            {
                if (auteur is not int a) return StatusCode(403, new { code = "sans_compte" });
                var n = await depot.SupprimerBrouillonsAsync(a, CleBoite(boite), ids.Select(i => (int)i), ct);
                return Ok(new { supprimes = n });
            }

            try
            {
                var n = await messagerie.SupprimerAsync(ids.Select(i => (uint)i).ToList(), d, ct);
                return Ok(new { supprimes = n });
            }
            catch (Exception ex)
            {
                return StatusCode(502, new { message = "La boîte mail a refusé la suppression.", detail = ex.Message });
            }
        }

        /// <param name="Identifiants">Les messages du dossier (ou les brouillons) à supprimer.</param>
        public record SuppressionMessagesRequest(long[]? Identifiants);

        /// <summary>Son brouillon de réponse à ce message, s'il en a un.</summary>
        [HttpGet("messagerie/brouillons/{messageOrigine:long}")]
        [SwaggerResponse(200, "Le brouillon.")]
        [SwaggerResponse(404, "Aucun brouillon pour ce message.")]
        public async Task<IActionResult> BrouillonDuMessage(
            long messageOrigine,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            CancellationToken ct,
            [FromQuery] string? boite = null)
        {
            var (_, _, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;
            if (auteur is not int a) return StatusCode(403, new { code = "sans_compte" });

            var brouillon = await depot.BrouillonPourAsync(a, CleBoite(boite), messageOrigine, ct);
            return brouillon is null ? NotFound() : Ok(brouillon);
        }

        /// <summary>
        /// LE BROUILLON, ENREGISTRÉ AU FIL DE LA FRAPPE (Camara, le 17/10/2026) :
        /// tant qu'une réponse n'est pas partie, elle est gardée. Un texte vide
        /// efface le brouillon.
        /// </summary>
        [HttpPut("messagerie/brouillons")]
        [SwaggerResponse(200, "Brouillon enregistré.")]
        [SwaggerResponse(204, "Texte vide : brouillon effacé.")]
        public async Task<IActionResult> EnregistrerBrouillon(
            [FromBody] BrouillonRequest model,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            CancellationToken ct,
            [FromQuery] string? boite = null)
        {
            var (_, _, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;
            if (auteur is not int a) return StatusCode(403, new { code = "sans_compte" });
            if (model is null) return BadRequest(new { message = "Le brouillon est vide." });

            var texte = model.Texte ?? string.Empty;
            if (texte.Length > 100_000) return BadRequest(new { message = "Le brouillon est trop long." });

            // UN MESSAGE LIBRE — « Écrire à un parent » (Camara, le 17/10/2026) :
            // pas de message d'origine, le brouillon se reconnaît à son identifiant.
            if (model.MessageOrigine is not long origine || origine <= 0)
            {
                // Un brouillon qui ne porte que des pièces n'est pas vide (18/10/2026).
                var vide = string.IsNullOrWhiteSpace(texte) && string.IsNullOrWhiteSpace(model.Sujet)
                    && string.IsNullOrWhiteSpace(model.Titre) && string.IsNullOrWhiteSpace(model.Destinataire)
                    && !model.AvecPieces
                    && SchoolWebApp.Domain.Emails.ListeAdresses.EnLigne(model.Cc) is null
                    && SchoolWebApp.Domain.Emails.ListeAdresses.EnLigne(model.Cci) is null;
                if (vide)
                {
                    if (model.Id is int id) await depot.SupprimerBrouillonsAsync(a, CleBoite(boite), [id], ct);
                    return NoContent();
                }

                var libre = await depot.EnregistrerBrouillonLibreAsync(
                    a, CleBoite(boite), model.Id, model.Destinataire, model.Sujet, model.Titre, texte, ct,
                    SchoolWebApp.Domain.Emails.ListeAdresses.EnLigne(model.Cc),
                    SchoolWebApp.Domain.Emails.ListeAdresses.EnLigne(model.Cci));
                return Ok(libre);
            }

            if (string.IsNullOrWhiteSpace(texte))
            {
                await depot.SupprimerBrouillonPourAsync(a, CleBoite(boite), origine, ct);
                return NoContent();
            }

            var brouillon = await depot.EnregistrerBrouillonAsync(
                a, CleBoite(boite), origine, model.Destinataire, model.Sujet, texte, ct,
                SchoolWebApp.Domain.Emails.ListeAdresses.EnLigne(model.Cc),
                SchoolWebApp.Domain.Emails.ListeAdresses.EnLigne(model.Cci));
            return Ok(brouillon);
        }

        /// <param name="MessageOrigine">Le message de la boîte de réception auquel on répond ; nul pour un message libre.</param>
        /// <param name="Id">Un brouillon libre déjà enregistré, à mettre à jour.</param>
        /// <param name="Titre">Le titre affiché dans le message (« Écrire à un parent »).</param>
        /// <param name="AvecPieces">Vrai si le brouillon porte des images ou documents : il n'est alors jamais « vide ».</param>
        /// <param name="Cc">Les copies (19/10/2026), gardées telles quelles : elles ne sont vérifiées qu'à l'envoi.</param>
        /// <param name="Cci">Les copies cachées.</param>
        public record BrouillonRequest(long? MessageOrigine, string? Destinataire, string? Sujet, string? Texte, int? Id = null, string? Titre = null, bool AvecPieces = false, List<string>? Cc = null, List<string>? Cci = null);

        /// <summary>Un de ses brouillons, par son identifiant (« Écrire à un parent » le rouvre).</summary>
        [HttpGet("messagerie/brouillons/libre/{id:int}")]
        [SwaggerResponse(200, "Le brouillon.")]
        [SwaggerResponse(404, "Introuvable, ou pas à lui.")]
        public async Task<IActionResult> BrouillonLibre(
            int id,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            CancellationToken ct,
            [FromQuery] string? boite = null)
        {
            var (_, _, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;
            if (auteur is not int a) return StatusCode(403, new { code = "sans_compte" });

            var brouillon = await depot.BrouillonAsync(a, CleBoite(boite), id, ct);
            if (brouillon is null) return NotFound();

            // SES PIÈCES (18/10/2026) : ce qu'il faut pour les redemander une à une.
            var pieces = await depot.PiecesBrouillonAsync(a, CleBoite(boite), id, ct) ?? [];
            return Ok(new
            {
                brouillon.Id,
                brouillon.MessageOrigine,
                brouillon.Destinataire,
                brouillon.Sujet,
                brouillon.Titre,
                brouillon.Texte,
                brouillon.DateModification,
                pieces = pieces.Select(p => new { p.Id, p.Genre, p.Rang, p.NomFichier, p.TypeMime, p.Taille }),
            });
        }

        /// <summary>
        /// LES PIÈCES D'UN BROUILLON (Camara, le 18/10/2026) : « en rouvrant le
        /// brouillon je n'ai que le marqueur ». Toutes remplacées d'un coup, dans
        /// l'ordre (c'est l'ordre qui fait les marqueurs [image:N]) ; les fichiers
        /// vont sur le disque, jamais en base.
        /// </summary>
        [HttpPut("messagerie/brouillons/libre/{id:int}/pieces")]
        [RequestSizeLimit(TailleMaxDiffusion + 512 * 1024)]
        [SwaggerResponse(200, "Les pièces du brouillon.")]
        [SwaggerResponse(400, "Plus de 5 Mo de pièces.")]
        [SwaggerResponse(404, "Brouillon introuvable, ou pas à lui.")]
        public async Task<IActionResult> PiecesBrouillon(
            int id,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            [FromServices] IStockageBrouillonsMail stockage,
            [FromForm] List<IFormFile>? images = null,
            [FromForm] List<IFormFile>? documents = null,
            [FromQuery] string? boite = null,
            CancellationToken ct = default)
        {
            var (_, _, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;
            if (auteur is not int a) return StatusCode(403, new { code = "sans_compte" });

            if (await depot.PiecesBrouillonAsync(a, CleBoite(boite), id, ct) is null) return NotFound();

            var fichiers = (images ?? []).Select(f => (Genre: "Image", Fichier: f))
                .Concat((documents ?? []).Select(f => (Genre: "Document", Fichier: f)))
                .ToList();
            if (fichiers.Sum(f => f.Fichier.Length) > TailleMaxDiffusion)
            {
                return BadRequest(new { message = "Les pièces dépassent 5 Mo : retirez-en avant de continuer." });
            }

            var nouvelles = new List<SchoolWebApp.Domain.Repositories.NouvellePieceBrouillon>();
            var rangs = new Dictionary<string, int>();
            foreach (var (genre, fichier) in fichiers)
            {
                using var memoire = new MemoryStream();
                await fichier.CopyToAsync(memoire, ct);
                var chemin = await stockage.EcrireAsync(memoire.ToArray(), fichier.FileName, ct);
                rangs[genre] = rangs.GetValueOrDefault(genre) + 1;
                nouvelles.Add(new(genre, rangs[genre], fichier.FileName, fichier.ContentType ?? "application/octet-stream", (int)fichier.Length, chemin));
            }

            var anciens = await depot.RemplacerPiecesBrouillonAsync(a, CleBoite(boite), id, nouvelles, ct);
            if (anciens is null)
            {
                foreach (var n in nouvelles) stockage.Supprimer(n.Chemin);
                return NotFound();
            }

            foreach (var chemin in anciens) stockage.Supprimer(chemin);

            var pieces = await depot.PiecesBrouillonAsync(a, CleBoite(boite), id, ct) ?? [];
            return Ok(pieces.Select(p => new { p.Id, p.Genre, p.Rang, p.NomFichier, p.TypeMime, p.Taille }));
        }

        /// <summary>Une pièce d'un de ses brouillons, pour la remettre dans le formulaire.</summary>
        [HttpGet("messagerie/brouillons/libre/{id:int}/pieces/{pieceId:int}")]
        [SwaggerResponse(200, "Le fichier.")]
        [SwaggerResponse(404, "Introuvable.")]
        public async Task<IActionResult> PieceBrouillon(
            int id,
            int pieceId,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            [FromServices] IStockageBrouillonsMail stockage,
            CancellationToken ct,
            [FromQuery] string? boite = null)
        {
            var (_, _, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;
            if (auteur is not int a) return StatusCode(403, new { code = "sans_compte" });

            var piece = (await depot.PiecesBrouillonAsync(a, CleBoite(boite), id, ct))?.FirstOrDefault(p => p.Id == pieceId);
            if (piece is null) return NotFound();

            var donnees = await stockage.LireAsync(piece.Chemin, ct);
            return donnees is null ? NotFound() : File(donnees, piece.TypeMime, piece.NomFichier);
        }

        /// <summary>Un message avec son corps. Les images distantes sont bloquées par défaut.</summary>
        [HttpGet("messagerie/{identifiant:long}")]
        [SwaggerResponse(200, "Le message.", typeof(SchoolWebApp.Domain.Emails.MessageDetail))]
        [SwaggerResponse(404, "Message introuvable — supprimé entre-temps.")]
        public async Task<IActionResult> LireMessage(
            long identifiant,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            CancellationToken ct,
            [FromQuery] bool images = false,
            [FromQuery] string? boite = null,
            [FromQuery] string? dossier = null)
        {
            var (messagerie, b, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;

            var message = await messagerie.LireAsync((uint)identifiant, images, ct, dossier);
            return message is null ? NotFound() : Ok(message);
        }

        /// <summary>Télécharge une pièce jointe reçue.</summary>
        [HttpGet("messagerie/{identifiant:long}/piece")]
        [SwaggerResponse(200, "Le fichier.")]
        [SwaggerResponse(404, "Pièce introuvable.")]
        public async Task<IActionResult> PieceJointeMessage(
            long identifiant,
            [FromQuery] string nom,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            CancellationToken ct,
            [FromQuery] string? boite = null,
            [FromQuery] string? dossier = null)
        {
            var (messagerie, b, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;

            var piece = await messagerie.PieceJointeAsync((uint)identifiant, nom, ct, dossier);
            if (piece is null) return NotFound();

            return File(piece.Value.Donnees, piece.Value.TypeMime, piece.Value.NomFichier);
        }

        /// <summary>Marque un message lu ou non lu.</summary>
        [HttpPost("messagerie/{identifiant:long}/lu")]
        [SwaggerResponse(204, "Marqué.")]
        public async Task<IActionResult> MarquerMessageLu(
            long identifiant,
            [FromQuery] bool lu,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            CancellationToken ct,
            [FromQuery] string? boite = null,
            [FromQuery] string? dossier = null)
        {
            var (messagerie, b, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;

            await messagerie.MarquerLuAsync((uint)identifiant, lu, ct, dossier);
            return NoContent();
        }

        /// <summary>TOUT MARQUER LU (01/12/2026) : tous les non lus du dossier, d'un coup.</summary>
        [HttpPost("messagerie/tout-lu")]
        [SwaggerResponse(200, "Le nombre de messages marqués.")]
        public async Task<IActionResult> ToutMarquerLu(
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            CancellationToken ct,
            [FromQuery] string? boite = null,
            [FromQuery] string? dossier = null)
        {
            var (messagerie, b, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;

            try
            {
                return Ok(new { marques = await messagerie.ToutMarquerLuAsync(dossier, ct) });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return StatusCode(502, new { detail = ex.Message });
            }
        }

        /// <summary>
        /// Répond à un message, dans le fil et à la mise en page du site.
        ///
        /// LA RÉPONSE EST FORMATÉE COMME LES AUTRES COURRIELS. Un parent qui a
        /// reçu un mot de bienvenue et des bilans aux couleurs de Mimia
        /// recevrait sinon un texte nu — et douterait de qui lui écrit, ce qui
        /// est précisément le réflexe qu'on veut lui laisser face aux vraies
        /// usurpations.
        /// </summary>
        [HttpPost("messagerie/{identifiant:long}/repondre")]
        [SwaggerResponse(200, "Réponse envoyée.")]
        [SwaggerResponse(404, "Message d'origine introuvable.")]
        public async Task<IActionResult> RepondreMessage(
            long identifiant,
            [FromBody] ReponseMessageRequest model,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromServices] SchoolWebApp.Domain.Emails.IMessagerieService support,
            [FromServices] SchoolWebApp.Domain.Emails.IServiceEmail email,
            [FromServices] SchoolWebApp.Domain.Repositories.IBannissementRepository bannis,
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            CancellationToken ct,
            [FromQuery] string? boite = null)
        {
            var (messagerie, b, auteur, refus) = await ChoisirBoiteAsync(boite, boites, support, ct);
            if (refus is not null) return refus;

            if (string.IsNullOrWhiteSpace(model?.Texte))
            {
                return BadRequest(new { message = "La réponse est vide." });
            }

            // LES COPIES (19/10/2026) : lues, vérifiées, et refusées si bannies.
            var (copies, fauteCopies) = SchoolWebApp.Domain.Emails.ListeAdresses.Lire(model.Cc);
            var (cachees, fauteCachees) = SchoolWebApp.Domain.Emails.ListeAdresses.Lire(model.Cci, copies);
            if ((fauteCopies ?? fauteCachees) is string faute) return BadRequest(new { message = faute });
            if (await PremiereBannieAsync(bannis, copies.Concat(cachees), ct) is string bannie)
            {
                return BadRequest(new { message = $"L'adresse {bannie} est bannie : elle ne reçoit plus aucun courriel." });
            }

            // Le texte saisi devient des paragraphes, échappé comme celui d'une
            // diffusion : le même service, donc la même règle, et aucun HTML de
            // l'administrateur ne part tel quel.
            var diffusion = HttpContext.RequestServices.GetRequiredService<IDiffusionService>();
            var corps = diffusion.ComposerCorps(model.Texte, 0);

            // La réponse part par la boîte du support, pas par le service d'envoi
            // filtré : le bannissement se vérifie donc ici, dès que l'adresse de
            // l'expéditeur est connue — dans la composition.
            var expediteurBanni = false;

            // SA SIGNATURE (17/10/2026) : son modèle, à son nom, son rôle, son
            // adresse — ou, depuis la boîte support, « L'équipe Mimia » comme avant.
            var signature = b is null
                ? SchoolWebApp.Domain.Emails.SignatureRendu.Equipe
                : await boites.SignatureHtmlAsync(b, ct);

            // LA COMPOSITION EST PASSÉE AU SERVICE, PAS FAITE AVANT.
            //
            // Elle a besoin du message d'origine ; le lire ici obligeait à
            // ouvrir une connexion IMAP de plus, et la deuxième réponse
            // consécutive butait sur la limite de l'hébergeur.
            var envoye = await messagerie.RepondreAsync((uint)identifiant, async origine =>
            {
                // UNE ADRESSE BANNIE NE REÇOIT PLUS RIEN, réponse du support
                // comprise. Lever ici interrompt l'envoi avant qu'il parte.
                if (await bannis.EstBanniAsync(origine.DeAdresse, ct))
                {
                    expediteurBanni = true;
                    throw new InvalidOperationException("Adresse bannie : reponse non envoyee.");
                }

                var sujet = string.IsNullOrWhiteSpace(origine.Sujet)
                    ? "Votre message"
                    : origine.Sujet!;

                return await email.ComposerAsync(sujet, "reponse-support", new Dictionary<string, string>
                {
                    ["titre"] = sujet,

                    // LE NOM ENTIER, DANS LE BON ORDRE (Camara, le 18/10/2026 :
                    // « il y a écrit Camara Minamba, et le mail n'a pris que
                    // Camara »). On ne prenait que le premier mot du nom affiché,
                    // or beaucoup l'écrivent « Nom Prénom ». Un parent qui a un
                    // compte est salué par le prénom et le nom de son compte ;
                    // sinon, par le nom affiché en entier. Sans nom, « Bonjour, ».
                    ["salutation"] = Salutation(origine.DeNom, await depot.SignataireAsync(origine.DeAdresse, ct)),

                    // Vrai pour tout le monde, y compris pour qui n'a pas de compte.
                    ["mentionPied"] =
                        b is null
                            ? "Vous recevez ce message en réponse à votre demande adressée au support de Mimia."
                            : "Vous recevez ce message en réponse à votre courriel à Mimia.",

                    ["corpsReponse"] = corps,
                    ["signature"] = signature,
                    ["dateOrigine"] = origine.Date.ToString("dd/MM/yyyy"),

                    // Le message d'origine repris en citation. Tronqué : un fil
                    // de dix échanges recopié en entier ferait un courriel
                    // illisible, et le parent a déjà sa propre copie.
                    ["messageOrigine"] = System.Net.WebUtility.HtmlEncode(
                        Tronquer(origine.Texte ?? origine.Extrait ?? string.Empty, 600))
                        .Replace("\n", "<br>"),
                });
            }, ct, copies, cachees);

            if (expediteurBanni)
            {
                return BadRequest(new { message = "Cette adresse est bannie : elle ne reçoit plus aucun courriel." });
            }

            if (!envoye.Envoye)
            {
                return StatusCode(500, new
                {
                    message = "La réponse n'a pas pu être envoyée.",

                    // LE DÉTAIL TECHNIQUE REMONTE, ET C'EST ASSUMÉ. Seul un
                    // administrateur voit cet écran, et « réessayez dans un
                    // instant » ne dit pas s'il faut réessayer, changer un mot
                    // de passe, ou appeler l'hébergeur.
                    detail = envoye.Detail,
                });
            }

            _logger.LogWarning(
                "Reponse envoyee a {Destinataire}. Serveur : {Accuse}. Copie deposee : {Copie}",
                envoye.Destinataire, envoye.Accuse, envoye.CopieDeposee);

            // La réponse est partie : son brouillon n'a plus lieu d'être.
            if (auteur is int redacteur)
            {
                await depot.SupprimerBrouillonPourAsync(redacteur, CleBoite(boite), identifiant, ct);
            }

            return Ok(new
            {
                message = "Réponse envoyée.",
                destinataire = envoye.Destinataire,
                copies,
                copiesCachees = cachees,
                accuse = envoye.Accuse,
                copieDeposee = envoye.CopieDeposee,
            });
        }

        /// <summary>La première adresse bannie de la liste, ou null.</summary>
        private static async Task<string?> PremiereBannieAsync(
            SchoolWebApp.Domain.Repositories.IBannissementRepository bannis, IEnumerable<string> adresses, CancellationToken ct)
        {
            foreach (var adresse in adresses)
            {
                if (await bannis.EstBanniAsync(adresse, ct)) return adresse;
            }
            return null;
        }

        /// <summary>« Bonjour Marie Dupont, » ou « Bonjour, » — jamais « Bonjour , ».</summary>
        private static string Salutation(string? nomAffiche, SchoolWebApp.Domain.Repositories.SignataireAdmin? compte = null)
        {
            var duCompte = compte is null
                ? null
                : string.Join(' ', new[] { compte.Prenom, compte.Nom }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));
            var nom = string.IsNullOrWhiteSpace(duCompte)
                ? System.Text.RegularExpressions.Regex.Replace(nomAffiche ?? string.Empty, @"\s+", " ").Trim().Trim('"')
                : duCompte;

            // Une adresse électronique en guise de nom — « jean.dupont@… » —
            // arrive quand le client de messagerie n'envoie pas de nom
            // affiché. L'utiliser donnerait « Bonjour jean.dupont@gmail.com, ».
            if (string.IsNullOrWhiteSpace(nom) || nom.Contains('@'))
            {
                return "Bonjour,";
            }

            return $"Bonjour {System.Net.WebUtility.HtmlEncode(nom)},";
        }

        private static string Tronquer(string texte, int taille) =>
            texte.Length <= taille ? texte : texte[..taille] + "…";

        // ------------------------------------------------------------------
        // Diffusion d'un message à tous les parents
        // ------------------------------------------------------------------

        /// <summary>
        /// Cinq mégaoctets par requête, images et documents confondus.
        ///
        /// Ce n'est pas une limite de stockage mais de DÉLIVRABILITÉ : au-delà,
        /// beaucoup de messageries refusent le message ou le classent en
        /// indésirable. Un courriel de dix mégaoctets envoyé à trois cents
        /// parents, c'est aussi trois gigaoctets sortants.
        /// </summary>
        private const int TailleMaxDiffusion = 5 * 1024 * 1024;

        /// <summary>
        /// Rend le message en HTML sans l'envoyer à personne.
        ///
        /// L'APERÇU N'EST PAS UN CONFORT, C'EST LE GARDE-FOU.
        /// Une diffusion part chez tous les clients et ne se rattrape pas. Le
        /// seul moment où l'on peut encore corriger une image mal placée ou une
        /// coquille, c'est avant. Rendu par le MÊME code que l'envoi, sinon
        /// l'aperçu montrerait autre chose que ce qui part.
        /// </summary>
        [HttpPost("diffusion/apercu")]
        [RequestSizeLimit(TailleMaxDiffusion)]
        [SwaggerResponse(200, "Le message rendu en HTML.")]
        public async Task<IActionResult> ApercuDiffusion(
            [FromForm] string sujet,
            [FromForm] string titre,
            [FromForm] string texte,
            [FromServices] IDiffusionService diffusion,
            [FromServices] SchoolWebApp.Domain.Emails.IServiceEmail email,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromForm] List<IFormFile>? images = null,
            [FromForm] List<IFormFile>? documents = null,
            [FromQuery] bool signature = false,
            [FromQuery] string? boite = null,
            [FromQuery] string? mode = null,
            CancellationToken ct = default,
            [FromQuery] string? codePromo = null,
            [FromServices] SchoolWebApp.Api.Services.Paiement.ICodePromoMail? codesPromo = null)
        {
            // L'APERÇU SELON LA CASE « PROMOTION » (20/11/2026) : cochée (`mode=offres`, à tous ou à un parent), il montre
            // le lien de désinscription et le pied commercial ; décochée, ni l'un ni l'autre.
            var offres = ModeDiffusion.Lire(mode) == ModeDiffusion.Offres;

            // LES VARIABLES DU CODE PROMO DANS L'APERÇU D'UN MESSAGE SANS TEMPLATE (Camara, 05/12/2026 : « je ne récupère
            // pas les valeurs quand j'utilise les variables en mode HTML ») : lues comme à l'envoi, dans la table des codes.
            var variablesApercu = offres ? LienDesinscriptionApercu() : signature ? null : SansLienDesinscription();
            // LE BLOC « CODE PROMO » MIS EN VALEUR (Min's 4605) : un code choisi l'ajoute, même sans variable dans le texte.
            var typeBloc = signature ? SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Libre : SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Generique;
            var avecBloc = codesPromo is not null
                           && SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Actif(codePromo, typeBloc, sujet, titre, texte);
            Dictionary<string, ValeurVariable>? valeursBloc = null;
            if (codesPromo is not null
                && (avecBloc || SchoolWebApp.Api.Services.Paiement.CodePromoMail.Emploie(sujet, titre, texte)))
            {
                var (promo, refusPromo, _) = await codesPromo.VariablesAsync(codePromo, ct);
                if (refusPromo is not null) return BadRequest(new { code = "code_promo_refuse", message = refusPromo });
                valeursBloc = promo;
                variablesApercu ??= SansLienDesinscription();
                foreach (var (cle, valeur) in promo!) variablesApercu[cle] = valeur;
            }

            var valeurs = new Dictionary<string, string>
            {
                ["titre"] = sujet ?? string.Empty,
                // Le Titre est du texte, échappé comme à l'envoi (22/11/2026).
                ["titreMessage"] = System.Net.WebUtility.HtmlEncode(titre ?? string.Empty),
                // `{{lien_desinscription}}` montré à sa place dans l'aperçu d'une diffusion (19/11/2026) ; il ne mène nulle part d'ici.
                ["corpsMessage"] = diffusion.ComposerCorps(texte ?? string.Empty, images?.Count ?? 0, variablesApercu),
                ["blocPiecesJointes"] = diffusion.ComposerPiecesJointes(
                    documents?.Select(d => d.FileName).ToList() ?? []),
                // LE LIEN DE DÉSABONNEMENT DANS L'APERÇU D'UNE OFFRE : à l'envoi,
                // chaque parent a le sien ; l'aperçu le montre à sa place (il ne
                // mène nulle part d'ici). Sans la case « Promotion », ni « Écrire à
                // un parent » ni le « Message de diffusion » n'en ont (20/11/2026).
                ["mentionPied"] = offres
                    ? diffusion.ComposerMentionPied("#", SchoolWebApp.Domain.Models.CategorieDesabonnement.Diffusion)
                    : diffusion.ComposerMentionPied(),
            };

            // LA SIGNATURE DANS L'APERÇU — Camara, le 17/10/2026 : « on ne voit pas
            // réellement la forme du mail qui va partir ». « Écrire à un parent »
            // signe de son nom : l'aperçu aussi. Une diffusion à tous, non.
            if (signature && (await boites.ExpediteurAsync(EstSupport(boite), ct)).Expediteur is { } signataire)
            {
                valeurs["signature"] = signataire.Signature;
            }

            // LE MODE « HTML COMPLET » (24/11/2026) : l'aperçu montre le HTML collé tel qu'il partira (même composition
            // que l'envoi), le lien de désinscription à sa place s'il s'agit d'une promotion.
            if (SchoolWebApp.Domain.Emails.HtmlComplet.Est(texte))
            {
                valeurs["corpsMessage"] = string.Empty;
                valeurs[SchoolWebApp.Domain.Emails.HtmlComplet.Cle] = diffusion.ComposerHtmlComplet(
                    texte!, variablesApercu ?? SansLienDesinscription());
            }

            if (avecBloc && valeursBloc is not null)
            {
                SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Inserer(valeurs, SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Composer(
                    typeBloc, valeursBloc, (HttpContext?.RequestServices?.GetService<Microsoft.Extensions.Options.IOptions<SchoolWebApp.Domain.Emails.OptionsEmail>>()?.Value.UrlSite ?? "https://mimia.fr").TrimEnd('/')));
            }

            var html = await email.RendreAsync(sujet ?? string.Empty, "diffusion", valeurs);

            // LES IMAGES, EN BASE64 POUR L'APERÇU SEULEMENT.
            //
            // Dans le courriel ce sont des pièces liées (`cid:`), que le
            // navigateur ne sait pas résoudre. Sans cette substitution l'aperçu
            // afficherait des cadres vides là où le parent verra des images —
            // et on croirait à un défaut.
            for (var i = 0; i < (images?.Count ?? 0); i++)
            {
                var image = images![i];
                using var memoire = new MemoryStream();
                await image.CopyToAsync(memoire);

                html = html.Replace(
                    $"cid:diffusion{i + 1}",
                    $"data:{image.ContentType};base64,{Convert.ToBase64String(memoire.ToArray())}");
            }

            return Content(html, "text/html");
        }

        // L'ANCIEN `POST /admin/diffusion` (envoi libre à TOUS, sans template) EST SUPPRIMÉ (20/11/2026, revue d'Omar du
        // lot v4). L'écran ne s'en servait plus depuis les templates : la diffusion part par
        // `POST /admin/modeles-mail/{id}/diffusion`, qui porte la case « Promotion » (`mode=offres`) et refuse
        // `{{lien_desinscription}}` sans elle. Gardée, cette route aurait envoyé à tous sans case ni garde-fou.
        // L'aperçu (`diffusion/apercu`), le décompte (`diffusion/destinataires`) et le suivi (`diffusion/etat`) restent.

        private static Dictionary<string, ValeurVariable> LienDesinscriptionApercu()
        {
            var variables = new Dictionary<string, ValeurVariable>();
            DiffusionService.AjouterLienDesinscription(variables, "#");
            return variables;
        }

        private static Dictionary<string, ValeurVariable> SansLienDesinscription()
        {
            var variables = new Dictionary<string, ValeurVariable>();
            DiffusionService.RetirerLienDesinscription(variables);
            return variables;
        }

        /// <summary>
        /// COMBIEN LA RECEVRONT : le nombre que l'écran affiche, calculé par la MÊME requête que l'envoi (adresse non
        /// bannie, une adresse comptée une fois). Par défaut le « Message de diffusion », à tous les parents joignables ;
        /// `mode=offres` : « Offres et promotions », aux seuls parents qui ont consenti aux offres (20/11/2026).
        /// </summary>
        [HttpGet("diffusion/destinataires")]
        [SwaggerResponse(200, "Le nombre de parents qui recevraient une diffusion maintenant.")]
        [SwaggerResponse(400, "Mode d'envoi inconnu.")]
        public async Task<IActionResult> CompterDestinatairesDiffusion(
            [FromServices] IEnvoiAutomatiqueRepository envois, CancellationToken ct,
            [FromQuery] string? mode = null, [FromQuery] string? segments = null)
        {
            if (ModeDiffusion.Lire(mode) is not { } modeLu) return BadRequest(new { message = "Mode d'envoi inconnu." });

            // LES GROUPES COCHÉS (04/12/2026) : le décompte suit la même requête que l'envoi ; aucun groupe = tous.
            var faute = ModelesMailController.VerifierSegments(segments, out var groupes);
            if (faute is not null) return BadRequest(new { message = faute });

            var nombre = groupes.Count == 0
                ? (await envois.GetDestinatairesAsync(modeLu, ct)).Count
                : (await envois.GetDestinatairesAsync(modeLu, groupes, DateTime.UtcNow, ct)).Count;

            return Ok(new { nombre, mode = modeLu });
        }

        /// <summary>
        /// « DÉJÀ REÇU CE MODÈLE » / « UN MAIL LUI EST DÉJÀ PARTI AUJOURD'HUI » — Min's, le 13/12/2026 (oui 7231, point 6) :
        /// les destinataires concernés, AVANT l'envoi, pour que l'admin les exclue en un clic (pas de blocage). Avec
        /// `destinataire` : cette seule adresse (envoi à un parent) ; sinon, les destinataires de la diffusion (même requête
        /// que l'envoi, mode et groupes compris). `sujet` : l'objet du modèle à envoyer.
        /// </summary>
        [HttpGet("diffusion/deja-servis")]
        [SwaggerResponse(200, "Les destinataires qui ont déjà reçu ce modèle, ou un courriel dans les 24 h.")]
        [SwaggerResponse(400, "Mode d'envoi inconnu.")]
        [SwaggerResponse(403, "Pas le droit de l'onglet « Mails ».")]
        public async Task<IActionResult> DejaServis(
            [FromServices] IEnvoiAutomatiqueRepository envois,
            [FromServices] SchoolWebApp.Api.Services.Notifications.IPlafondMarketing plafond,
            [FromServices] Api.Utils.ICurrentUserAccessor utilisateur,
            CancellationToken ct,
            [FromQuery] string? sujet = null, [FromQuery] string? destinataire = null,
            [FromQuery] string? mode = null, [FromQuery] string? segments = null)
        {
            // LE DROIT DE L'ONGLET « MAILS » (Omar, 13/12/2026) : la route dit quand une adresse a reçu un courriel et
            // lequel ; un admin sans l'onglet ne la lit pas (403), le super-administrateur passe toujours.
            if (!EstSuperAdministrateur()
                && !(await _adminService.GetOngletsAdminParMailAsync(utilisateur?.Mail)).Contains(OngletsAdmin.Mails))
            {
                return StatusCode(403, new { message = "Vous n'avez pas le droit de l'onglet Mails." });
            }

            List<(int? ParentId, string Mail, string? Prenom)> cibles;
            if (!string.IsNullOrWhiteSpace(destinataire))
            {
                cibles = [(null, destinataire.Trim(), null)];
            }
            else
            {
                if (ModeDiffusion.Lire(mode) is not { } modeLu) return BadRequest(new { message = "Mode d'envoi inconnu." });
                var faute = ModelesMailController.VerifierSegments(segments, out var groupes);
                if (faute is not null) return BadRequest(new { message = faute });

                var liste = groupes.Count == 0
                    ? await envois.GetDestinatairesAsync(modeLu, ct)
                    : await envois.GetDestinatairesAsync(modeLu, groupes, DateTime.UtcNow, ct);
                cibles = liste.Select(d => ((int?)d.ParentId, d.Mail, d.Prenom)).ToList();
            }

            var maintenant = DateTime.UtcNow;
            var avertis = await plafond.AvertissementsAsync(cibles, sujet, maintenant, ct);

            return Ok(new
            {
                parents = avertis.Select(a => new
                {
                    parentId = a.ParentId,
                    mail = a.Mail,
                    prenom = a.Prenom,
                    modeleRecuLe = a.ModeleRecuLeUtc,
                    dernierMailLe = a.DernierMailLeUtc,
                    dernierMailSujet = a.DernierMailSujet,
                }),
            });
        }

        /// <summary>
        /// LES GROUPES DE PARENTS PROPOSÉS À LA DIFFUSION (Camara, 04/12/2026), chacun avec le nombre de parents qu'il
        /// compte pour ce mode (case « Promotion » : seulement ceux qui acceptent les offres).
        /// </summary>
        [HttpGet("diffusion/groupes")]
        [SwaggerResponse(200, "Les groupes et leur décompte.")]
        [SwaggerResponse(400, "Mode d'envoi inconnu.")]
        public async Task<IActionResult> GroupesDiffusion(
            [FromServices] IEnvoiAutomatiqueRepository envois, CancellationToken ct, [FromQuery] string? mode = null)
        {
            if (ModeDiffusion.Lire(mode) is not { } modeLu) return BadRequest(new { message = "Mode d'envoi inconnu." });

            return Ok(await envois.GetGroupesDiffusionAsync(modeLu, DateTime.UtcNow, ct));
        }

        /// <summary>L'avancement, interrogé par l'écran pendant l'envoi.</summary>
        [HttpGet("diffusion/etat")]
        [SwaggerResponse(200, "État de la diffusion.", typeof(EtatDiffusion))]
        public IActionResult LireEtatDiffusion([FromServices] IDiffusionService diffusion) =>
            Ok(diffusion.Etat);

        /// <summary>
        /// Écrit à UN parent, dans la même mise en page que la diffusion.
        ///
        /// MÊME COMPOSITION, UN SEUL DESTINATAIRE.
        /// `IDiffusionService.ComposerCorps` et le gabarit « diffusion » sont
        /// réutilisés tels quels : ce parent voit la même mise en page qu'une
        /// diffusion générale, avec ses propres images et pièces jointes.
        /// `DiffuserAsync` avec une liste d'un seul destinataire fait
        /// exactement ce qu'il faut — pas de second chemin d'envoi à
        /// entretenir.
        ///
        /// SYNCHRONE, CONTRAIREMENT À LA DIFFUSION. Un seul message se compose
        /// et s'envoie en une poignée de secondes, largement sous le délai qui
        /// ferait expirer la requête. Le suivi d'avancement de la diffusion en
        /// masse n'a pas de sens pour un message à un seul destinataire.
        /// </summary>
        [HttpPost("mails/parent")]
        [RequestSizeLimit(TailleMaxDiffusion)]
        [SwaggerResponse(200, "Message envoyé.")]
        [SwaggerResponse(400, "Adresse, objet ou message manquant ou invalide.")]
        [SwaggerResponse(502, "L'envoi a échoué.")]
        public async Task<IActionResult> EnvoyerMailParent(
            [FromForm] string destinataire,
            [FromForm] string sujet,
            [FromForm] string titre,
            [FromForm] string texte,
            [FromServices] IDiffusionService diffusion,
            [FromServices] SchoolWebApp.Domain.Emails.IServiceEmail email,
            [FromServices] SchoolWebApp.Domain.Repositories.IBannissementRepository bannis,
            [FromServices] SchoolWebApp.Api.Services.IBoitesAdminService boites,
            [FromForm] List<IFormFile>? images = null,
            [FromForm] List<IFormFile>? documents = null,
            [FromQuery] string? boite = null,
            [FromForm] List<string>? cc = null,
            [FromForm] List<string>? cci = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(sujet) || string.IsNullOrWhiteSpace(texte))
            {
                return BadRequest(new { message = "L'objet et le message sont obligatoires." });
            }

            // L'ENVOI LIBRE EST TOUJOURS UNE CORRESPONDANCE (20/11/2026, revue d'Omar du lot v4) : pas de case
            // « Promotion » ici (une promotion sans template passe par un template créé à la volée, dont l'endpoint
            // contrôle le consentement). `{{lien_desinscription}}` y est donc refusé, comme partout sans la case.
            if (DiffusionService.ContientLienDesinscription(sujet, titre, texte))
            {
                return BadRequest(new { code = "lien_sans_promotion", message = DiffusionService.RefusLienDansInformation });
            }

            // SOUS SON ADRESSE ET AVEC SA SIGNATURE (17/10/2026) : le parent
            // répond directement à la personne qui lui a écrit. Depuis la boîte
            // Support : sous support@mimia.fr, signé « L'équipe Mimia ».
            var (b, nonPrete) = await boites.ExpediteurAsync(EstSupport(boite), ct);
            if (b is null) return EstSupport(boite)
                ? StatusCode(503, new { message = "La boîte du support n'est pas configurée sur le serveur." })
                : BoiteIndisponible(nonPrete);

            var adresse = destinataire?.Trim() ?? string.Empty;

            try
            {
                _ = new System.Net.Mail.MailAddress(adresse);
            }
            catch (FormatException)
            {
                return BadRequest(new { message = "L'adresse du parent n'est pas valide." });
            }

            // Une adresse bannie ne reçoit plus rien : on le dit, au lieu de
            // laisser le service d'envoi l'écarter et répondre « échec ».
            if (await bannis.EstBanniAsync(adresse, ct))
            {
                return BadRequest(new { message = "Cette adresse est bannie : elle ne reçoit plus aucun courriel." });
            }

            // LES COPIES ET COPIES CACHÉES (19/10/2026), comme sur Gmail.
            var (copies, fauteCopies) = SchoolWebApp.Domain.Emails.ListeAdresses.Lire(cc, [adresse]);
            var (cachees, fauteCachees) = SchoolWebApp.Domain.Emails.ListeAdresses.Lire(cci, copies.Append(adresse));
            if ((fauteCopies ?? fauteCachees) is string faute) return BadRequest(new { message = faute });
            if (await PremiereBannieAsync(bannis, copies.Concat(cachees), ct) is string bannie)
            {
                return BadRequest(new { message = $"L'adresse {bannie} est bannie : elle ne reçoit plus aucun courriel." });
            }

            var lues = await LirePiecesAsync(images, "diffusion");
            var jointes = await LirePiecesAsync(documents, null);

            var valeurs = new Dictionary<string, string>
            {
                ["titre"] = sujet,
                // Le Titre est du texte, échappé comme à l'envoi (22/11/2026).
                ["titreMessage"] = System.Net.WebUtility.HtmlEncode(titre ?? sujet),
                ["corpsMessage"] = diffusion.ComposerCorps(texte, lues.Count),
                ["blocPiecesJointes"] =
                    diffusion.ComposerPiecesJointes(jointes.Select(d => d.NomFichier).ToList()),
                ["mentionPied"] = diffusion.ComposerMentionPied(),
                ["signature"] = b.Signature,
            };

            var resultat = await email.DiffuserAsync(
                new[] { adresse }, sujet, "diffusion", valeurs, lues, jointes, ct: ct, expediteur: b.Expediteur,
                copies: copies, copiesCachees: cachees);

            if (resultat.Envoyes == 0)
            {
                return StatusCode(502, new { message = "Le message n'a pas pu être envoyé." });
            }

            _logger.LogInformation(
                "MAIL PARENT ENVOYE a {Destinataire} : « {Sujet} », {Images} image(s), {Docs} document(s).",
                adresse, sujet, lues.Count, jointes.Count);

            // UNE COPIE DANS « MESSAGES ENVOYÉS » (17/10/2026) : parti par le
            // service d'envoi, le message n'apparaîtrait sinon nulle part dans sa boîte.
            var copieDeposee = await b.Boite.DeposerCopieAsync(
                adresse, sujet, await email.ComposerAsync(sujet, "diffusion", valeurs), lues, jointes, ct, copies, cachees);

            // EN DÉVELOPPEMENT, LE DÉTOUR SE DIT : le message est parti vers
            // l'adresse de redirection, pas vers ce parent.
            var redirection = HttpContext.RequestServices
                .GetService<Microsoft.Extensions.Options.IOptions<SchoolWebApp.Domain.Emails.OptionsEmail>>()?.Value.RedirectionDev;
            return Ok(new { message = "Message envoyé.", redirection, copieDeposee });
        }

        /// <summary>
        /// Charge les fichiers en mémoire.
        ///
        /// Les octets ne sont NULLE PART persistés : une diffusion vit le temps
        /// d'un envoi. Les garder demanderait une table, une purge, et une
        /// réponse à « pendant combien de temps » — pour des fichiers qu'on ne
        /// renverra jamais.
        /// </summary>
        private static async Task<IReadOnlyList<SchoolWebApp.Domain.Emails.PieceMail>> LirePiecesAsync(
            List<IFormFile>? fichiers, string? prefixeReference)
        {
            if (fichiers is null || fichiers.Count == 0) return [];

            var pieces = new List<SchoolWebApp.Domain.Emails.PieceMail>();

            for (var i = 0; i < fichiers.Count; i++)
            {
                var fichier = fichiers[i];
                if (fichier.Length == 0) continue;

                using var memoire = new MemoryStream();
                await fichier.CopyToAsync(memoire);

                pieces.Add(new SchoolWebApp.Domain.Emails.PieceMail(
                    // La référence suit le rang : `[image:1]` dans le texte
                    // désigne la première image envoyée. C'est le contrat entre
                    // l'écran et le serveur, et il tient à cet ordre.
                    prefixeReference is null ? string.Empty : $"{prefixeReference}{i + 1}",
                    Path.GetFileName(fichier.FileName),
                    string.IsNullOrWhiteSpace(fichier.ContentType)
                        ? "application/octet-stream"
                        : fichier.ContentType,
                    memoire.ToArray()));
            }

            return pieces;
        }

        [HttpPut("eleves/{id:int}")]
        [SwaggerResponse(200, "Profil mis à jour.", typeof(EleveAdmin))]
        [SwaggerResponse(404, "Profil inexistant.")]
        public async Task<IActionResult> ModifierEleve(int id, [FromBody] EleveAdminRequest model)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            try
            {
                var eleve = await _adminService.ModifierEleveAsync(
                    id, model.Prenom, model.Nom, model.Age, model.NiveauScolaireId, model.Sexe,
                    model.AcademieId, model.Lv2Espagnol, model.Specialites, model.Avatar);

                return eleve is null ? NotFound() : Ok(eleve);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la modification de l'eleve {EleveId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// LE PROFIL COMPLET D'UN ENFANT, COMME LE LIT SON PARENT — Camara, le 05/12/2026 : « que la modification d'un
        /// enfant dans l'admin soit comme dans la vue parent, pour que je puisse tout modifier ». Langues, filière,
        /// établissement, besoins particuliers compris.
        /// </summary>
        [HttpGet("eleves/{id:int}/profil")]
        [SwaggerResponse(200, "Le profil, sous la forme que lit le parent.", typeof(EleveViewModel))]
        [SwaggerResponse(404, "Profil inexistant.")]
        public async Task<IActionResult> GetProfilEleve(int id, [FromServices] Builders.IEleveViewModelBuilder eleves)
        {
            var eleve = await eleves.GetEleveAdminAsync(id);
            return eleve is null ? NotFound() : Ok(eleve);
        }

        /// <summary>
        /// ENREGISTRE LE PROFIL COMPLET, PAR LE MÊME CODE QUE LE PARENT (`UpdateEleveAsync`) : les mêmes règles de
        /// classe, de langues, de spécialités et de filière. Le parent de l'enfant est relu en base, jamais pris dans la
        /// requête. L'établissement garde sa route (`eleves/{id}/etablissement`).
        /// </summary>
        [HttpPut("eleves/{id:int}/profil")]
        [SwaggerResponse(200, "Profil mis à jour.", typeof(EleveViewModel))]
        [SwaggerResponse(400, "Classe invalide.")]
        [SwaggerResponse(404, "Profil inexistant.")]
        public async Task<IActionResult> ModifierProfilEleve(
            int id,
            [FromBody] EleveRequest model,
            [FromServices] Builders.IEleveViewModelBuilder eleves,
            [FromServices] IEleveService service,
            [FromServices] Api.Utils.ICurrentUserAccessor utilisateur)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            try
            {
                var existant = await service.GetEleveByIdAsync(id);
                if (existant is null) return NotFound();

                model.Id = id;
                var eleve = await eleves.UpdateEleveAsync(model, existant.ParentId);
                if (eleve is null) return BadRequest(new { message = "Cette classe ne peut pas être choisie." });

                _logger.LogWarning(
                    "Profil de l'enfant {EleveId} modifie par l'administration ({Admin}) pour le parent {ParentId}.",
                    id, utilisateur?.Mail, existant.ParentId);

                return Ok(eleve);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la modification complete de l'eleve {EleveId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Toutes les périodes de vacances, toutes zones et années — pour
        /// l'onglet « Périodes scolaires ». `CalendrierScolaireSyncWorker`
        /// les tient à jour tout seul chaque jour ; cet écran sert à
        /// corriger une date à la main quand la source officielle se trompe
        /// (voir `CalendrierScolaireApiService`), ou à ajouter une zone
        /// qu'elle ne couvre pas encore.
        /// </summary>
        [HttpGet("periodes-vacances")]
        [SwaggerResponse(200, "Toutes les periodes.", typeof(IEnumerable<Domain.Models.PeriodeVacances>))]
        public async Task<IActionResult> GetPeriodesVacances(
            [FromServices] IReferentielService referentiel) =>
            Ok(await referentiel.GetToutesLesPeriodesVacancesAsync());

        [HttpPost("periodes-vacances")]
        [SwaggerResponse(200, "La periode creee.", typeof(Domain.Models.PeriodeVacances))]
        [SwaggerResponse(400, "Requete invalide.")]
        public async Task<IActionResult> CreerPeriodeVacances(
            [FromBody] PeriodeVacancesRequest model, [FromServices] IReferentielService referentiel)
        {
            var faute = ValiderPeriodeVacances(model);
            if (faute is not null) return BadRequest(new { message = faute });

            try
            {
                var periode = await referentiel.AjouterPeriodeVacancesAsync(
                    model.Zone!.Trim(), model.AnneeScolaire!.Trim(), model.Libelle!.Trim(),
                    model.DateDebut!.Value, model.DateFin!.Value);

                return Ok(periode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la creation d'une periode de vacances.");
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        [HttpPut("periodes-vacances/{id:int}")]
        [SwaggerResponse(200, "La periode modifiee.", typeof(Domain.Models.PeriodeVacances))]
        [SwaggerResponse(400, "Requete invalide.")]
        [SwaggerResponse(404, "Periode inexistante.")]
        public async Task<IActionResult> ModifierPeriodeVacances(
            int id, [FromBody] PeriodeVacancesRequest model, [FromServices] IReferentielService referentiel)
        {
            var faute = ValiderPeriodeVacances(model);
            if (faute is not null) return BadRequest(new { message = faute });

            try
            {
                var periode = await referentiel.ModifierPeriodeVacancesAsync(
                    id, model.Zone!.Trim(), model.AnneeScolaire!.Trim(), model.Libelle!.Trim(),
                    model.DateDebut!.Value, model.DateFin!.Value);

                return periode is null ? NotFound() : Ok(periode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la modification de la periode de vacances {Id}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        [HttpDelete("periodes-vacances/{id:int}")]
        [SwaggerResponse(204, "Periode supprimee.")]
        [SwaggerResponse(404, "Periode inexistante.")]
        public async Task<IActionResult> SupprimerPeriodeVacances(
            int id, [FromServices] IReferentielService referentiel) =>
            await referentiel.SupprimerPeriodeVacancesAsync(id) ? NoContent() : NotFound();

        /// <summary>
        /// Une fin avant un début n'est pas rattrapable par la base : c'est
        /// exactement la coquille relevée sur la source officielle
        /// (Guadeloupe, Noël 2026-2027) que ce garde-fou empêche de ressaisir
        /// à la main par erreur.
        /// </summary>
        private static string? ValiderPeriodeVacances(PeriodeVacancesRequest model)
        {
            if (string.IsNullOrWhiteSpace(model.Zone)) return "La zone est obligatoire.";
            if (string.IsNullOrWhiteSpace(model.AnneeScolaire)) return "L'annee scolaire est obligatoire.";
            if (string.IsNullOrWhiteSpace(model.Libelle)) return "Le libelle est obligatoire.";
            if (model.DateDebut is null || model.DateFin is null) return "Les deux dates sont obligatoires.";
            if (model.DateFin < model.DateDebut) return "La date de fin ne peut pas précéder la date de début.";

            return null;
        }

        // -----------------------------------------------------------------
        // Événements en direct — pour ne plus sonder le serveur en boucle
        // -----------------------------------------------------------------

        /// <summary>
        /// Un flux tenu ouvert : chaque « signalement » ou « visite » publié
        /// via <see cref="IEvenementsAdminHub"/> arrive ici à la seconde,
        /// tant que l'onglet d'administration reste ouvert.
        /// </summary>
        /// <summary>
        /// Le silence maximal toléré sur le flux avant d'envoyer un signe de vie.
        ///
        /// Un onglet d'administration peut rester ouvert des heures sans qu'il
        /// se passe quoi que ce soit — c'est même le cas normal. Or une
        /// connexion muette est coupée par les intermédiaires bien avant :
        /// nginx abandonne au bout d'une minute d'inactivité. Sans ce
        /// battement, le flux tomberait donc en boucle toutes les minutes en
        /// production, et l'écran ne devrait ses mises à jour qu'à la
        /// reconnexion suivante.
        /// </summary>
        private static readonly TimeSpan IntervalleBattement = TimeSpan.FromSeconds(25);

        [HttpGet("evenements")]
        [SwaggerResponse(200, "Flux SSE des événements d'administration.")]
        public async Task Evenements(
            [FromServices] IEvenementsAdminHub hub,
            [FromServices] SchoolWebApp.Domain.Repositories.IMessagerieAdminRepository depot,
            [FromServices] Api.Utils.ICurrentUserAccessor utilisateur,
            CancellationToken ct)
        {
            // QUI ÉCOUTE (19/10/2026) : les courriels arrivés dans sa boîte ne
            // sont annoncés qu'à lui. Inconnu, il reçoit le reste comme avant.
            var parentId = (await depot.SignataireAsync(utilisateur.Mail, ct))?.ParentId;

            Response.Headers.ContentType = "text/event-stream";
            Response.Headers.CacheControl = "no-cache";
            Response.Headers.Connection = "keep-alive";

            HttpContext.Features
                .Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()
                ?.DisableBuffering();

            async Task EcrireAsync(string charge)
            {
                await Response.Body.WriteAsync(Encoding.UTF8.GetBytes(charge), ct);
                await Response.Body.FlushAsync(ct);
            }

            try
            {
                // LES EN-TÊTES PARTENT À LA CONNEXION, PAS AU PREMIER ÉVÉNEMENT.
                //
                // Les poser ne les envoie pas : ASP.NET attend la première
                // écriture pour ça. Et cette première écriture peut n'arriver
                // que dans trois heures, puisqu'elle dépend d'un signalement
                // qu'un parent n'a peut-être pas encore fait. D'ici là le
                // navigateur restait suspendu sur une requête sans réponse,
                // incapable de distinguer « connecté et en attente » de
                // « ignoré » — et le navigateur n'avait donc rien à refermer
                // proprement en quittant l'écran. Une ligne de commentaire SSE
                // (« : … »), que le navigateur lit et jette, suffit à trancher.
                await EcrireAsync(": connecté\n\n");

                await using var evenements = hub.SAbonnerAsync(parentId, ct).GetAsyncEnumerator(ct);

                // L'événement suivant n'est demandé QU'UNE FOIS, et attendu
                // d'un tour à l'autre : le redemander à chaque battement
                // ouvrirait une deuxième lecture sur la même file.
                var suivant = evenements.MoveNextAsync().AsTask();

                while (true)
                {
                    // Sans jeton d'annulation sur l'attente : un battement
                    // annulé laisserait derrière lui une tâche en échec que
                    // personne ne regarde. Il expire seul, la sortie se joue
                    // sur `suivant`.
                    var battement = Task.Delay(IntervalleBattement);

                    if (await Task.WhenAny(suivant, battement) == battement)
                    {
                        await EcrireAsync(": battement\n\n");
                        continue;
                    }

                    if (!await suivant) break;

                    // La charge arrive déjà en JSON, avec son `type`.
                    await EcrireAsync($"data: {evenements.Current}\n\n");

                    suivant = evenements.MoveNextAsync().AsTask();
                }
            }
            catch (OperationCanceledException)
            {
                // L'administrateur a fermé l'onglet — rien à signaler.
            }
        }

        // -----------------------------------------------------------------
        // Signalements — bouton « Signaler »
        // -----------------------------------------------------------------

        private static readonly HashSet<string> SignalementCategoriesConnues =
            new(StringComparer.OrdinalIgnoreCase) { "PROFESSEUR", "TECHNIQUE", "SUGGESTION", "AUTRE" };

        private static readonly HashSet<string> SignalementEtatsConnus =
            new(StringComparer.OrdinalIgnoreCase) { "nouveau", "en_cours", "traite" };

        [HttpGet("signalements")]
        [SwaggerResponse(200, "Tous les signalements.", typeof(IEnumerable<Signalement>))]
        public async Task<IActionResult> GetSignalements(
            [FromServices] ISignalementService signalements, CancellationToken ct) =>
            Ok(await signalements.GetTousAsync(ct));

        [HttpPost("signalements")]
        [SwaggerResponse(200, "Le signalement cree.", typeof(Signalement))]
        [SwaggerResponse(400, "Requete invalide.")]
        public async Task<IActionResult> CreerSignalement(
            [FromBody] SignalementAdminRequest model,
            [FromServices] ISignalementService signalements,
            [FromServices] IParentService parentService,
            CancellationToken ct)
        {
            var faute = ValiderSignalement(model, exigerParentMail: true);
            if (faute is not null) return BadRequest(new { message = faute });

            var parent = await parentService.GetParentByMailAsync(model.ParentMail!.Trim());
            if (parent is null)
            {
                return BadRequest(new { message = "Aucun parent ne correspond à cette adresse." });
            }

            try
            {
                var signalement = await signalements.CreerAsync(
                    parent.Id, null, model.Categorie!.Trim().ToUpperInvariant(),
                    model.Description!.Trim(), ct);

                // L'état par défaut est "nouveau" : une saisie initiale dans
                // un autre état n'est pas un CHANGEMENT vécu par le parent,
                // donc pas d'e-mail ici — contrairement à la modification
                // ci-dessous.
                var etatDemande = model.Etat?.Trim().ToLowerInvariant();
                if (!string.IsNullOrWhiteSpace(etatDemande) && etatDemande != "nouveau")
                {
                    signalement = await signalements.ModifierAsync(
                        signalement.Id, signalement.Categorie!, signalement.Description!,
                        etatDemande, ct: ct) ?? signalement;
                }

                return StatusCode(201, signalement);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la creation manuelle d'un signalement.");
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        [HttpPut("signalements/{id:int}")]
        [SwaggerResponse(200, "Le signalement modifie.", typeof(Signalement))]
        [SwaggerResponse(400, "Requete invalide.")]
        [SwaggerResponse(404, "Signalement inexistant.")]
        public async Task<IActionResult> ModifierSignalement(
            int id, [FromBody] SignalementAdminRequest model,
            [FromServices] ISignalementService signalements,
            [FromServices] Domain.Emails.IServiceEmail email,
            [FromServices] IJeuxDeTestsRepository jeux,
            [FromServices] IRolesRepository roles,
            [FromServices] IReglageRepository reglages,
            CancellationToken ct)
        {
            var faute = ValiderSignalement(model, exigerParentMail: false);
            if (faute is not null) return BadRequest(new { message = faute });

            var avant = await signalements.GetByIdAsync(id, ct);
            if (avant is null) return NotFound();

            var categorie = model.Categorie!.Trim().ToUpperInvariant();
            var etat = model.Etat!.Trim().ToLowerInvariant();

            try
            {
                var apres = await signalements.ModifierAsync(
                    id, categorie, model.Description!.Trim(), etat, model.Competence, ct);

                if (apres is null) return NotFound();

                // LA LIGNE DU JEU DE TEST SUIT LA MODIFICATION — Camara, le 06/11/2026 : « quand je modifie, ça ne
                // modifie pas le ticket dans les jeux de test ». Compétence et description y redescendent, avant
                // un éventuel courriel « prêt à être testé » qui les cite.
                if (avant.EstAdmin && apres.LigneDeTestId is int ligneModifiee && !string.IsNullOrWhiteSpace(apres.Competence))
                {
                    if (!await jeux.MettreAJourLigneDeSignalementAsync(ligneModifiee, apres.Competence, apres.Description, ct))
                    {
                        _logger.LogWarning("Signalement {Id} modifie : sa ligne de test {Ligne} n'existe plus.", id, ligneModifiee);
                    }
                }

                // UN MAIL SEULEMENT SI L'ÉTAT A VRAIMENT CHANGÉ.
                //
                // Corriger une faute de frappe dans la description ne doit
                // pas relancer un message au parent — seule une vraie
                // progression du traitement le justifie.
                // LE SIGNALEMENT D'UN ADMINISTRATEUR (05/11/2026) : pas de mail à son auteur. Passé à « Traité »,
                // sa ligne de jeu de test repasse « à tester », et la personne qui teste est prévenue.
                if (avant.EstAdmin)
                {
                    if (etat == "traite" && avant.Etat != "traite" && apres.LigneDeTestId is int ligneId)
                    {
                        await PreparerLeTestAsync(jeux, email, roles, reglages, apres, ligneId, ct);
                    }
                }
                else if (etat != avant.Etat && !string.IsNullOrWhiteSpace(apres.ParentMail))
                {
                    await EnvoyerMailEtatSignalementAsync(email, apres, etat, ct);
                }

                return Ok(apres);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la modification du signalement {Id}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        [HttpDelete("signalements/{id:int}")]
        [SwaggerResponse(204, "Signalement supprime.")]
        [SwaggerResponse(404, "Signalement inexistant.")]
        public async Task<IActionResult> SupprimerSignalement(
            int id, [FromServices] ISignalementService signalements, [FromServices] IJeuxDeTestsRepository jeux,
            CancellationToken ct)
        {
            var signalement = await signalements.GetByIdAsync(id, ct);
            if (signalement is null || !await signalements.SupprimerAsync(id, ct)) return NotFound();

            // LA LIGNE DU JEU DE TEST PART AVEC LE SIGNALEMENT ADMIN — Camara, le 06/11/2026 : « si je supprime un
            // signalement admin, je veux qu'il soit également supprimé dans les jeux de test ». Le bloc reste.
            if (signalement.EstAdmin && signalement.LigneDeTestId is int ligneId)
            {
                var ligne = (await jeux.LignesDeSignalementAsync([ligneId], ct)).FirstOrDefault();
                if (ligne is not null && await jeux.SupprimerLigneAsync(ligne.JeuId, ligneId, ct) is not null)
                {
                    _logger.LogInformation("Signalement admin {Id} supprime, avec sa ligne de test {Ligne}.", id, ligneId);
                }
            }

            return NoContent();
        }

        // LES PIÈCES JOINTES — Camara, le 03/11/2026 : captures d'écran et documents. Le
        // chemin sur le disque ne sort jamais de l'API.
        private static object DecrirePieceSignalement(Domain.Models.SignalementPiece p) => new
        {
            p.Id, p.SignalementId, p.Nom, p.TypeMime, p.Taille, p.EstImage, p.AjoutePar, p.DateCreation,
        };

        [HttpGet("signalements/{id:int}/pieces")]
        [SwaggerResponse(200, "Les pièces jointes du signalement.")]
        public async Task<IActionResult> GetPiecesSignalement(
            int id, [FromServices] ISignalementService signalements, CancellationToken ct) =>
            Ok((await signalements.GetPiecesAsync(id, ct)).Select(DecrirePieceSignalement));

        [HttpGet("signalements/{id:int}/pieces/{pieceId:int}/fichier")]
        [SwaggerResponse(200, "Le fichier.")]
        [SwaggerResponse(404, "Pièce ou fichier absent.")]
        public async Task<IActionResult> LirePieceSignalement(
            int id, int pieceId, [FromServices] ISignalementService signalements, CancellationToken ct)
        {
            if (await signalements.LirePieceAsync(id, pieceId, ct) is not { } lue) return NotFound();

            // Toujours en téléchargement, et jamais deviné : un fichier envoyé par un
            // compte ne s'exécute pas dans la session d'un administrateur.
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(lue.Octets, lue.Piece.TypeMime, lue.Piece.Nom);
        }

        [HttpPost("signalements/{id:int}/pieces")]
        [RequestSizeLimit(ReglesPieceSignalement.TailleRequeteMax)]
        [SwaggerResponse(201, "La pièce ajoutée.")]
        [SwaggerResponse(400, "Fichier refusé.")]
        [SwaggerResponse(404, "Signalement inexistant.")]
        [SwaggerResponse(503, "Stockage indisponible.")]
        public async Task<IActionResult> AjouterPieceSignalement(
            int id, IFormFile? fichier, [FromServices] ISignalementService signalements, CancellationToken ct)
        {
            if (fichier is null) return BadRequest(new { message = "Aucun fichier reçu." });
            if (fichier.Length > ReglesPieceSignalement.TailleMax) return BadRequest(new { message = "Ce fichier dépasse 10 Mo." });

            using var memoire = new MemoryStream();
            await fichier.CopyToAsync(memoire, ct);

            var ajout = await signalements.AjouterPieceAsync(id, fichier.FileName, memoire.ToArray(), MailAppelant(), ct);

            if (ajout.Introuvable) return NotFound();
            if (ajout.StockageIndisponible) return StatusCode(503, new { message = ajout.Refus });
            if (ajout.Piece is null) return BadRequest(new { message = ajout.Refus });

            return StatusCode(201, DecrirePieceSignalement(ajout.Piece));
        }

        [HttpDelete("signalements/{id:int}/pieces/{pieceId:int}")]
        [SwaggerResponse(204, "Pièce supprimée.")]
        [SwaggerResponse(404, "Pièce inexistante.")]
        public async Task<IActionResult> SupprimerPieceSignalement(
            int id, int pieceId, [FromServices] ISignalementService signalements, CancellationToken ct) =>
            await signalements.SupprimerPieceAsync(id, pieceId, ct) ? NoContent() : NotFound();

        // LES COMMENTAIRES — Camara, le 03/11/2026 : des notes de l'administration,
        // sous le signalement. Le parent ne les voit pas, et aucun mail ne part.
        [HttpGet("signalements/{id:int}/commentaires")]
        [SwaggerResponse(200, "Les commentaires, du plus ancien au plus récent.", typeof(IEnumerable<Domain.Models.SignalementCommentaire>))]
        public async Task<IActionResult> GetCommentairesSignalement(
            int id, [FromServices] ISignalementService signalements, CancellationToken ct) =>
            Ok(await signalements.GetCommentairesAsync(id, ct));

        [HttpPost("signalements/{id:int}/commentaires")]
        [SwaggerResponse(201, "Le commentaire ajouté.", typeof(Domain.Models.SignalementCommentaire))]
        [SwaggerResponse(400, "Commentaire vide.")]
        [SwaggerResponse(404, "Signalement inexistant.")]
        public async Task<IActionResult> AjouterCommentaireSignalement(
            int id, [FromBody] SignalementCommentaireRequest model,
            [FromServices] ISignalementService signalements, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(model.Texte))
                return BadRequest(new { message = "Le commentaire est vide." });

            var commentaire = await signalements.AjouterCommentaireAsync(id, MailAppelant(), model.Texte.Trim(), ct);
            return commentaire is null ? NotFound() : StatusCode(201, commentaire);
        }

        [HttpPut("signalements/{id:int}/commentaires/{commentaireId:int}")]
        [SwaggerResponse(200, "Le commentaire modifié.", typeof(Domain.Models.SignalementCommentaire))]
        [SwaggerResponse(400, "Commentaire vide.")]
        [SwaggerResponse(404, "Commentaire inexistant.")]
        public async Task<IActionResult> ModifierCommentaireSignalement(
            int id, int commentaireId, [FromBody] SignalementCommentaireRequest model,
            [FromServices] ISignalementService signalements, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(model.Texte))
                return BadRequest(new { message = "Le commentaire est vide." });

            var commentaire = await signalements.ModifierCommentaireAsync(id, commentaireId, model.Texte.Trim(), ct);
            return commentaire is null ? NotFound() : Ok(commentaire);
        }

        [HttpDelete("signalements/{id:int}/commentaires/{commentaireId:int}")]
        [SwaggerResponse(204, "Commentaire supprimé.")]
        [SwaggerResponse(404, "Commentaire inexistant.")]
        public async Task<IActionResult> SupprimerCommentaireSignalement(
            int id, int commentaireId, [FromServices] ISignalementService signalements, CancellationToken ct) =>
            await signalements.SupprimerCommentaireAsync(id, commentaireId, ct) ? NoContent() : NotFound();

        private static readonly Dictionary<string, string> LibellesCategorieSignalement =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["PROFESSEUR"] = "Problème avec un professeur",
                ["TECHNIQUE"] = "Problème technique",
                ["SUGGESTION"] = "Suggestion",
                ["AUTRE"] = "Autre",
            };

        /// <summary>
        /// Le mail « en cours » ou « traité », selon le nouvel état. Le
        /// second varie en plus selon la catégorie : un problème technique ou
        /// un souci avec un professeur mérite qu'on demande au parent de
        /// retester, une suggestion ou un « autre » non.
        /// </summary>
        private static async Task EnvoyerMailEtatSignalementAsync(
            Domain.Emails.IServiceEmail email, Signalement signalement, string etat, CancellationToken ct)
        {
            var theme = LibellesCategorieSignalement.GetValueOrDefault(
                signalement.Categorie ?? "", signalement.Categorie ?? "");

            var valeurs = new Dictionary<string, string>
            {
                ["theme"] = theme,
                ["description"] = signalement.Description ?? "",
            };

            if (etat == "en_cours")
            {
                await email.EnvoyerAsync(
                    signalement.ParentMail!, "Votre signalement est en cours de traitement",
                    "signalement-en-cours", valeurs, ct);
            }
            else if (etat == "traite")
            {
                var relance = string.Equals(signalement.Categorie, "PROFESSEUR", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(signalement.Categorie, "TECHNIQUE", StringComparison.OrdinalIgnoreCase);

                valeurs["consigneSuivi"] = relance
                    ? """
                      <p style="margin:0 0 20px 0; font-size:15px; line-height:1.7; color:#16233a;">
                        N'hésitez pas à retester dès maintenant. Si le problème persiste,
                        répondez directement à ce message pour nous le signaler à nouveau.
                      </p>
                      """
                    : "";

                await email.EnvoyerAsync(
                    signalement.ParentMail!, "Votre signalement a été traité",
                    "signalement-traite", valeurs, ct);
            }
        }

        /// <summary>
        /// UN BUG CORRIGÉ, PRÊT À ÊTRE TESTÉ — Camara, le 05/11/2026 : la ligne repasse « à tester » et un mail part,
        /// objet « Le bug « … » vient d'être corrigé - Prêt à être testé », avec tout ce qu'il faut pour retester.
        ///
        /// LES DESTINATAIRES SUIVENT LES RÔLES (06/11/2026) : chaque compte dont le rôle a la case « Signalement admin
        /// traité » cochée (onglet « Rôles »), plus minamba.camara@mimia.fr si son interrupteur est allumé. Un mail par
        /// adresse : personne ne voit les autres destinataires.
        /// </summary>
        private async Task PreparerLeTestAsync(
            IJeuxDeTestsRepository jeux, Domain.Emails.IServiceEmail email,
            IRolesRepository roles, IReglageRepository reglages,
            Signalement signalement, int ligneId, CancellationToken ct)
        {
            var ligne = (await jeux.LignesDeSignalementAsync([ligneId], ct)).FirstOrDefault();
            if (ligne is null || !await jeux.RemettreATesterAsync(ligneId, ct))
            {
                _logger.LogWarning("Signalement {Id} traite : sa ligne de test {Ligne} n'existe plus.", signalement.Id, ligneId);
                return;
            }

            var destinataires = (await roles.AdressesPourCourrielAsync(CourrielsDeRole.TestPret, ct)).ToList();
            if (await reglages.EstActifAsync(CourrielsDeRole.ReglageCopieMinamba, false, ct)
                && !destinataires.Contains(CourrielsDeRole.AdresseMinamba, StringComparer.OrdinalIgnoreCase))
            {
                destinataires.Add(CourrielsDeRole.AdresseMinamba);
            }

            if (destinataires.Count == 0)
            {
                _logger.LogWarning(
                    "Signalement {Id} traite : ligne {Ligne} remise a tester, mais AUCUN destinataire (aucun role coche, copie Minamba eteinte).",
                    signalement.Id, ligneId);
                return;
            }

            static string Html(string? texte) => System.Net.WebUtility.HtmlEncode(texte ?? string.Empty);
            var nom = ligne.Competence.Length > 90 ? ligne.Competence[..90].TrimEnd() + "…" : ligne.Competence;
            var sectionEtClasse = StatutsDeTest.SectionEtClasse(ligne.Section, ligne.Classe);

            var valeurs = new Dictionary<string, string>
            {
                ["competence"] = Html(ligne.Competence),
                ["jeu"] = Html(string.IsNullOrWhiteSpace(ligne.JeuTitre) ? sectionEtClasse : ligne.JeuTitre),
                ["classe"] = Html(sectionEtClasse),
                ["bloc"] = Html($"{ligne.TestTitre} · {ligne.Matiere}"),
                ["description"] = Html(ligne.Commentaire ?? signalement.Description),
                ["auteur"] = Html(signalement.ParentMail),
            };

            foreach (var destinataire in destinataires)
            {
                var envoye = await email.EnvoyerAsync(
                    destinataire, $"Le bug « {nom} » vient d'être corrigé - Prêt à être testé", "test-pret", valeurs, ct);

                if (!envoye) _logger.LogError("Mail « pret a etre teste » NON ENVOYE a {Adresse} (signalement {Id}).", destinataire, signalement.Id);
            }

            _logger.LogInformation("Signalement {Id} traite : ligne {Ligne} remise a tester, {Nombre} destinataire(s).",
                signalement.Id, ligneId, destinataires.Count);
        }

        private static string? ValiderSignalement(SignalementAdminRequest model, bool exigerParentMail)
        {
            if (exigerParentMail && string.IsNullOrWhiteSpace(model.ParentMail))
            {
                return "L'adresse du parent est obligatoire.";
            }

            if (string.IsNullOrWhiteSpace(model.Categorie)
                || !SignalementCategoriesConnues.Contains(model.Categorie.Trim()))
            {
                return "La catégorie est obligatoire et doit être connue.";
            }

            if (string.IsNullOrWhiteSpace(model.Description)) return "La description est obligatoire.";

            if (string.IsNullOrWhiteSpace(model.Etat)
                || !SignalementEtatsConnus.Contains(model.Etat.Trim()))
            {
                return "L'état est obligatoire et doit être connu.";
            }

            return null;
        }

        /// <summary>
        /// Efface un compte parent, ses élèves et ses conversations.
        ///
        /// LES PRÉLÈVEMENTS SONT COUPÉS AVANT, ET C'EST TOUT LE POINT.
        ///
        /// Cette route ne retirait que la ligne en base. L'abonnement, lui,
        /// continuait de courir chez Stripe — et une fois le parent effacé,
        /// plus rien dans l'application ne permettait de le retrouver : ni
        /// l'écran des abonnements, qui lit la base, ni le tableau de bord.
        /// Il ne restait que le relevé bancaire du parent pour le signaler.
        ///
        /// La suppression demandée par le titulaire lui-même coupait déjà
        /// (`ProfilController`). Le même compte supprimé depuis
        /// l'administration ne coupait pas : deux chemins vers le même
        /// effacement, un seul des deux sûr. C'est le genre d'écart qu'on ne
        /// rattrape pas par la vigilance.
        ///
        /// L'ORDRE EST CELUI DE `ProfilController`, DÉLIBÉRÉMENT. Couper
        /// d'abord : si Stripe répond mal, la ligne existe encore et le
        /// compte reste réparable. Effacer d'abord laisserait un abonnement
        /// orphelin que plus rien ne rattache à personne.
        /// </summary>
        [HttpDelete("parents/{id:int}")]
        [SwaggerResponse(204, "Compte supprimé, avec ses élèves et conversations.")]
        [SwaggerResponse(404, "Compte inexistant.")]
        public async Task<IActionResult> SupprimerParent(
            int id,
            [FromServices] ICaisseStripeService caisse,
            CancellationToken ct)
        {
            var refus = await RefuserSiCompteProtegeAsync(id, "suppression");
            if (refus is not null) return refus;

            try
            {
                await caisse.CouperLesPrelevementsAsync(id, ct);

                var supprime = await _adminService.SupprimerParentAsync(id);
                if (supprime)
                {
                    _logger.LogWarning("Compte parent {ParentId} supprime par un administrateur.", id);
                }
                return supprime ? NoContent() : NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la suppression du parent {ParentId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        // ------------------------------------------------------------------
        // Bannissement
        //
        // LA LISTE PORTE DES ADRESSES, PAS DES COMPTES, et c'est tout
        // l'intérêt. Quelqu'un qu'on met dehors supprime souvent son compte
        // dans la foulée, puis se réinscrit le lendemain avec la même
        // adresse. Un drapeau posé sur `Parent` disparaîtrait avec lui —
        // précisément au moment où il devient utile.
        //
        // LE REFUS TOMBE AILLEURS. Ces routes tiennent la liste ; c'est le
        // SERVEUR D'IDENTITÉ qui refuse la connexion et l'inscription, en la
        // lisant directement par sa connexion à la base métier. La
        // séparation est celle des responsabilités : l'API administre, le
        // serveur d'identité authentifie.
        // ------------------------------------------------------------------
        [HttpGet("bannis")]
        [SwaggerResponse(200, "Les adresses bannies.")]
        public async Task<IActionResult> Bannis(
            [FromServices] IBannissementRepository bannissements, CancellationToken ct) =>
            Ok(await bannissements.GetTousAsync(ct));

        /// <summary>
        /// Bannit un parent depuis sa fiche. Son compte n'est PAS supprimé.
        ///
        /// DEUX GESTES DISTINCTS, ET IL FAUT QUE ÇA LE RESTE. Bannir ferme la
        /// porte ; supprimer efface la personne. On peut vouloir l'un sans
        /// l'autre — mettre dehors sans détruire l'historique d'un litige en
        /// cours, par exemple. Les fondre aurait rendu le bannissement
        /// irréversible dans les faits.
        /// </summary>
        [HttpPost("parents/{id:int}/bannir")]
        [SwaggerResponse(200, "Le parent est banni.")]
        [SwaggerResponse(403, "Le compte super-administrateur ne se bannit pas.")]
        [SwaggerResponse(404, "Compte inexistant.")]
        public async Task<IActionResult> BannirParent(
            int id,
            [FromBody] BannirRequest? requete,
            [FromServices] IBannissementRepository bannissements,
            [FromServices] IVerrouBannissement verrou,
            CancellationToken ct)
        {
            // LA MÊME GARDE QUE LA SUPPRESSION. Se bannir soi-même fermerait
            // l'administration à clé, de l'intérieur, sans aucun moyen de
            // revenir : la liste ne se lève que depuis un écran auquel on
            // n'aurait plus accès.
            var refus = await RefuserSiCompteProtegeAsync(id, "bannissement");
            if (refus is not null) return refus;

            var mail = await _adminService.MailDuParentAsync(id);

            if (string.IsNullOrWhiteSpace(mail)) return NotFound();

            await bannissements.BannirAsync(mail, requete?.Motif, MailAppelant(), ct);

            // COUPE NET : sans cet oubli, la session en cours du banni
            // survivrait jusqu'a l expiration de l instantane. C est ce qui
            // rend le bannissement immediat plutot que differe.
            verrou.Oublier();

            _logger.LogWarning(
                "Parent {ParentId} banni par un administrateur. Motif : {Motif}.",
                id, string.IsNullOrWhiteSpace(requete?.Motif) ? "(aucun)" : requete!.Motif);

            return Ok(new { mail });
        }

        /// <summary>
        /// Ajoute une adresse à la main, sans passer par un compte.
        ///
        /// C'EST LE SEUL CHEMIN QUAND LE COMPTE N'EXISTE PLUS, ou n'a jamais
        /// existé : on peut fermer la porte à quelqu'un avant qu'il entre.
        /// </summary>
        [HttpPost("bannis")]
        [SwaggerResponse(204, "Adresse bannie.")]
        [SwaggerResponse(400, "Adresse absente ou protégée.")]
        public async Task<IActionResult> AjouterBanni(
            [FromBody] BannirRequest requete,
            [FromServices] IBannissementRepository bannissements,
            [FromServices] IVerrouBannissement verrou,
            CancellationToken ct)
        {
            var mail = (requete?.Mail ?? string.Empty).Trim();

            if (mail.Length == 0 || !mail.Contains('@'))
            {
                return BadRequest(new { message = "Adresse électronique invalide." });
            }

            // MÊME GARDE QUE PAR L'IDENTIFIANT. Sans elle, la protection du
            // super-administrateur se contournerait en tapant son adresse
            // dans le champ libre — et le verrou ne serait plus un verrou.
            if (_comptesProteges.Protege(mail))
            {
                _logger.LogWarning("Tentative de bannissement du super-administrateur, refusee.");

                return BadRequest(new
                {
                    message = "Le compte super-administrateur ne peut pas être banni.",
                });
            }

            await bannissements.BannirAsync(mail, requete?.Motif, MailAppelant(), ct);
            verrou.Oublier();

            _logger.LogWarning("Adresse bannie a la main par un administrateur.");

            return NoContent();
        }

        /// <summary>
        /// Lève un bannissement. La ligne est effacée, pas datée.
        /// </summary>
        [HttpDelete("bannis")]
        [SwaggerResponse(204, "Bannissement levé.")]
        [SwaggerResponse(404, "Cette adresse n'était pas bannie.")]
        public async Task<IActionResult> LeverBanni(
            [FromQuery] string mail,
            [FromServices] IBannissementRepository bannissements,
            [FromServices] IVerrouBannissement verrou,
            CancellationToken ct)
        {
            var leve = await bannissements.LeverAsync(mail, ct);

            // AUSSI IMPORTANT QUE POUR LE BANNISSEMENT, et dans l autre sens :
            // sans cet oubli, quelqu un a qui on vient de rouvrir la porte
            // resterait refuse une demi-minute, reessaierait, echouerait.
            verrou.Oublier();

            if (leve) _logger.LogWarning("Bannissement leve par un administrateur.");

            return leve ? NoContent() : NotFound();
        }

        public class BannirRequest
        {
            /// <summary>Requise pour un ajout à la main, ignorée depuis une fiche.</summary>
            public string? Mail { get; set; }

            public string? Motif { get; set; }
        }

        /// <summary>
        /// L'adresse de l'administrateur qui agit, pour la tracer.
        ///
        /// Nulle si le jeton ne la porte pas : une trace absente vaut mieux
        /// qu'un bannissement refusé parce qu'on n'a pas su qui le posait.
        /// </summary>
        private string? MailAppelant() =>
            User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
            ?? User.FindFirst("email")?.Value
            ?? User.Identity?.Name;

        [HttpDelete("eleves/{id:int}")]
        [SwaggerResponse(204, "Profil supprimé.")]
        [SwaggerResponse(404, "Profil inexistant.")]
        public async Task<IActionResult> SupprimerEleve(int id)
        {
            try
            {
                var supprime = await _adminService.SupprimerEleveAsync(id);
                if (supprime)
                {
                    _logger.LogWarning("Profil eleve {EleveId} supprime par un administrateur.", id);
                }
                return supprime ? NoContent() : NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la suppression de l'eleve {EleveId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------
        private async Task<IActionResult> Executer<T>(Func<Task<T>> action)
        {
            try
            {
                return Ok(await action());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur dans le tableau de bord d'administration.");
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Normalise la fenêtre demandée. Chaque granularité a une profondeur
        /// par défaut qui donne un graphique lisible : 30 points en jour,
        /// 26 en semaine, 24 en mois, 6 en année.
        /// </summary>
        private static (Granularite, DateTime, DateTime) Fenetre(
            string granularite, DateTime? debut, DateTime? fin)
        {
            var g = granularite?.ToLowerInvariant() switch
            {
                "heure" => Granularite.Heure,
                "semaine" => Granularite.Semaine,
                "mois" => Granularite.Mois,
                "annee" or "année" => Granularite.Annee,
                _ => Granularite.Jour
            };

            var f = (fin ?? DateTime.UtcNow.Date.AddDays(1));

            var d = debut ?? g switch
            {
                Granularite.Heure => f.AddDays(-1),
                Granularite.Jour => f.AddDays(-30),
                Granularite.Semaine => f.AddDays(-7 * 26),
                Granularite.Mois => f.AddMonths(-24),
                _ => f.AddYears(-6)
            };

            // Une fenêtre inversée renverrait une série vide sans rien signaler.
            if (d >= f) d = f.AddDays(-1);

            return (g, d, f);
        }
    }
}
