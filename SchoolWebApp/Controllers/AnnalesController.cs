using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchoolWebApp.Api.Services.AnnalesExamens;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;
using Swashbuckle.AspNetCore.Annotations;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// L'ONGLET « LES ANNALES » (29/11/2026) : la recherche de l'année (automatique, ou à partir d'un lien collé), les
    /// sujets rattachés à chaque épreuve, leurs PDF, leur fiche de structure, la validation. Seule une fiche validée
    /// sert aux professeurs ; la valider efface les années précédentes de l'épreuve. Voir <see cref="Annales"/>.
    /// </summary>
    [ApiController]
    [Authorize(Policy = "EstAdmin")]
    [Route("admin/annales")]
    public class AnnalesController : ControllerBase
    {
        private readonly IAnnaleRepository _annales;
        private readonly AnnalesTravaux _travaux;

        public AnnalesController(IAnnaleRepository annales, AnnalesTravaux travaux)
        {
            _annales = annales ?? throw new ArgumentNullException(nameof(annales));
            _travaux = travaux ?? throw new ArgumentNullException(nameof(travaux));
        }

        [HttpGet]
        [SwaggerResponse(200, "{ anneeCible, travail, campagnes, epreuves, sujets }.")]
        public async Task<IActionResult> Get(CancellationToken ct)
        {
            var annee = Annales.AnneeCible(DateTime.UtcNow);
            var epreuves = await _annales.GetEpreuvesAsync(annee, ct);
            var parCle = epreuves
                .GroupBy(e => Annales.CleStable(e.Code))
                .ToDictionary(g => g.Key, g => g.First());

            var sujets = (await _annales.GetSujetsAsync(ct)).Select(s => new
            {
                s.Id,
                s.Annee,
                s.EpreuveCode,
                epreuve = parCle.TryGetValue(s.Cle, out var e) ? e.Libelle : s.EpreuveCode,
                // Le filtre de l'onglet : brevet, bac général, bac STMG… (une épreuve disparue des examens : « Autre »).
                diplome = e?.Diplome ?? "Autre",
                s.Statut,
                s.Fiche,
                // #92 : une fiche coupée se voit dans l'onglet (« à réécrire »), et ne se valide pas.
                alerte = s.Statut is Annales.AValider or Annales.Validee ? Annales.FicheCoupee(s.Fiche) : null,
                s.Erreur,
                s.Source,
                s.DateCreation,
                s.FicheLe,
                s.ValideLe,
                documents = s.Documents.Select(d => new { d.Id, d.Nom, d.Url, d.Taille }),
            });

            return Ok(new
            {
                anneeCible = annee,
                travail = _travaux.EnCours ? new { tache = _travaux.Tache, depuisLe = _travaux.DepuisLe } : null,
                campagnes = await _annales.GetCampagnesAsync(ct),
                epreuves = epreuves.Select(e => new { e.Code, libelle = $"{e.Diplome} · {e.Libelle}", e.Diplome }),
                sujets,
            });
        }

        public sealed record DemandeRecherche(int? Annee, string? Lien);

        /// <summary>Lance la recherche d'une année (en arrière-plan) : page, PDF, rattachement. Gratuit sauf le rattachement (≈ 1 centime).</summary>
        [HttpPost("chercher")]
        public IActionResult Chercher([FromBody] DemandeRecherche demande)
        {
            var annee = demande.Annee ?? Annales.AnneeCible(DateTime.UtcNow);
            if (annee < 2020 || annee > DateTime.UtcNow.Year) return BadRequest(new { message = "Année invalide." });

            var lien = demande.Lien?.Trim();
            if (!string.IsNullOrEmpty(lien)
                && (!Uri.TryCreate(lien, UriKind.Absolute, out var uri)
                    || !(uri.Host.EndsWith("education.gouv.fr", StringComparison.OrdinalIgnoreCase)
                        || uri.Host.Equals("web.archive.org", StringComparison.OrdinalIgnoreCase))))
            {
                return BadRequest(new { message = "Le lien doit être une page de education.gouv.fr (ou sa copie sur web.archive.org)." });
            }

            return _travaux.Lancer($"recherche {annee}", (s, ct) => s.ChercherAsync(annee, lien, ct))
                ? Accepted()
                : Conflict(new { message = $"Un travail est déjà en cours : {_travaux.Tache}." });
        }

        /// <summary>Écrit la fiche d'un sujet (en arrière-plan, ≈ 0,06 $).</summary>
        [HttpPost("{id:int}/generer")]
        public IActionResult Generer(int id) =>
            _travaux.Lancer($"fiche {id}", (s, ct) => s.GenererFicheAsync(id, ct))
                ? Accepted()
                : Conflict(new { message = $"Un travail est déjà en cours : {_travaux.Tache}." });

        /// <summary>Écrit toutes les fiches manquantes d'une année, erreurs comprises (≈ 0,06 $ pièce).</summary>
        [HttpPost("generer-tout")]
        public IActionResult GenererTout([FromBody] DemandeRecherche demande)
        {
            var annee = demande.Annee ?? Annales.AnneeCible(DateTime.UtcNow);
            return _travaux.Lancer($"fiches {annee}", (s, ct) => s.GenererFichesManquantesAsync(annee, true, ct))
                ? Accepted()
                : Conflict(new { message = $"Un travail est déjà en cours : {_travaux.Tache}." });
        }

        public sealed record DemandeFiche(string? Fiche);

        /// <summary>La fiche corrigée à la main. Son statut ne change pas (une fiche validée le reste).</summary>
        [HttpPut("{id:int}/fiche")]
        public async Task<IActionResult> ModifierFiche(int id, [FromBody] DemandeFiche demande, CancellationToken ct)
        {
            var fiche = demande.Fiche?.Trim();
            if (string.IsNullOrEmpty(fiche)) return BadRequest(new { message = "La fiche est vide." });
            if (fiche.Length > Annales.FicheMax) return BadRequest(new { message = $"La fiche dépasse {Annales.FicheMax} caractères." });

            var sujet = await _annales.GetSujetAsync(id, ct);
            if (sujet is null) return NotFound();

            var statut = sujet.Statut == Annales.AGenerer ? Annales.AValider : sujet.Statut;
            await _annales.EnregistrerFicheAsync(id, fiche, statut, null, ct);
            return NoContent();
        }

        /// <summary>Valide la fiche : elle sert aux professeurs, et les années précédentes de l'épreuve sont effacées.</summary>
        [HttpPost("{id:int}/valider")]
        public async Task<IActionResult> Valider(int id, [FromServices] AnnalesService service, CancellationToken ct)
        {
            var coupure = Annales.FicheCoupee((await _annales.GetSujetAsync(id, ct))?.Fiche);
            if (coupure is not null)
                return BadRequest(new { message = $"Fiche coupée ({coupure}) : complétez-la à la main ou réécrivez-la avant de la valider." });

            return await service.ValiderAsync(id, ct) ? NoContent() : BadRequest(new { message = "Ce sujet n'a pas de fiche à valider." });
        }

        [HttpPost("{id:int}/rejeter")]
        public async Task<IActionResult> Rejeter(int id, CancellationToken ct)
        {
            var sujet = await _annales.GetSujetAsync(id, ct);
            if (sujet is null) return NotFound();

            await _annales.EnregistrerFicheAsync(id, null, Annales.Rejetee, null, ct);
            return NoContent();
        }

        /// <summary>Valide d'un coup toutes les fiches « à valider ». Rend `{ validees }`.</summary>
        [HttpPost("valider-tout")]
        public async Task<IActionResult> ValiderTout([FromServices] AnnalesService service, CancellationToken ct)
        {
            if (_travaux.EnCours) return Conflict(new { message = $"Un travail est en cours : {_travaux.Tache}." });
            return Ok(new { validees = await service.ValiderToutAsync(ct) });
        }

        /// <summary>Réécrit toutes les fiches, validées comprises (en arrière-plan, ≈ 0,06 $ pièce).</summary>
        [HttpPost("regenerer-tout")]
        public IActionResult RegenererTout() =>
            _travaux.Lancer("toutes les fiches", (s, ct) => s.RegenererToutAsync(ct))
                ? Accepted()
                : Conflict(new { message = $"Un travail est déjà en cours : {_travaux.Tache}." });

        /// <summary>Supprime tous les sujets, fiches et PDF. Rend `{ supprimes }`.</summary>
        [HttpDelete("tout")]
        public async Task<IActionResult> SupprimerTout([FromServices] AnnalesService service, CancellationToken ct)
        {
            if (_travaux.EnCours) return Conflict(new { message = $"Un travail est en cours : {_travaux.Tache}." });
            return Ok(new { supprimes = await service.SupprimerToutAsync(ct) });
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Supprimer(int id, [FromServices] AnnalesService service, CancellationToken ct) =>
            await service.SupprimerAsync(id, ct) ? NoContent() : NotFound();

        /// <summary>Un PDF du sujet, pour le relire avant de valider. Jamais montré à un enfant.</summary>
        [HttpGet("{id:int}/documents/{documentId:int}")]
        public async Task<IActionResult> Document(int id, int documentId, [FromServices] IStockageAnnales stockage, CancellationToken ct)
        {
            var sujet = await _annales.GetSujetAsync(id, ct);
            var document = sujet?.Documents.FirstOrDefault(d => d.Id == documentId);
            if (document is null) return NotFound();

            var octets = await stockage.LireAsync(document.Chemin, ct);
            return octets is null ? StatusCode(410, new { message = "Le PDF n'est plus sur le disque." }) : File(octets, "application/pdf", document.Nom);
        }

        /// <summary>LE DÉPÔT MANUEL, en secours : un à quatre PDF pour une épreuve et une année.</summary>
        [HttpPost("deposer")]
        [RequestSizeLimit(Annales.DocumentsMax * Annales.PdfMax + 64 * 1024)]
        public async Task<IActionResult> Deposer(
            [FromForm] string epreuveCode, [FromForm] int annee, [FromForm] List<IFormFile> fichiers,
            [FromServices] AnnalesService service, CancellationToken ct)
        {
            if (fichiers is null || fichiers.Count == 0) return BadRequest(new { message = "Aucun PDF reçu." });
            if (fichiers.Count > Annales.DocumentsMax) return BadRequest(new { message = $"{Annales.DocumentsMax} PDF au plus par épreuve." });

            var epreuves = await _annales.GetEpreuvesAsync(annee, ct);
            if (!epreuves.Any(e => e.Code.Equals(epreuveCode, StringComparison.OrdinalIgnoreCase)))
            {
                return BadRequest(new { message = "Épreuve inconnue." });
            }

            var lus = new List<(string, byte[])>();
            foreach (var f in fichiers)
            {
                if (f.Length == 0 || f.Length > Annales.PdfMax) return BadRequest(new { message = $"{f.FileName} : vide ou trop lourd (20 Mo au plus)." });
                using var memoire = new MemoryStream();
                await f.CopyToAsync(memoire, ct);
                lus.Add((f.FileName, memoire.ToArray()));
            }

            var sujet = await service.DeposerAsync(epreuveCode.ToUpperInvariant(), annee, lus, ct);
            return sujet is null
                ? BadRequest(new { message = "Dépôt refusé : un fichier n'est pas un PDF, ou le sujet de cette année est déjà validé." })
                : Ok(new { sujet.Id });
        }
    }
}
