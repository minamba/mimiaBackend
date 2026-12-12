using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Api.Auth;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// LES RÈGLES DES POPUPS, sans base ni HTTP (testées seules) : variables, lien interne, longueurs.
    /// </summary>
    public static class PopupsRegles
    {
        public const int TitreMax = 120;
        public const int TexteMax = 4000;
        public const int NomMax = 120;
        public const int BoutonLibelleMax = 60;
        public const int BoutonLienMax = 300;

        /// <summary>
        /// UN LIEN INTERNE SEULEMENT : un chemin du site (« /tarifs », « /eleves »). Pas de « //autre-site », pas de
        /// « javascript: », pas d'adresse complète : la popup ne doit jamais envoyer un parent ou un enfant ailleurs.
        /// </summary>
        public static bool LienInterneValide(string? lien) =>
            !string.IsNullOrWhiteSpace(lien)
            && lien.Length <= BoutonLienMax
            && lien.StartsWith('/')
            && !lien.StartsWith("//")
            && !lien.Contains('\\')
            && !lien.Any(char.IsWhiteSpace)
            && !lien.Contains(':');

        /// <summary>Le message d'erreur, ou null si le contenu est bon. Bouton : libellé ET lien, ou ni l'un ni l'autre.</summary>
        public static string? Verifier(string? titre, string? texte, string? boutonLibelle, string? boutonLien)
        {
            if (string.IsNullOrWhiteSpace(titre)) return "Le titre est obligatoire.";
            if (titre.Trim().Length > TitreMax) return $"Le titre dépasse {TitreMax} caractères.";
            if (string.IsNullOrWhiteSpace(texte)) return "Le texte est obligatoire.";
            if (texte.Length > TexteMax) return $"Le texte dépasse {TexteMax} caractères.";

            var avecLibelle = !string.IsNullOrWhiteSpace(boutonLibelle);
            var avecLien = !string.IsNullOrWhiteSpace(boutonLien);
            if (avecLibelle != avecLien) return "Le bouton demande un libellé ET un lien (ou aucun des deux).";
            if (avecLibelle && boutonLibelle!.Trim().Length > BoutonLibelleMax)
                return $"Le libellé du bouton dépasse {BoutonLibelleMax} caractères.";
            if (avecLien && !LienInterneValide(boutonLien!.Trim()))
                return "Le lien du bouton doit être une page du site, qui commence par « / » (ex. /tarifs).";
            return null;
        }

        /// <summary>
        /// LES VARIABLES, COMME DANS LES MAILS : `{{prenom}}` = prénom du parent, `{{prenomEnfant}}` = prénom de l'enfant
        /// (pour la popup d'un enfant : le sien ; pour celle du parent : ceux des enfants qui la reçoivent aussi, sinon
        /// « votre enfant »).
        /// </summary>
        public static string Remplir(string texte, string? prenomParent, IReadOnlyList<string> prenomsEnfants)
        {
            var enfants = prenomsEnfants.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList();
            var enfant = enfants.Count switch
            {
                0 => "votre enfant",
                1 => enfants[0],
                _ => string.Join(", ", enfants.Take(enfants.Count - 1)) + " et " + enfants[^1],
            };
            var parent = string.IsNullOrWhiteSpace(prenomParent) ? "" : prenomParent.Trim();

            return texte
                .Replace("{{prenomEnfant}}", enfant)
                .Replace("{{prenom}}", parent);
        }

        public static bool Active(PopupEnvoi envoi, DateTime maintenant) =>
            envoi.RetireLe is null && (envoi.FinLe is null || envoi.FinLe > maintenant);

        // ------------------------------------------------------------------ « Chercher un parent » (Min's, 12/12, Telegram 6763)

        public const int RechercheMin = 2;
        public const int RechercheMax = 10;

        /// <summary>Minuscules, sans accents (« Élodie » → « elodie ») : la recherche ne tient compte ni des unes ni des autres.</summary>
        public static string Normaliser(string? s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var decompose = s.Trim().Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder(decompose.Length);
            foreach (var c in decompose)
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            return sb.ToString().Normalize(System.Text.NormalizationForm.FormC).ToLowerInvariant();
        }

        /// <summary>
        /// LE PARENT CORRESPOND si le terme est dans son mail, son prénom, son nom, ou « prénom nom » / « nom prénom »
        /// (n'importe quelle partie). Terme déjà normalisé.
        /// </summary>
        public static bool Correspond(string terme, string? prenom, string? nom, string? mail)
        {
            if (terme.Length == 0) return false;
            var p = Normaliser(prenom);
            var n = Normaliser(nom);
            return Normaliser(mail).Contains(terme) || p.Contains(terme) || n.Contains(terme)
                || $"{p} {n}".Contains(terme) || $"{n} {p}".Contains(terme);
        }
    }

    /// <summary>
    /// L'ONGLET ADMIN « POPUPS » — Min's, le 11/12/2026 (Telegram 6551). Droit `popups` (le super-admin a tout).
    /// </summary>
    [ApiController]
    [Authorize(Policy = "EstAdmin")]
    [Route("admin/popups")]
    public class PopupsAdminController : ControllerBase
    {
        public const string Droit = "popups";

        private readonly SchoolWebAppDatabaseContext _db;
        private readonly IAdminRepository _admin;
        private readonly ICurrentUserAccessor _utilisateur;
        private readonly ILogger<PopupsAdminController> _logger;

        public PopupsAdminController(
            SchoolWebAppDatabaseContext db, IAdminRepository admin, ICurrentUserAccessor utilisateur,
            ILogger<PopupsAdminController> logger)
        {
            _db = db;
            _admin = admin;
            _utilisateur = utilisateur;
            _logger = logger;
        }

        private async Task<bool> AutoriseAsync() =>
            User.IsInRole("SuperAdmin") || (await _admin.GetOngletsAdminParMailAsync(_utilisateur.Mail)).Contains(Droit);

        private ObjectResult Interdit() =>
            StatusCode(403, new { message = "Vous n’avez pas le droit de gérer les popups." });

        public sealed record ModeleRequete(string? Nom, string? Titre, string? Texte, string? BoutonLibelle, string? BoutonLien, string? Theme = null);

        public sealed record EnvoiRequete(
            int? ModeleId, string? Cible, int? ParentId, List<int>? EleveIds, DateTime? FinLe);

        // ------------------------------------------------------------------ modèles

        [HttpGet("modeles")]
        public async Task<IActionResult> ListerModeles(CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var modeles = await _db.PopupModeles.AsNoTracking().OrderByDescending(m => m.ModifieLe).ToListAsync(ct);
            return Ok(modeles.Select(VueModele));
        }

        [HttpPost("modeles")]
        public async Task<IActionResult> CreerModele([FromBody] ModeleRequete requete, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var erreur = VerifierModele(requete);
            if (erreur is not null) return BadRequest(new { message = erreur });

            var maintenant = DateTime.UtcNow;
            var modele = new PopupModele { CreeLe = maintenant };
            Appliquer(modele, requete with { Theme = await AlignerThemeAsync(requete.Theme, ct) }, maintenant);
            _db.PopupModeles.Add(modele);
            await _db.SaveChangesAsync(ct);
            return Ok(VueModele(modele));
        }

        [HttpPut("modeles/{id:int}")]
        public async Task<IActionResult> ModifierModele(int id, [FromBody] ModeleRequete requete, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var modele = await _db.PopupModeles.FirstOrDefaultAsync(m => m.Id == id, ct);
            if (modele is null) return NotFound(new { message = "Modèle introuvable." });
            var erreur = VerifierModele(requete);
            if (erreur is not null) return BadRequest(new { message = erreur });

            Appliquer(modele, requete with { Theme = await AlignerThemeAsync(requete.Theme, ct) }, DateTime.UtcNow);
            await _db.SaveChangesAsync(ct);
            return Ok(VueModele(modele));
        }

        [HttpDelete("modeles/{id:int}")]
        public async Task<IActionResult> SupprimerModele(int id, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var modele = await _db.PopupModeles.FirstOrDefaultAsync(m => m.Id == id, ct);
            if (modele is null) return NotFound();
            _db.PopupModeles.Remove(modele);
            await _db.SaveChangesAsync(ct);
            return NoContent();
        }

        /// <summary>Complément 7066 : « noël » reprend l'écriture d'un thème existant « Noël » ; « Autres » = vide.</summary>
        private async Task<string?> AlignerThemeAsync(string? theme, CancellationToken ct)
        {
            if (theme is null) return null;
            var existants = await _db.PopupModeles.AsNoTracking()
                .Where(m => m.Theme != null).Select(m => m.Theme).Distinct().ToListAsync(ct);
            return SchoolWebApp.Domain.Models.ThemeModele.Aligner(theme, existants);
        }

        private static string? VerifierModele(ModeleRequete r)
        {
            if (string.IsNullOrWhiteSpace(r.Nom)) return "Le nom du modèle est obligatoire.";
            if (r.Nom.Trim().Length > PopupsRegles.NomMax) return $"Le nom dépasse {PopupsRegles.NomMax} caractères.";
            if ((r.Theme?.Trim().Length ?? 0) > SchoolWebApp.Domain.Models.ThemeModele.LongueurMax) return "Le thème dépasse 60 caractères.";
            return PopupsRegles.Verifier(r.Titre, r.Texte, r.BoutonLibelle, r.BoutonLien);
        }

        private static void Appliquer(PopupModele m, ModeleRequete r, DateTime maintenant)
        {
            m.Nom = r.Nom!.Trim();
            // Le thème (12/12/2026) : absent = inchangé ; vide = « Autres ».
            if (r.Theme is not null) m.Theme = string.IsNullOrWhiteSpace(r.Theme) ? null : r.Theme.Trim();
            m.Titre = r.Titre!.Trim();
            m.Texte = r.Texte!.Replace("\r\n", "\n");
            m.BoutonLibelle = string.IsNullOrWhiteSpace(r.BoutonLibelle) ? null : r.BoutonLibelle.Trim();
            m.BoutonLien = string.IsNullOrWhiteSpace(r.BoutonLien) ? null : r.BoutonLien.Trim();
            m.ModifieLe = maintenant;
        }

        private static object VueModele(PopupModele m) => new
        {
            m.Id,
            m.Nom,
            m.Theme,
            m.Titre,
            m.Texte,
            m.BoutonLibelle,
            m.BoutonLien,
            creeLe = DateTime.SpecifyKind(m.CreeLe, DateTimeKind.Utc),
            modifieLe = DateTime.SpecifyKind(m.ModifieLe, DateTimeKind.Utc),
        };

        // ------------------------------------------------------------------ envois

        /// <summary>
        /// « CHERCHER UN PARENT » — Min's, le 12/12/2026 (Telegram 6763) : les propositions de l'autocomplétion, au plus
        /// 10, dès 2 caractères, sans tenir compte des majuscules ni des accents, sur le mail, le prénom et le nom.
        /// LECTURE SEULE (rien n'est modifié). Ici et non sur la liste de l'onglet Parents, qui peut être filtrée par sa
        /// propre recherche : « aucun parent trouvé » doit vouloir dire qu'il n'existe pas.
        /// </summary>
        [HttpGet("parents")]
        public async Task<IActionResult> ChercherParents([FromQuery] string? q, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var terme = PopupsRegles.Normaliser(q);
            if (terme.Length < PopupsRegles.RechercheMin) return Ok(Array.Empty<object>());

            // Sans accents côté base, le filtre se fait ici, sur une projection légère (id, prénom, nom, mail).
            var tous = await _db.Parents.AsNoTracking()
                .Select(p => new { p.Id, p.Prenom, p.Nom, p.Mail }).ToListAsync(ct);
            var trouves = tous
                .Where(p => PopupsRegles.Correspond(terme, p.Prenom, p.Nom, p.Mail))
                .OrderBy(p => PopupsRegles.Normaliser(p.Mail).StartsWith(terme) ? 0 : 1)
                .ThenBy(p => PopupsRegles.Normaliser(p.Mail), StringComparer.Ordinal)
                .ThenBy(p => p.Id)
                .Take(PopupsRegles.RechercheMax)
                .Select(p => new { id = p.Id, prenom = p.Prenom, nom = p.Nom, mail = p.Mail });
            return Ok(trouves.ToList());
        }

        /// <summary>Les enfants d'un parent, pour cocher ceux qui la reçoivent aussi.</summary>
        [HttpGet("parents/{parentId:int}/enfants")]
        public async Task<IActionResult> EnfantsDuParent(int parentId, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var enfants = await _db.Eleves.AsNoTracking().Where(e => e.ParentId == parentId)
                .OrderBy(e => e.Id).Select(e => new { e.Id, e.Prenom }).ToListAsync(ct);
            return Ok(enfants);
        }

        /// <summary>
        /// ENVOYER UN MODÈLE : `cible` = `parent` (le parent choisi + les enfants cochés, qui doivent être LES SIENS) ou
        /// `tous` (tous les parents et tous les enfants au moment de l'envoi) ou `parents` (tous les parents au moment de
        /// l'envoi, AUCUN enfant). Rien ne s'affiche en vue parent admin.
        /// </summary>
        [HttpPost("envois")]
        public async Task<IActionResult> Envoyer([FromBody] EnvoiRequete requete, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();

            var modele = requete.ModeleId is { } mid
                ? await _db.PopupModeles.AsNoTracking().FirstOrDefaultAsync(m => m.Id == mid, ct)
                : null;
            if (modele is null) return BadRequest(new { message = "Choisissez un modèle." });

            var maintenant = DateTime.UtcNow;
            DateTime? finLe = requete.FinLe is { } f ? DateTime.SpecifyKind(f.ToUniversalTime(), DateTimeKind.Utc) : null;
            if (finLe is { } fin && fin <= maintenant) return BadRequest(new { message = "La date de fin est déjà passée." });

            var envoi = new PopupEnvoi
            {
                ModeleId = modele.Id,
                Titre = modele.Titre,
                Texte = modele.Texte,
                BoutonLibelle = modele.BoutonLibelle,
                BoutonLien = modele.BoutonLien,
                EnvoyeLe = maintenant,
                EnvoyePar = _utilisateur.Mail,
                FinLe = finLe,
            };

            if (string.Equals(requete.Cible, PopupEnvoi.CibleTous, StringComparison.OrdinalIgnoreCase))
            {
                envoi.Cible = PopupEnvoi.CibleTous;
                var parents = await _db.Parents.AsNoTracking().Select(p => p.Id).ToListAsync(ct);
                var eleves = await _db.Eleves.AsNoTracking().Select(e => new { e.Id, e.ParentId }).ToListAsync(ct);
                envoi.Destinataires.AddRange(parents.Select(p => new PopupDestinataire { ParentId = p }));
                envoi.Destinataires.AddRange(eleves.Select(e => new PopupDestinataire { ParentId = e.ParentId, EleveId = e.Id }));
            }
            else if (string.Equals(requete.Cible, PopupEnvoi.CibleParents, StringComparison.OrdinalIgnoreCase))
            {
                // TOUS LES PARENTS, SANS LES ENFANTS (Min's, 11/12, Telegram 6640) : popup commerciale, jamais montrée à
                // un élève. Aucune ligne enfant → ni la connexion enfant ni la vue élève ne la trouvent (filtre EleveId).
                envoi.Cible = PopupEnvoi.CibleParents;
                var parents = await _db.Parents.AsNoTracking().Select(p => p.Id).ToListAsync(ct);
                envoi.Destinataires.AddRange(parents.Select(p => new PopupDestinataire { ParentId = p }));
            }
            else if (string.Equals(requete.Cible, PopupEnvoi.CibleParent, StringComparison.OrdinalIgnoreCase))
            {
                if (requete.ParentId is not { } parentId || !await _db.Parents.AnyAsync(p => p.Id == parentId, ct))
                    return BadRequest(new { message = "Choisissez un parent." });

                var demandes = (requete.EleveIds ?? []).Distinct().ToList();
                var siens = await _db.Eleves.AsNoTracking()
                    .Where(e => e.ParentId == parentId && demandes.Contains(e.Id))
                    .Select(e => e.Id).ToListAsync(ct);
                if (siens.Count != demandes.Count)
                    return BadRequest(new { message = "Un des enfants choisis n’est pas un enfant de ce parent." });

                envoi.Cible = PopupEnvoi.CibleParent;
                envoi.ParentId = parentId;
                envoi.Destinataires.Add(new PopupDestinataire { ParentId = parentId });
                envoi.Destinataires.AddRange(siens.Select(id => new PopupDestinataire { ParentId = parentId, EleveId = id }));
            }
            else
            {
                return BadRequest(new { message = "Cible inconnue : « parent », « parents » ou « tous »." });
            }

            _db.PopupEnvois.Add(envoi);
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation(
                "Popup {EnvoiId} envoyee ({Cible}) a {Nombre} destinataire(s) par {Admin}.",
                envoi.Id, envoi.Cible, envoi.Destinataires.Count, _utilisateur.Mail);
            return Ok(new { envoi.Id, destinataires = envoi.Destinataires.Count });
        }

        /// <summary>Les envois, les plus récents d'abord, avec le décompte « vue / pas encore vue ».</summary>
        [HttpGet("envois")]
        public async Task<IActionResult> ListerEnvois(CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var maintenant = DateTime.UtcNow;

            var envois = await _db.PopupEnvois.AsNoTracking()
                .OrderByDescending(e => e.EnvoyeLe).ThenByDescending(e => e.Id)
                .Take(500)
                .Select(e => new
                {
                    e.Id, e.Titre, e.Cible, e.ParentId, e.EnvoyeLe, e.EnvoyePar, e.FinLe, e.RetireLe,
                    total = e.Destinataires.Count,
                    vues = e.Destinataires.Count(d => d.VueLe != null),
                })
                .ToListAsync(ct);

            var parentIds = envois.Where(e => e.ParentId != null).Select(e => e.ParentId!.Value).Distinct().ToList();
            var noms = await _db.Parents.AsNoTracking().Where(p => parentIds.Contains(p.Id))
                .Select(p => new { p.Id, p.Prenom, p.Nom }).ToDictionaryAsync(p => p.Id, ct);

            return Ok(envois.Select(e => new
            {
                e.Id,
                e.Titre,
                e.Cible,
                e.ParentId,
                parent = e.ParentId is { } pid && noms.TryGetValue(pid, out var p) ? $"{p.Prenom} {p.Nom}".Trim() : null,
                envoyeLe = DateTime.SpecifyKind(e.EnvoyeLe, DateTimeKind.Utc),
                e.EnvoyePar,
                finLe = e.FinLe is { } f ? DateTime.SpecifyKind(f, DateTimeKind.Utc) : (DateTime?)null,
                retireLe = e.RetireLe is { } r ? DateTime.SpecifyKind(r, DateTimeKind.Utc) : (DateTime?)null,
                statut = e.RetireLe != null ? "retiree" : e.FinLe != null && e.FinLe <= maintenant ? "terminee" : "active",
                e.total,
                e.vues,
            }));
        }

        /// <summary>Qui l'a vue, qui pas encore (et quand).</summary>
        [HttpGet("envois/{id:int}")]
        public async Task<IActionResult> DetailEnvoi(int id, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var envoi = await _db.PopupEnvois.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
            if (envoi is null) return NotFound();

            var lignes = await (
                from d in _db.PopupDestinataires.AsNoTracking().Where(d => d.EnvoiId == id)
                join p in _db.Parents.AsNoTracking() on d.ParentId equals p.Id into pj
                from p in pj.DefaultIfEmpty()
                join e in _db.Eleves.AsNoTracking() on d.EleveId equals (int?)e.Id into ej
                from e in ej.DefaultIfEmpty()
                orderby d.ParentId, d.EleveId
                select new
                {
                    d.Id,
                    d.ParentId,
                    d.EleveId,
                    parent = p == null ? null : (p.Prenom + " " + p.Nom).Trim(),
                    enfant = e == null ? null : e.Prenom,
                    d.VueLe,
                }).ToListAsync(ct);

            return Ok(new
            {
                envoi.Id,
                envoi.Titre,
                envoi.Texte,
                envoi.BoutonLibelle,
                envoi.BoutonLien,
                envoi.Cible,
                envoyeLe = DateTime.SpecifyKind(envoi.EnvoyeLe, DateTimeKind.Utc),
                finLe = envoi.FinLe is { } f ? DateTime.SpecifyKind(f, DateTimeKind.Utc) : (DateTime?)null,
                retireLe = envoi.RetireLe is { } r ? DateTime.SpecifyKind(r, DateTimeKind.Utc) : (DateTime?)null,
                destinataires = lignes.Select(l => new
                {
                    l.Id,
                    l.ParentId,
                    l.EleveId,
                    l.parent,
                    l.enfant,
                    vueLe = l.VueLe is { } v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : (DateTime?)null,
                }),
            });
        }

        /// <summary>« RETIRER » : plus affichée à personne à partir de maintenant. Les « vues » déjà notées restent.</summary>
        [HttpPost("envois/{id:int}/retirer")]
        public async Task<IActionResult> Retirer(int id, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var envoi = await _db.PopupEnvois.FirstOrDefaultAsync(e => e.Id == id, ct);
            if (envoi is null) return NotFound();
            envoi.RetireLe ??= DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Popup {EnvoiId} retiree par {Admin}.", id, _utilisateur.Mail);
            return NoContent();
        }
    }

    /// <summary>
    /// CÔTÉ PARENT ET CÔTÉ ENFANT : les popups en attente de celui qui est connecté (la plus ancienne d'abord), et
    /// « vue » à la fermeture. Un enfant ne voit que les SIENNES, un parent que les siennes (pas celles de ses enfants).
    /// En vue parent admin : rien (aucune fenêtre automatique, règle MEP 10n), et rien n'est noté.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("popups")]
    public class PopupsController : ControllerBase
    {
        private readonly SchoolWebAppDatabaseContext _db;
        private readonly ICurrentUserAccessor _utilisateur;

        public PopupsController(SchoolWebAppDatabaseContext db, ICurrentUserAccessor utilisateur)
        {
            _db = db;
            _utilisateur = utilisateur;
        }

        private async Task<int?> ParentIdAsync(CancellationToken ct)
        {
            var sub = _utilisateur.IdentityUserId;
            if (string.IsNullOrWhiteSpace(sub)) return null;
            return await _db.Parents.AsNoTracking().Where(p => p.IdentityUserId == sub)
                .Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        }

        [HttpGet("a-afficher")]
        [AutoriseEleve]
        public async Task<IActionResult> AAfficher(CancellationToken ct)
        {
            if (_utilisateur.VueAdmin) return Ok(Array.Empty<object>());
            var parentId = await ParentIdAsync(ct);
            if (parentId is null) return Ok(Array.Empty<object>());

            var eleveId = _utilisateur.EleveId;
            var maintenant = DateTime.UtcNow;

            var lignes = await _db.PopupDestinataires.AsNoTracking()
                .Where(d => d.ParentId == parentId && d.EleveId == eleveId && d.VueLe == null
                            && d.Envoi!.RetireLe == null && (d.Envoi.FinLe == null || d.Envoi.FinLe > maintenant))
                .OrderBy(d => d.Envoi!.EnvoyeLe).ThenBy(d => d.Id)
                .Select(d => new
                {
                    d.Id,
                    d.EnvoiId,
                    d.Envoi!.Titre,
                    d.Envoi.Texte,
                    d.Envoi.BoutonLibelle,
                    d.Envoi.BoutonLien,
                })
                .Take(20)
                .ToListAsync(ct);
            if (lignes.Count == 0) return Ok(Array.Empty<object>());

            var prenomParent = await _db.Parents.AsNoTracking().Where(p => p.Id == parentId)
                .Select(p => p.Prenom).FirstOrDefaultAsync(ct);

            var envoiIds = lignes.Select(l => l.EnvoiId).ToList();
            var enfantsParEnvoi = await (
                from d in _db.PopupDestinataires.AsNoTracking()
                where envoiIds.Contains(d.EnvoiId) && d.ParentId == parentId && d.EleveId != null
                join e in _db.Eleves.AsNoTracking() on d.EleveId equals (int?)e.Id
                select new { d.EnvoiId, e.Id, e.Prenom }).ToListAsync(ct);

            return Ok(lignes.Select(l =>
            {
                var prenoms = eleveId is { } moi
                    ? enfantsParEnvoi.Where(x => x.EnvoiId == l.EnvoiId && x.Id == moi).Select(x => x.Prenom ?? "").ToList()
                    : enfantsParEnvoi.Where(x => x.EnvoiId == l.EnvoiId).OrderBy(x => x.Id).Select(x => x.Prenom ?? "").ToList();
                return new
                {
                    l.Id,
                    titre = PopupsRegles.Remplir(l.Titre, prenomParent, prenoms),
                    texte = PopupsRegles.Remplir(l.Texte, prenomParent, prenoms),
                    l.BoutonLibelle,
                    l.BoutonLien,
                };
            }));
        }

        /// <summary>Fermée : ne se réaffichera plus pour CE destinataire. Seulement la sienne (sinon 404).</summary>
        [HttpPost("{id:int}/vue")]
        [AutoriseEleve]
        public async Task<IActionResult> MarquerVue(int id, CancellationToken ct)
        {
            if (_utilisateur.VueAdmin) return NoContent();
            var parentId = await ParentIdAsync(ct);
            if (parentId is null) return NotFound();
            var eleveId = _utilisateur.EleveId;

            var ligne = await _db.PopupDestinataires
                .FirstOrDefaultAsync(d => d.Id == id && d.ParentId == parentId && d.EleveId == eleveId, ct);
            if (ligne is null) return NotFound();

            ligne.VueLe ??= DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            return NoContent();
        }
    }
}
