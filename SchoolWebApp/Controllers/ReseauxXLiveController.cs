using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchoolWebApp.Api.Services.Reseaux;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// ONGLET X EN DIRECT AU CLIC (10/12/2026, Min's 6089/6091 : aucun relevé programmé). <c>POST /admin/reseaux/x/live</c> :
    /// le site appelle x-direct sur le VPS (<see cref="ReseauxXDirect"/>), range le relevé comme le collecteur (mode fusion,
    /// tables Réseaux seulement) puis renvoie l'écran de <c>GET /admin/reseaux/x</c>. Occupé / délai / session déconnectée /
    /// non configuré : rien n'est écrit, l'écran du dernier relevé en base part avec un message clair.
    /// Contrôleur séparé de <see cref="ReseauxController"/> (fichier en cours de modification par un autre lot) ; la route
    /// littérale <c>x/live</c> passe avant <c>{reseau}/live</c>, comme <c>tiktok/live</c>.
    /// </summary>
    [ApiController]
    [Authorize(Policy = "EstAdmin")]
    [Route("admin/reseaux")]
    public class ReseauxXLiveController : ControllerBase
    {
        private readonly SchoolWebAppDatabaseContext _db;
        private readonly IAdminRepository _admin;
        private readonly ICurrentUserAccessor _utilisateur;
        private readonly IConfiguration _configuration;
        private readonly ILoggerFactory _logs;

        public ReseauxXLiveController(
            SchoolWebAppDatabaseContext db, IAdminRepository admin, ICurrentUserAccessor utilisateur,
            IConfiguration configuration, ILoggerFactory logs)
        {
            _db = db;
            _admin = admin;
            _utilisateur = utilisateur;
            _configuration = configuration;
            _logs = logs;
        }

        [HttpPost("x/live")]
        public async Task<IActionResult> LiveX([FromServices] ReseauxXDirect xDirect, CancellationToken ct)
        {
            if (!(User.IsInRole("SuperAdmin") || (await _admin.GetOngletsAdminParMailAsync(_utilisateur.Mail)).Contains(ReseauxController.Droit)))
                return StatusCode(403, new { message = "Vous n’avez pas le droit de voir les réseaux sociaux." });

            var lecture = await xDirect.LireAsync(ct);
            var etat = lecture.Etat;
            DateTime? luLe = null;
            if (lecture.Corps is { } corps)
            {
                if (ReseauxReleves.Verifier(corps) is { } raison)
                {
                    _logs.CreateLogger<ReseauxXLiveController>().LogWarning("x-direct : relevé refusé ({Raison}).", raison);
                    etat = "erreur";
                }
                else
                {
                    // le compte X est créé au premier relevé (source de confiance : notre service, clé + certificat épinglé)
                    await new ReseauxReleves(_db).EnregistrerAsync(corps, DateTime.UtcNow, ct, fusion: true);
                    luLe = corps.ReleveLe is { } r ? DateTime.SpecifyKind(r.ToUniversalTime(), DateTimeKind.Utc) : DateTime.UtcNow;
                }
            }

            // l'écran : exactement celui de GET admin/reseaux/x (même code, même droit)
            var ecranCtrl = new ReseauxController(_db, _admin, _utilisateur, _configuration, _logs.CreateLogger<ReseauxController>())
            {
                ControllerContext = ControllerContext,
            };
            var ecran = (await ecranCtrl.X(ct) as ObjectResult)?.Value;
            return Ok(new
            {
                reseau = "x",
                etat = etat == "direct" ? "direct" : "repli",
                cause = etat,
                raison = ReseauxXDirect.Message(etat),
                cache = lecture.Cache,
                dernierReleve = luLe,
                ecran,
            });
        }
    }
}
