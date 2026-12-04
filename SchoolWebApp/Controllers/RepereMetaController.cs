using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Swashbuckle.AspNetCore.Annotations;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// LE REPÈRE PUBLICITAIRE DU PARENT (01/12/2026) — voir <see cref="ConversionsMeta"/>. Le front ne l'envoie qu'après la
    /// connexion, et seulement si le parent avait accepté la PUBLICITÉ dans le bandeau. Rien d'autre que l'identifiant du
    /// pixel et le type de navigateur.
    /// </summary>
    [ApiController]
    [Route("parents/moi/publicite")]
    public class RepereMetaController : ControllerBase
    {
        public sealed record RepereRequest(string? Fbp, string? Fbc, string? Navigateur);

        private readonly IRepereMetaRepository _reperes;
        private readonly IChatContexteResolver _resolver;
        private readonly ILogger<RepereMetaController> _logger;

        public RepereMetaController(IRepereMetaRepository reperes, IChatContexteResolver resolver, ILogger<RepereMetaController> logger)
        {
            _reperes = reperes;
            _resolver = resolver;
            _logger = logger;
        }

        [HttpPost]
        [Authorize]
        [SwaggerResponse(204, "Repère enregistré (ou ignoré s'il est mal formé).")]
        [SwaggerResponse(200, "Repère enregistré et essai tout juste ouvert : { evenementEssai } à rejouer par le pixel.")]
        public async Task<IActionResult> Enregistrer(
            [FromBody] RepereRequest requete,
            [FromServices] IAbonnementRepository abonnements,
            [FromServices] SchoolWebApp.Api.Services.Publicite.IConversionsMetaService conversions,
            CancellationToken ct)
        {
            try
            {
                var parent = await _resolver.ResoudreParentAsync();
                var (fbp, fbc, navigateur, origine) = RepereRetenu(requete);

                // Ni repère du navigateur, ni repère relevé à l'inscription : rien à garder, et rien ne doit partir d'étrange
                // chez Meta. Le parent n'a rien à corriger : réponse vide, sans erreur.
                if (fbp is null || navigateur is null)
                {
                    _logger.LogInformation("Aucun repere publicitaire exploitable (parent {ParentId}).", parent.Id);
                    return NoContent();
                }

                await _reperes.EnregistrerAsync(parent.Id, fbp, fbc, navigateur, ct);
                _logger.LogInformation("Repere publicitaire enregistre (parent {ParentId}, origine {Origine}).", parent.Id, origine);

                // L'ESSAI S'OUVRE AVANT LE REPÈRE (04/12/2026, aucun StartTrial chez Meta depuis le lancement). L'essai naît
                // avec la fiche du parent (ParentService, au tout premier appel après la connexion), donc souvent AVANT que
                // ce repère n'arrive — et ce chemin-là ne prévenait pas Meta. Si l'essai vient de s'ouvrir, on le signale
                // maintenant. Une seule fois par parent (EssaiEnvoyeLe) ; jamais bloquant (le service n'échoue jamais).
                if (await EssaiToutJusteOuvertAsync(abonnements, parent.Id, ct))
                {
                    await conversions.EssaiOuvertAsync(parent.Id, ct);

                    // LE MÊME ÉVÉNEMENT CÔTÉ NAVIGATEUR (04/12/2026) : le front le rejoue avec le pixel, sous CET identifiant,
                    // s'il a lui-même le « oui » publicité. Meta garde un seul StartTrial (même nom, même event_id).
                    return Ok(new { evenementEssai = ConversionsMeta.IdentifiantEssai(parent.Id) });
                }

                return NoContent();
            }
            catch (UnauthorizedAccessException)
            {
                return Unauthorized();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Enregistrement du repere publicitaire impossible.");
                return StatusCode(500, new { message = "Une erreur est survenue." });
            }
        }

        /// <summary>
        /// LE REPÈRE À GARDER : celui que le navigateur envoie, s'il est bien formé ; sinon celui que le serveur d'identité a
        /// relevé à l'INSCRIPTION et qui voyage dans le jeton (voir <see cref="ConversionsMeta.ClaimFbp"/>) — le parent a
        /// confirmé son adresse dans un autre navigateur, sans cookie ni « oui » du bandeau. Les deux sont revalidés ici.
        /// </summary>
        private (string? Fbp, string? Fbc, string? Navigateur, string Origine) RepereRetenu(RepereRequest requete)
        {
            var fbpJeton = User?.FindFirst(ConversionsMeta.ClaimFbp)?.Value;
            var fbcJeton = User?.FindFirst(ConversionsMeta.ClaimFbc)?.Value;

            var navigateur = ConversionsMeta.Navigateur(requete.Navigateur);
            if (ConversionsMeta.FbpValide(requete.Fbp) && ConversionsMeta.FbcValide(requete.Fbc) && navigateur is not null)
            {
                // RETOUR ISMAIL (04/12/2026) : ce navigateur a son propre `_fbp` mais pas de `_fbc` (clic de la pub fait dans
                // le navigateur de l'inscription) → on reprend le `fbc` du jeton, sinon le clic publicitaire est perdu.
                var fbc = !string.IsNullOrWhiteSpace(requete.Fbc) ? requete.Fbc
                    : ConversionsMeta.FbcValide(fbcJeton) && !string.IsNullOrWhiteSpace(fbcJeton) ? fbcJeton
                    : null;
                return (requete.Fbp, fbc, navigateur, "navigateur");
            }

            var navigateurJeton = ConversionsMeta.Navigateur(User?.FindFirst(ConversionsMeta.ClaimNavigateur)?.Value);
            if (ConversionsMeta.FbpValide(fbpJeton) && ConversionsMeta.FbcValide(fbcJeton) && navigateurJeton is not null)
                return (fbpJeton, string.IsNullOrWhiteSpace(fbcJeton) ? null : fbcJeton, navigateurJeton, "inscription");

            return (null, null, null, "aucune");
        }

        /// <summary>Un essai en cours, ouvert il y a moins de <see cref="ConversionsMeta.EssaiRecent"/>.</summary>
        /// Une lecture en échec rend « non » : le repère est déjà enregistré, le parent n'a pas à voir d'erreur.
        private async Task<bool> EssaiToutJusteOuvertAsync(IAbonnementRepository abonnements, int parentId, CancellationToken ct)
        {
            try
            {
                var etat = await abonnements.GetEtatQuotaAsync(parentId, ct);
                return etat is { EstEssai: true }
                    && DateTime.UtcNow - DateTime.SpecifyKind(etat.PeriodeDebut, DateTimeKind.Utc) < ConversionsMeta.EssaiRecent;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Etat de l'essai illisible apres le repere (parent {ParentId}).", parentId);
                return false;
            }
        }
    }
}
