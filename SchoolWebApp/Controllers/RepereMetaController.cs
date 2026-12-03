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
        public async Task<IActionResult> Enregistrer(
            [FromBody] RepereRequest requete,
            [FromServices] IAbonnementRepository abonnements,
            [FromServices] SchoolWebApp.Api.Services.Publicite.IConversionsMetaService conversions,
            CancellationToken ct)
        {
            try
            {
                var parent = await _resolver.ResoudreParentAsync();
                var navigateur = ConversionsMeta.Navigateur(requete.Navigateur);

                // Mal formé : ignoré sans erreur — le parent n'a rien à corriger, et rien ne doit partir d'étrange chez Meta.
                if (!ConversionsMeta.FbpValide(requete.Fbp) || !ConversionsMeta.FbcValide(requete.Fbc) || navigateur is null)
                {
                    _logger.LogInformation("Repere publicitaire mal forme ignore (parent {ParentId}).", parent.Id);
                    return NoContent();
                }

                await _reperes.EnregistrerAsync(parent.Id, requete.Fbp!, requete.Fbc, navigateur, ct);

                // L'ESSAI S'OUVRE AVANT LE REPÈRE (04/12/2026, aucun StartTrial chez Meta depuis le lancement). L'essai naît
                // avec la fiche du parent (ParentService, au tout premier appel après la connexion), donc souvent AVANT que
                // ce repère n'arrive — et ce chemin-là ne prévenait pas Meta. Si l'essai vient de s'ouvrir, on le signale
                // maintenant. Une seule fois par parent (EssaiEnvoyeLe) ; jamais bloquant (le service n'échoue jamais).
                if (await EssaiToutJusteOuvertAsync(abonnements, parent.Id, ct))
                    await conversions.EssaiOuvertAsync(parent.Id, ct);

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
