using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// L'ONGLET « HISTORIQUE DES MAILS » — Camara, le 06/12/2026 : quel courriel est parti à quel parent, et quand ;
    /// filtres, aperçu, suppression ligne par ligne ou de tout l'historique. Droit `historique_mails` (le super-admin a
    /// tout).
    /// </summary>
    [ApiController]
    [Authorize(Policy = "EstAdmin")]
    [Route("admin/historique-mails")]
    public class HistoriqueMailsController : ControllerBase
    {
        public const string Droit = "historique_mails";

        private readonly IJournalMailRepository _journal;
        private readonly IAdminRepository _admin;
        private readonly ICurrentUserAccessor _utilisateur;
        private readonly ILogger<HistoriqueMailsController> _logger;

        public HistoriqueMailsController(
            IJournalMailRepository journal, IAdminRepository admin, ICurrentUserAccessor utilisateur,
            ILogger<HistoriqueMailsController> logger)
        {
            _journal = journal;
            _admin = admin;
            _utilisateur = utilisateur;
            _logger = logger;
        }

        private async Task<bool> AutoriseAsync() =>
            User.IsInRole("SuperAdmin") || (await _admin.GetOngletsAdminParMailAsync(_utilisateur.Mail)).Contains(Droit);

        private ObjectResult Interdit() =>
            StatusCode(403, new { message = "Vous n’avez pas le droit de voir l’historique des mails." });

        /// <summary>Les plus récents d'abord (5 000 au plus). `du` et `au` : des jours (inclus), heure de Paris.</summary>
        [HttpGet]
        public async Task<IActionResult> Lister(
            [FromQuery] string? recherche, [FromQuery] DateOnly? du, [FromQuery] DateOnly? au, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();

            var (lignes, total) = await _journal.ListerAsync(
                recherche, du is { } d ? DebutDuJour(d) : null, au is { } a ? DebutDuJour(a.AddDays(1)) : null, 5000, ct);

            return Ok(new
            {
                total,
                lignes = lignes.Select(l => new
                {
                    l.Id,
                    dateEnvoi = DateTime.SpecifyKind(l.DateEnvoi, DateTimeKind.Utc),
                    l.Destinataire,
                    l.ParentId,
                    l.ParentPrenom,
                    l.ParentNom,
                    l.Sujet,
                    l.Gabarit,
                    l.EnCopie,
                }),
            });
        }

        /// <summary>Minuit, heure de Paris, en UTC.</summary>
        public static DateTime DebutDuJour(DateOnly jour)
        {
            var paris = TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "Romance Standard Time" : "Europe/Paris");
            return TimeZoneInfo.ConvertTimeToUtc(jour.ToDateTime(TimeOnly.MinValue), paris);
        }

        /// <summary>Le courriel tel qu'il est parti (HTML). Les images intégrées n'y sont pas.</summary>
        [HttpGet("{id:long}/apercu")]
        public async Task<IActionResult> Apercu(long id, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var html = await _journal.ContenuAsync(id, ct);
            return html is null ? NotFound(new { message = "Aperçu indisponible pour ce courriel." }) : Content(html, "text/html; charset=utf-8");
        }

        [HttpDelete("{id:long}")]
        public async Task<IActionResult> Supprimer(long id, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            return await _journal.SupprimerAsync(id, ct) ? NoContent() : NotFound();
        }

        [HttpDelete]
        public async Task<IActionResult> ToutSupprimer(CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var nombre = await _journal.ToutSupprimerAsync(ct);
            _logger.LogWarning("Historique des mails vide par {Admin} : {Nombre} ligne(s).", _utilisateur.Mail, nombre);
            return Ok(new { supprimees = nombre });
        }
    }
}
