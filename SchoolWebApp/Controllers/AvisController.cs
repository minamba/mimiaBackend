using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Swashbuckle.AspNetCore.Annotations;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// Les avis des familles.
    ///
    /// TROIS PUBLICS, TROIS NIVEAUX D'ACCÈS. Le visiteur lit ce qui est publié
    /// sans être connecté ; le parent connecté écrit le sien et lui seul ;
    /// l'administrateur relit et décide.
    /// </summary>
    [ApiController]
    [Route("avis")]
    public class AvisController : Controller
    {
        /// <summary>
        /// Le plus grand nombre d'avis qu'une seule requête peut ramener.
        ///
        /// La moyenne et la répartition portent sur TOUS les avis publiés — ce
        /// plafond ne concerne que la liste. Sans lui, un paramètre à un
        /// million ferait ramener toute la table à chaque appel, depuis une
        /// route ouverte sans authentification.
        /// </summary>
        private const int PlafondPage = 60;

        /// <summary>Ce que la page d'accueil demande, faute de précision.</summary>
        private const int ParDefaut = 10;

        private readonly IAvisRepository _avis;
        private readonly IChatContexteResolver _resolver;
        private readonly ILogger<AvisController> _logger;

        public AvisController(
            IAvisRepository avis,
            IChatContexteResolver resolver,
            ILogger<AvisController> logger)
        {
            _avis = avis ?? throw new ArgumentNullException(nameof(avis));
            _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Ce que la page d'accueil affiche. Sans authentification : c'est une
        /// vitrine, et un visiteur non inscrit est exactement son public.
        /// </summary>
        [HttpGet]
        [AllowAnonymous]
        [SwaggerResponse(200, "Moyenne, répartition et derniers avis.", typeof(AvisPublics))]
        public async Task<IActionResult> Publics(
            CancellationToken ct,
            [FromQuery] int limite = ParDefaut,
            [FromQuery] int decalage = 0)
        {
            try
            {
                // LES BORNES SONT RECALÉES, PAS REFUSÉES. Cette route est
                // ouverte : répondre 400 à un paramètre farfelu apprendrait
                // seulement à celui qui essaie où sont les limites, pendant
                // qu'un visiteur avec un lien abîmé verrait une page cassée.
                var combien = Math.Clamp(limite, 1, PlafondPage);
                var saut = Math.Max(decalage, 0);

                return Ok(await _avis.GetPublicsAsync(combien, saut, ct));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de la lecture des avis publics.");

                // UNE VITRINE VIDE PLUTÔT QU'UNE PAGE CASSÉE. Les avis sont un
                // ornement de la page d'accueil, pas sa raison d'être : une
                // erreur ici ne doit pas empêcher quelqu'un de découvrir le
                // produit ni de s'inscrire.
                return Ok(new AvisPublics());
            }
        }

        /// <summary>
        /// L'avis du foyer, s'il en a laissé un.
        ///
        /// OUVERTE À L'ENFANT (voir `Executer`) : sans `[AutoriseEleve]`, le
        /// filtre global `RestrictionEleveFilter` refusait cette route à une
        /// session enfant avec un 403 — alors que le commentaire sur
        /// `Executer` affirme depuis le début qu'un enfant peut déposer
        /// l'avis du foyer. Corrigé ici, pas seulement pour `Deposer` : un
        /// enfant qui va déposer doit d'abord pouvoir voir s'il y en a déjà
        /// un.
        /// </summary>
        [HttpGet("mien")]
        [Authorize]
        [SchoolWebApp.Api.Auth.AutoriseEleve]
        [SwaggerResponse(200, "Son avis.", typeof(MonAvis))]
        [SwaggerResponse(204, "Il n'en a pas encore laissé.")]
        public Task<IActionResult> Mien(CancellationToken ct) =>
            Executer(async parentId =>
            {
                var mien = await _avis.GetMonAvisAsync(parentId, ct);
                return mien is null ? NoContent() : Ok(mien);
            });

        /// <summary>
        /// Dépose ou remplace son avis.
        ///
        /// IL FAUT ÊTRE INSCRIT, et c'est la seule barrière qui tienne : sans
        /// elle, la page d'accueil accepterait du texte de n'importe qui, y
        /// compris d'un robot ou d'un concurrent, à raison d'un avis par
        /// requête.
        ///
        /// OUVERTE À L'ENFANT — voir le commentaire sur `Executer` : un
        /// enfant porte le « sub » de son parent, et peut donc déposer
        /// l'avis du foyer en son nom. `[AutoriseEleve]` le permettait déjà
        /// en intention, mais le filtre global le refusait faute de
        /// l'attribut.
        /// </summary>
        [HttpPut]
        [Authorize]
        [SchoolWebApp.Api.Auth.AutoriseEleve]
        [SwaggerResponse(200, "Avis enregistré, en attente de relecture.", typeof(MonAvis))]
        [SwaggerResponse(400, "Note hors de 1 à 5, ou commentaire trop long.")]
        public Task<IActionResult> Deposer(
            [FromBody] AvisRequest requete,
            [FromServices] ITelegramService telegram,
            [FromServices] ICurrentUserAccessor utilisateur,
            [FromServices] SchoolWebApp.Api.Services.ICadeauAvisService cadeaux,
            CancellationToken ct) =>
            Executer(async parentId =>
            {
                if (requete is null || requete.Note is < 1 or > 5)
                {
                    return BadRequest(new { message = "La note doit aller de 1 à 5 étoiles." });
                }

                // LES LONGUEURS SONT VÉRIFIÉES ICI AUSSI, pas seulement en base.
                // Une chaîne trop longue y lèverait une exception SQL, que le
                // parent verrait sous la forme d'un « une erreur est survenue »
                // sans savoir lequel de ses deux champs déborde.
                if ((requete.Titre?.Length ?? 0) > 120)
                {
                    return BadRequest(new { message = "Le titre ne peut pas dépasser 120 caractères." });
                }

                if ((requete.Commentaire?.Length ?? 0) > 2000)
                {
                    return BadRequest(new { message = "L'avis ne peut pas dépasser 2000 caractères." });
                }

                // L'AUTEUR VIENT DE LA SESSION, JAMAIS DU CORPS DE LA REQUÊTE.
                // `EleveId` n'est renseigné que sur un jeton d'enfant — rien
                // qu'un appelant puisse déclarer lui-même. Et il vaut null
                // pour un parent, ce qui EFFACE l'enfant d'une version
                // précédente si le parent réécrit par-dessus (voir le
                // commentaire sur `AvisRepository.DeposerAsync`).
                // Lu AVANT l'écriture : seule une CRÉATION ouvre droit à l'heure offerte (pas une modification).
                var creation = await _avis.GetMonAvisAsync(parentId, ct) is null;

                var mien = await _avis.DeposerAsync(
                    parentId, requete.Note, requete.Titre, requete.Commentaire,
                    eleveId: utilisateur.EleveId, ct);

                // L'HEURE OFFERTE AU PREMIER AVIS — Min's, le 07/12/2026 (5256) : quelle que soit la note, avant toute
                // relecture. Une seule fois par parent pour toujours (voir `CadeauAvisService`). Une erreur ici ne doit
                // jamais faire croire au parent que son avis n'est pas parti : elle est journalisée, l'avis reste.
                if (creation)
                {
                    try
                    {
                        var cadeau = await cadeaux.OffrirAsync(parentId, ct);
                        _logger.LogInformation("Cadeau avis du parent {ParentId} : {Resultat}.", parentId, cadeau);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Cadeau avis : erreur pour le parent {ParentId} (avis enregistre).", parentId);
                    }
                }

                _logger.LogInformation(
                    "Avis {Note}/5 depose par le parent {ParentId}, en attente de relecture.",
                    requete.Note, parentId);

                // L'ALERTE EST ENVOYÉE APRÈS L'ENREGISTREMENT, JAMAIS AVANT.
                //
                // Prévenir d'abord annoncerait un avis qui n'existe pas si
                // l'écriture échouait juste après. L'ordre inverse fait courir
                // le risque opposé — un avis enregistré dont personne n'est
                // prévenu — et il est bien moindre : il reste visible dans
                // l'onglet Avis, qui est de toute façon l'endroit où l'on
                // décide.
                //
                // POURQUOI CETTE ALERTE EXISTE. L'avis arrive non publié : il
                // n'est visible de personne tant qu'il n'a pas été relu. Sans
                // ce message, il faudrait ouvrir le tableau de bord au hasard
                // pour découvrir qu'une famille attend depuis trois jours.
                var parent = await _resolver.ResoudreParentAsync();

                await telegram.NotifierAvisAsync(
                    parent.Mail, requete.Note, requete.Titre, requete.Commentaire, DateTime.UtcNow);

                return Ok(mien);
            });

        /// <summary>Retire l'avis du foyer.</summary>
        [HttpDelete]
        [Authorize]
        [SchoolWebApp.Api.Auth.AutoriseEleve]
        [SwaggerResponse(204, "Avis retiré, ou déjà absent.")]
        public Task<IActionResult> Retirer(CancellationToken ct) =>
            Executer(async parentId =>
            {
                await _avis.RetirerAsync(parentId, ct);

                // 204 même s'il n'y avait rien : la demande était « qu'il n'en
                // reste rien », et il n'en reste rien.
                return NoContent();
            });

        // ------------------------------------------------------------------
        // Relecture
        // ------------------------------------------------------------------

        /// <summary>Tous les avis, en attente d'abord.</summary>
        [HttpGet("relecture")]
        [Authorize(Policy = "EstAdmin")]
        [SwaggerResponse(200, "Les avis à relire.", typeof(IEnumerable<AvisAdmin>))]
        public async Task<IActionResult> Relecture(CancellationToken ct)
        {
            try
            {
                return Ok(await _avis.GetPourRelectureAsync(ct));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de la lecture des avis a relire.");
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Publie ou dépublie un avis.
        ///
        /// RÉVERSIBLE DANS LES DEUX SENS, à dessein. Un avis publié qu'on
        /// regrette se retire d'un clic, sans passer par une suppression qui
        /// effacerait ce que la famille a écrit.
        /// </summary>
        [HttpPut("{id:int}/publication")]
        [Authorize(Policy = "EstAdmin")]
        [SwaggerResponse(204, "Publication mise à jour.")]
        [SwaggerResponse(404, "Avis inexistant.")]
        public async Task<IActionResult> Publier(
            int id, [FromBody] PublicationRequest requete, CancellationToken ct)
        {
            try
            {
                var publie = requete?.Publie ?? false;
                var fait = await _avis.PublierAsync(id, publie, ct);

                if (fait)
                {
                    _logger.LogInformation(
                        "Avis {AvisId} {Etat} par un administrateur.",
                        id, publie ? "publie" : "depublie");
                }

                return fait ? NoContent() : NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de la publication de l avis {AvisId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Crédite l'heure offerte restée « en attente » (compte qui n'avait pas d'abonnement en cours au moment de l'avis).
        /// Même chemin que le crédit automatique : une seule fois, puis le courriel « 1 h cadeau ».
        /// </summary>
        [HttpPost("{id:int}/cadeau")]
        [Authorize(Policy = "EstAdmin")]
        [SwaggerResponse(204, "Heure ajoutée.")]
        [SwaggerResponse(400, "Aucun cadeau en attente, ou toujours aucun abonnement en cours.")]
        public async Task<IActionResult> CrediterCadeau(
            int id, [FromServices] SchoolWebApp.Api.Services.ICadeauAvisService cadeaux, CancellationToken ct)
        {
            try
            {
                return await cadeaux.CrediterEnAttenteAsync(id, ct)
                    ? NoContent()
                    : BadRequest(new { message = "Rien à créditer : pas de cadeau en attente, ou toujours aucun abonnement en cours." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec du credit du cadeau de l avis {AvisId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>Supprime définitivement un avis.</summary>
        [HttpDelete("{id:int}")]
        [Authorize(Policy = "EstAdmin")]
        [SwaggerResponse(204, "Avis supprimé.")]
        [SwaggerResponse(404, "Avis inexistant.")]
        public async Task<IActionResult> Supprimer(int id, CancellationToken ct)
        {
            try
            {
                var fait = await _avis.SupprimerAsync(id, ct);

                if (fait)
                {
                    _logger.LogWarning("Avis {AvisId} supprime par un administrateur.", id);
                }

                return fait ? NoContent() : NotFound();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Echec de la suppression de l avis {AvisId}.", id);
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <param name="Note">De 1 à 5.</param>
        /// <param name="Titre">Facultatif, 120 caractères au plus.</param>
        /// <param name="Commentaire">Facultatif, 2000 caractères au plus.</param>
        public record AvisRequest(int Note, string? Titre, string? Commentaire);

        /// <param name="Publie">Vrai pour publier, faux pour retirer de la vitrine.</param>
        public record PublicationRequest(bool Publie);

        /// <summary>
        /// Résout le parent courant, comme les autres contrôleurs de l'espace
        /// famille. Un enfant porte le « sub » de son parent : il pourrait donc
        /// déposer un avis au nom du foyer, et c'est accepté — la note vient de
        /// la famille, pas d'une personne.
        /// </summary>
        // ---------------------------------------------------------------
        // LA FENÊTRE D'AVIS MONTRÉE D'ELLE-MÊME AU PARENT — Camara, le 06/12/2026 : sur « Mes enfants » et la fiche
        // d'un enfant, après au moins 3 séances, 3 fois au plus, espacées de 10 jours, jamais après un avis ni après
        // « Ne plus me demander ». AU PARENT SEUL : sans `[AutoriseEleve]`, le filtre des sessions enfants les refuse.
        // ---------------------------------------------------------------

        /// <summary>La fenêtre doit-elle s'ouvrir maintenant ? `{ afficher, seances }`.</summary>
        [HttpGet("demande")]
        [Authorize]
        public Task<IActionResult> Demande([FromServices] IDemandeAvisRepository demandes, CancellationToken ct) =>
            Executer(async parentId =>
            {
                var seances = await demandes.SeancesSiADemanderAsync(parentId, DateTime.UtcNow, ct);
                return Ok(new { afficher = seances is not null, seances = seances ?? 0 });
            });

        /// <summary>La fenêtre vient de s'ouvrir : comptée, pour l'écart de 10 jours et le maximum de 3.</summary>
        [HttpPost("demande/vue")]
        [Authorize]
        public Task<IActionResult> DemandeVue([FromServices] IDemandeAvisRepository demandes, CancellationToken ct) =>
            Executer(async parentId =>
            {
                await demandes.NoterAsync(parentId, DateTime.UtcNow, ct);
                return NoContent();
            });

        /// <summary>« Ne plus me demander ».</summary>
        [HttpPost("demande/arret")]
        [Authorize]
        public Task<IActionResult> DemandeArret([FromServices] IDemandeAvisRepository demandes, CancellationToken ct) =>
            Executer(async parentId =>
            {
                await demandes.ArreterAsync(parentId, DateTime.UtcNow, ct);
                return NoContent();
            });

        private async Task<IActionResult> Executer(Func<int, Task<IActionResult>> action)
        {
            try
            {
                var parent = await _resolver.ResoudreParentAsync();
                return await action(parent.Id);
            }
            catch (UnauthorizedAccessException)
            {
                return Unauthorized();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur sur une operation d avis.");
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }
    }
}
