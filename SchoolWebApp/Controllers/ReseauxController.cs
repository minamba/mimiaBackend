using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Api.Services.Reseaux;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// L'ONGLET « RÉSEAUX SOCIAUX » (lot 1 : Pubs Meta, 07/12/2026, plan validé par Min's).
    ///
    /// DEUX PORTES, ET SEULEMENT DEUX :
    /// - `POST /admin/reseaux/releves` : le collecteur du VPS des agents, avec l'en-tête `X-Cle-Releves`. La clé est
    ///   lue dans la configuration (`Reseaux:CleReleves`, appsettings.Production.json), jamais dans le code. Sans
    ///   clé configurée, la porte est FERMÉE (401). Elle n'écrit que dans les tables Réseaux (cas figé 3).
    /// - les `GET` de l'écran : administrateurs avec le droit `reseaux` (le super-admin a tout) ; la clé du
    ///   collecteur n'y ouvre rien (elle n'est même pas lue).
    /// </summary>
    [ApiController]
    [Authorize(Policy = "EstAdmin")]
    [Route("admin/reseaux")]
    public class ReseauxController : ControllerBase
    {
        public const string Droit = "reseaux";
        public const string EnTeteCle = "X-Cle-Releves";
        public const string CleConfiguration = "Reseaux:CleReleves";

        private readonly SchoolWebAppDatabaseContext _db;
        private readonly IAdminRepository _admin;
        private readonly ICurrentUserAccessor _utilisateur;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ReseauxController> _logger;

        public ReseauxController(
            SchoolWebAppDatabaseContext db, IAdminRepository admin, ICurrentUserAccessor utilisateur,
            IConfiguration configuration, ILogger<ReseauxController> logger)
        {
            _db = db;
            _admin = admin;
            _utilisateur = utilisateur;
            _configuration = configuration;
            _logger = logger;
        }

        private async Task<bool> AutoriseAsync() =>
            User.IsInRole("SuperAdmin") || (await _admin.GetOngletsAdminParMailAsync(_utilisateur.Mail)).Contains(Droit);

        private ObjectResult Interdit() =>
            StatusCode(403, new { message = "Vous n’avez pas le droit de voir les réseaux sociaux." });

        /// <summary>Comparaison à temps constant ; clé absente de la configuration = toujours refusé.</summary>
        public static bool CleValide(string? attendue, string? recue)
        {
            if (string.IsNullOrWhiteSpace(attendue) || string.IsNullOrEmpty(recue)) return false;
            var a = SHA256.HashData(Encoding.UTF8.GetBytes(attendue));
            var b = SHA256.HashData(Encoding.UTF8.GetBytes(recue));
            return CryptographicOperations.FixedTimeEquals(a, b);
        }

        /// <summary>Le relevé du collecteur (contrat `contrat-releves-reseaux.md`).</summary>
        [HttpPost("releves")]
        [AllowAnonymous]
        [RequestSizeLimit(5_000_000)]
        public async Task<IActionResult> Releves([FromBody] CorpsReleves? corps, CancellationToken ct)
        {
            if (!CleValide(_configuration[CleConfiguration], Request.Headers[EnTeteCle].ToString()))
            {
                _logger.LogWarning("Relevé réseaux refusé : clé absente ou fausse.");
                return Unauthorized(new { message = "Clé de relevé refusée." });
            }

            var erreur = ReseauxReleves.Verifier(corps);
            if (erreur is not null) return BadRequest(new { message = erreur });

            var resultat = await new ReseauxReleves(_db).EnregistrerAsync(corps!, DateTime.UtcNow, ct);
            _logger.LogInformation(
                "Relevé réseaux {Reseau} : {Elements} élément(s), {Releves} jour(s), {Ignores} ignoré(s).",
                corps!.Reseau, resultat.Elements, resultat.Releves, resultat.Ignores);
            return Ok(resultat);
        }

        /// <summary>
        /// Les pubs Meta et leurs jours sur la période (`du`, `au` inclus, jours du compte pub ; vides = tout).
        /// Les jours sans chiffre entre la 1re et la dernière diffusion d'une pub sont comblés à 0 (cas figé 4).
        /// `essaisBase` = essais comptés EN BASE (repères Meta, règle du 02/12) : un simple compte, sans parent.
        /// </summary>
        [HttpGet("pubs-meta")]
        public async Task<IActionResult> PubsMeta([FromQuery] DateOnly? du, [FromQuery] DateOnly? au, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();

            const string reseau = "meta_ads";
            var elements = await _db.ReseauElements.AsNoTracking()
                .Where(e => e.Reseau == reseau)
                .Select(e => new { e.Id, e.IdExterne, e.Type, e.Nom, e.Statut, e.VignetteUrl, e.ParentElementId, e.CompteId, e.MajLe })
                .ToListAsync(ct);
            var parId = elements.ToDictionary(e => e.Id);
            var idsPubs = elements.Where(e => e.Type == "pub").Select(e => e.Id).ToList();

            var lignes = await _db.ReseauRelevesJour.AsNoTracking()
                .Where(r => idsPubs.Contains(r.ElementId))
                .Select(r => new { r.ElementId, r.Jour, r.Depense, r.Impressions, r.ClicsLien, r.Vues3s, r.EssaisMeta, r.AbonnementsMeta, r.Portee, r.ReleveLe })
                .ToListAsync(ct);

            var comptes = await _db.ReseauComptes.AsNoTracking().Where(c => c.Reseau == reseau)
                .Select(c => new { c.Id, c.IdExterne, c.Nom }).ToListAsync(ct);

            DateTime? dernier = null;
            if (elements.Count > 0) dernier = elements.Max(e => e.MajLe);
            if (lignes.Count > 0 && (dernier is null || lignes.Max(l => l.ReleveLe) > dernier)) dernier = lignes.Max(l => l.ReleveLe);

            var parPub = lignes.ToLookup(l => l.ElementId);
            var pubs = elements.Where(e => e.Type == "pub").Select(p =>
            {
                var ensemble = p.ParentElementId is { } ide ? parId.GetValueOrDefault(ide) : null;
                var campagne = ensemble?.ParentElementId is { } idc ? parId.GetValueOrDefault(idc) : null;
                // une pub directement rattachée à sa campagne (sans ensemble)
                if (ensemble?.Type == "campagne") { campagne = ensemble; ensemble = null; }

                var jours = ReseauxReleves.CompleterJours(parPub[p.Id].Select(l => new JourPub(
                        l.Jour, l.Depense ?? 0m, l.Impressions ?? 0, l.ClicsLien ?? 0, l.Vues3s ?? 0,
                        l.EssaisMeta ?? 0, l.AbonnementsMeta ?? 0, l.Portee ?? 0, true)))
                    .Where(j => (du is null || j.Jour >= du) && (au is null || j.Jour <= au))
                    .ToList();

                return new
                {
                    p.Id,
                    p.IdExterne,
                    p.Nom,
                    p.Statut,
                    p.VignetteUrl,
                    compte = comptes.FirstOrDefault(c => c.Id == p.CompteId)?.IdExterne,
                    campagne = campagne is null ? null : new { campagne.Id, campagne.Nom, campagne.Statut },
                    ensemble = ensemble is null ? null : new { ensemble.Id, ensemble.Nom, ensemble.Statut },
                    jours = jours.Select(j => new
                    {
                        jour = j.Jour.ToString("yyyy-MM-dd"),
                        j.Depense,
                        j.Impressions,
                        j.ClicsLien,
                        j.Vues3s,
                        j.EssaisMeta,
                        j.AbonnementsMeta,
                        j.Portee,
                        j.Mesure,
                    }),
                };
            }).ToList();

            // ESSAIS EN BASE (cas 9 : jamais mélangés avec ceux de Meta). Un nombre, rien d'autre.
            var depuis = du is { } d ? HistoriqueMailsController.DebutDuJour(d) : (DateTime?)null;
            var jusqua = au is { } a ? HistoriqueMailsController.DebutDuJour(a.AddDays(1)) : (DateTime?)null;
            var essaisBase = await _db.ReperesMeta.AsNoTracking()
                .Where(r => r.EssaiEnvoyeLe != null
                    && (depuis == null || r.EssaiEnvoyeLe >= depuis)
                    && (jusqua == null || r.EssaiEnvoyeLe < jusqua))
                .CountAsync(ct);

            return Ok(new
            {
                dernierReleve = dernier is { } dr ? DateTime.SpecifyKind(dr, DateTimeKind.Utc) : (DateTime?)null,
                essaisBase,
                pubs,
            });
        }
    }
}
