using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// L'ONGLET « CODES PROMO » DE L'ADMINISTRATION — Camara, le 05/12/2026 : les codes en pourcentage, les deux
    /// pourcentages du parrainage, et les parrainages récompensés. Droit `codes_promo` (le super-admin a tout).
    /// </summary>
    [ApiController]
    [Authorize(Policy = "EstAdmin")]
    [Route("admin/codes-promo")]
    public class CodesPromoAdminController : ControllerBase
    {
        public const string Droit = "codes_promo";

        private readonly ICodesPromoRepository _codes;
        private readonly ICodesPromoService _service;
        private readonly IAdminRepository _admin;
        private readonly IParentRepository _parents;
        private readonly IAbonnementRepository _abonnements;
        private readonly ICurrentUserAccessor _utilisateur;
        private readonly ILogger<CodesPromoAdminController> _logger;

        public CodesPromoAdminController(
            ICodesPromoRepository codes,
            ICodesPromoService service,
            IAdminRepository admin,
            IParentRepository parents,
            IAbonnementRepository abonnements,
            ICurrentUserAccessor utilisateur,
            ILogger<CodesPromoAdminController> logger)
        {
            _codes = codes;
            _service = service;
            _admin = admin;
            _parents = parents;
            _abonnements = abonnements;
            _utilisateur = utilisateur;
            _logger = logger;
        }

        private async Task<bool> AutoriseAsync() =>
            User.IsInRole("SuperAdmin") || (await _admin.GetOngletsAdminParMailAsync(_utilisateur.Mail)).Contains(Droit);

        private ObjectResult Interdit() =>
            StatusCode(403, new { message = "Vous n’avez pas le droit de gérer les codes promo." });

        [HttpGet]
        public async Task<IActionResult> Lire(CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();

            var codes = await _codes.ListerAsync(ct);
            var reglages = await _service.ReglagesAsync(ct);
            var parrainages = await _codes.TousLesParrainagesAsync(ct);
            var formules = (await _abonnements.GetOffresAsync(ct))
                .Where(o => !o.EstEssai)
                .Select(o => new { code = o.Code, libelle = o.Libelle })
                .ToList();

            // Les noms des parents, une lecture par parent distinct.
            var noms = new Dictionary<int, string>();
            foreach (var id in parrainages.SelectMany(p => new[] { p.ParrainId, p.FilleulId }).Distinct())
            {
                var parent = await _parents.GetParentByIdAsync(id);
                noms[id] = parent is null ? $"Compte supprimé (n° {id})" : $"{parent.Prenom} {parent.Nom} ({parent.Mail})".Trim();
            }

            return Ok(new
            {
                codes,
                formules,
                parrainage = new { reglages.PourcentageFilleul, reglages.PourcentageParrain, reglages.Actif },
                parrainages = parrainages.Select(p => new
                {
                    p.Id,
                    parrain = noms.GetValueOrDefault(p.ParrainId),
                    filleul = noms.GetValueOrDefault(p.FilleulId),
                    p.PourcentageFilleul,
                    p.PourcentageParrain,
                    p.ReductionRestante,
                    p.DateRecompense,
                }),
            });
        }

        /// <summary>La phrase qui dit ce qui ne va pas dans un code, ou null.</summary>
        public static string? Verifier(CodePromoInfo code)
        {
            var texte = Dal.Repositories.CodesPromoRepository.Normaliser(code.Code);
            if (texte.Length is < 3 or > 40 || !Regex.IsMatch(texte, "^[A-Z0-9_-]+$"))
                return "Le code fait de 3 à 40 caractères : lettres sans accent, chiffres, tiret ou tiret bas.";
            if (code.Pourcentage is < 1 or > 100) return "Le pourcentage va de 1 à 100.";
            if (!DureeCodePromo.EstValide(code.Duree)) return "Durée inconnue.";
            if (code.Duree == DureeCodePromo.PlusieursMois && code.DureeMois is not (>= 1 and <= 36))
                return "Indiquez un nombre de mois entre 1 et 36.";
            if (!PorteeCodePromo.EstValide(code.Portee)) return "Portée inconnue.";
            if (code.Portee == PorteeCodePromo.Formules && code.Formules.Count(f => !string.IsNullOrWhiteSpace(f)) == 0)
                return "Choisissez au moins une formule.";
            if (code.Portee == PorteeCodePromo.Parent && code.ParentId is null) return "Choisissez le parent.";
            return null;
        }

        [HttpPost]
        public async Task<IActionResult> Enregistrer([FromBody] CodePromoInfo code, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            if (code is null) return BadRequest(new { message = "Code absent." });

            var erreur = Verifier(code);
            if (erreur is not null) return BadRequest(new { message = erreur });

            if (code.Portee == PorteeCodePromo.Parent && await _parents.GetParentByIdAsync(code.ParentId!.Value) is null)
                return BadRequest(new { message = "Ce parent n’existe pas." });

            if (await _codes.EstUnCodeDeParrainageAsync(code.Code, ct))
                return BadRequest(new { message = "Ce texte est déjà le code de parrainage d’un parent." });

            var enregistre = await _codes.EnregistrerAsync(code, ct);
            if (enregistre is null) return Conflict(new { message = "Un autre code porte déjà ce nom." });

            _logger.LogWarning("Code promo {Code} enregistre par {Admin} : {Pct} %, {Duree}, portee {Portee}.",
                enregistre.Code, _utilisateur.Mail, enregistre.Pourcentage, enregistre.Duree, enregistre.Portee);

            return Ok(enregistre);
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Supprimer(int id, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            return await _codes.SupprimerAsync(id, ct) ? NoContent() : NotFound();
        }

        public record ReglagesRequete(int PourcentageFilleul, int PourcentageParrain);

        [HttpPut("parrainage")]
        public async Task<IActionResult> Parrainage([FromBody] ReglagesRequete reglages, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            if (reglages is null
                || reglages.PourcentageFilleul is < 0 or > 100
                || reglages.PourcentageParrain is < 0 or > 100)
                return BadRequest(new { message = "Les pourcentages vont de 0 à 100." });

            await _service.EnregistrerReglagesAsync(new(reglages.PourcentageFilleul, reglages.PourcentageParrain), ct);

            _logger.LogWarning("Parrainage regle par {Admin} : filleul {F} %, parrain {P} %.",
                _utilisateur.Mail, reglages.PourcentageFilleul, reglages.PourcentageParrain);

            var lu = await _service.ReglagesAsync(ct);
            return Ok(new { lu.PourcentageFilleul, lu.PourcentageParrain, lu.Actif });
        }
    }
}
