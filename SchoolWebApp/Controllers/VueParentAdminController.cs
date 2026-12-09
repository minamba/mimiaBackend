using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using SchoolWebApp.Api.Auth;
using SchoolWebApp.Domain.Services;
using Swashbuckle.AspNetCore.Annotations;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// « Voir comme le parent » (09/12/2026) : délivre le billet d'une visite en lecture seule et trace l'entrée et la
    /// sortie. Le fonctionnement est expliqué sur <see cref="VueParentAdmin"/>.
    ///
    /// LE JOURNAL : aucune table de journal admin n'existe. Les entrées/sorties sont écrites dans le journal applicatif
    /// (niveau Warning, préfixe « VUE PARENT ») : admin (sub + e-mail), parent (id), heure. Aucune migration.
    /// </summary>
    [ApiController]
    [Authorize(Policy = "EstAdmin")]
    [Route("admin/vue-parent")]
    public class VueParentAdminController : ControllerBase
    {
        private readonly IParentService _parents;
        private readonly IDataProtectionProvider _protection;
        private readonly ILogger<VueParentAdminController> _logger;

        public VueParentAdminController(
            IParentService parents, IDataProtectionProvider protection, ILogger<VueParentAdminController> logger)
        {
            _parents = parents;
            _protection = protection;
            _logger = logger;
        }

        public class VueParentReponse
        {
            public string Billet { get; set; } = string.Empty;
            public int ParentId { get; set; }
            public string? Prenom { get; set; }
            public string? Nom { get; set; }
            public string? MailMasque { get; set; }
            public DateTimeOffset Expire { get; set; }
        }

        public class SortieRequest
        {
            public int ParentId { get; set; }
        }

        [HttpPost("{parentId:int}")]
        [SwaggerResponse(200, "Billet de visite, valable une heure.", typeof(VueParentReponse))]
        [SwaggerResponse(404, "Parent inexistant.")]
        public async Task<IActionResult> Entrer(int parentId)
        {
            var adminSub = VueParentAdmin.Sub(User);
            if (adminSub is null) return Forbid();

            var parent = await _parents.GetParentByIdAsync(parentId);
            if (parent is null || string.IsNullOrEmpty(parent.IdentityUserId)) return NotFound();

            var expire = DateTimeOffset.UtcNow.Add(VueParentAdmin.Duree);
            var billet = VueParentAdmin.Emettre(_protection, adminSub, parent.Id, expire);

            _logger.LogWarning(
                "VUE PARENT entree : admin {AdminSub} ({AdminMail}) sur le parent {ParentId} a {Heure:o}, jusqu'a {Expire:o}.",
                adminSub, MailAdmin(), parent.Id, DateTimeOffset.UtcNow, expire);

            return Ok(new VueParentReponse
            {
                Billet = billet,
                ParentId = parent.Id,
                Prenom = parent.Prenom,
                Nom = parent.Nom,
                MailMasque = VueParentAdmin.MasquerMail(parent.Mail),
                Expire = expire,
            });
        }

        [HttpPost("sortie")]
        [SwaggerResponse(204, "Sortie tracée.")]
        public IActionResult Sortir([FromBody] SortieRequest? demande)
        {
            _logger.LogWarning(
                "VUE PARENT sortie : admin {AdminSub} ({AdminMail}) quitte le parent {ParentId} a {Heure:o}.",
                VueParentAdmin.Sub(User), MailAdmin(), demande?.ParentId, DateTimeOffset.UtcNow);
            return NoContent();
        }

        private string? MailAdmin() =>
            User.FindFirst("email")?.Value
            ?? User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
    }
}
