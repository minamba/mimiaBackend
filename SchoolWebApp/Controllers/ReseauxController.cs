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

            // LES PASTILLES D'OTHMAN (lot 2) : jugées sur TOUT l'historique de la pub, jamais sur la période affichée.
            var paris = FuseauParis();
            var maintenant = DateTime.UtcNow;
            var dernierCollecte = lignes.Count > 0 ? lignes.Max(l => l.ReleveLe) : maintenant;
            var releveParis = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(dernierCollecte, DateTimeKind.Utc), paris);
            var jourReleve = DateOnly.FromDateTime(releveParis);
            // JEU A/B — MÊMES JOURS DES DEUX CÔTÉS (09/12/2026) : Meta ne donne que des JOURS (hier + aujourd'hui, jours de
            // Paris, aujourd'hui arrêté au relevé) ; la base était comptée sur 48 h GLISSANTES jusqu'à maintenant → faux écart
            // (essais d'avant-hier soir ou d'après le relevé comptés d'un seul côté). La base suit désormais la même fenêtre.
            var (suiviDebutUtc, suiviFinUtc) = SeuilsOthman.FenetreSuivi(jourReleve, dernierCollecte, paris);
            var essaisBaseSuivi = await _db.ReperesMeta.AsNoTracking()
                .CountAsync(r => r.EssaiEnvoyeLe != null && r.EssaiEnvoyeLe >= suiviDebutUtc && r.EssaiEnvoyeLe <= suiviFinUtc, ct);

            (string? Nom, int? Id) Campagne(int? idParent)
            {
                var parent = idParent is { } i ? parId.GetValueOrDefault(i) : null;
                if (parent?.Type == "campagne") return (parent.Nom, parent.Id);
                var c = parent?.ParentElementId is { } ic ? parId.GetValueOrDefault(ic) : null;
                return (c?.Nom, c?.Id);
            }
            var pubsMeta = elements.Where(e => e.Type == "pub").ToList();
            var essaisParCampagne = pubsMeta.GroupBy(p => Campagne(p.ParentElementId).Id ?? 0).ToDictionary(
                g => g.Key,
                g => (
                    Tout: g.Sum(p => parPub[p.Id].Sum(l => l.EssaisMeta ?? 0)),
                    Recents: g.Sum(p => parPub[p.Id].Where(l => l.Jour >= jourReleve.AddDays(-1)).Sum(l => l.EssaisMeta ?? 0))));
            var fiables = essaisParCampagne.ToDictionary(k => k.Key, k => SeuilsOthman.SuiviFiable(k.Value.Tout, k.Value.Recents, essaisBaseSuivi));

            Pastille Juger(int idPub, string? statut, int? idParent)
            {
                var hist = parPub[idPub].ToList();
                var (nomCampagne, idCampagne) = Campagne(idParent);
                var parJour = hist.GroupBy(l => l.Jour).ToDictionary(g => g.Key, g => g.Sum(l => l.Depense ?? 0m));
                return SeuilsOthman.Juger(new PubAJuger(
                    statut, nomCampagne, hist.Sum(l => l.Depense ?? 0m), hist.Sum(l => l.Impressions ?? 0), hist.Sum(l => l.ClicsLien ?? 0),
                    hist.Sum(l => l.EssaisMeta ?? 0), hist.Sum(l => l.AbonnementsMeta ?? 0),
                    SeuilsOthman.Depense24h(parJour, jourReleve, releveParis.TimeOfDay.TotalHours)),
                    fiables.GetValueOrDefault(idCampagne ?? 0));
            }

            var pubs = pubsMeta.Select(p =>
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
                    pastille = Juger(p.Id, p.Statut, p.ParentElementId),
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
                essaisBaseSuivi,
                suivi = fiables.ToDictionary(f => f.Key.ToString(), f => f.Value ? "A" : "B"),
                // Le libellé honnête du jeu A/B : ce que Meta voit et ce que la base compte, sur la MÊME fenêtre.
                suiviDetail = essaisParCampagne.ToDictionary(k => k.Key.ToString(),
                    k => new { essaisMeta = k.Value.Recents, essaisBase = essaisBaseSuivi }),
                suiviFenetre = new
                {
                    du = DateTime.SpecifyKind(suiviDebutUtc, DateTimeKind.Utc),
                    au = DateTime.SpecifyKind(suiviFinUtc, DateTimeKind.Utc),
                    libelle = SeuilsOthman.LibelleFenetreSuivi,
                },
                pubs,
            });
        }

        public static TimeZoneInfo FuseauParis() =>
            TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "Romance Standard Time" : "Europe/Paris");

        public static readonly string[] TypesInstagram = ["post", "reel", "carrousel", "story"];

        /// <summary>
        /// RÉSEAUX EN DIRECT (08/12/2026, Min's 5706) : appelé par l'écran à l'ouverture d'un onglet (et par « Actualiser »).
        /// Lit la plateforme (cache 90 s, délai 8 s), range les chiffres comme un relevé (mode fusion), puis l'écran recharge
        /// son onglet. En repli, rien n'est écrit et <c>dernierReleve</c> dit de quand datent les chiffres affichés.
        /// POST (et non GET) : l'appel écrit en base (tables Réseaux seulement, jamais de donnée de parent ou d'enfant).
        /// </summary>
        [HttpPost("{reseau}/live")]
        public async Task<IActionResult> Live(string reseau, [FromServices] ReseauxLive live, [FromQuery] bool forcer, CancellationToken ct, [FromQuery] DateOnly? du = null)
        {
            if (!await AutoriseAsync()) return Interdit();
            reseau = reseau.Trim().ToLowerInvariant().Replace('-', '_');
            if (!ReseauxLive.Reseaux.Contains(reseau)) return BadRequest(new { message = "Réseau sans lecture en direct." });
            var depuis = reseau == "meta_ads" && du is { } debutEcran ? await PremierJourMetaOuvertAsync(debutEcran, live.Maintenant, ct) : null;

            var etat = await live.ActualiserAsync(reseau, async corps =>
            {
                var idCompte = corps.Compte?.IdExterne?.Trim();
                // le compte doit déjà exister (créé par le collecteur) : un mauvais identifiant ne crée rien
                if (idCompte is null || !await _db.ReseauComptes.AnyAsync(c => c.Reseau == reseau && c.IdExterne == idCompte, ct)) return -1;
                if (ReseauxReleves.Verifier(corps) is { } raison)
                    throw new InvalidOperationException(raison);
                var r = await new ReseauxReleves(_db).EnregistrerAsync(corps, DateTime.UtcNow, ct, fusion: true);
                return r.Releves;
            }, forcer, ct, depuis);

            DateTime? dernier = etat.ReleveLe;
            if (etat.Etat == "repli")
            {
                var majElements = await _db.ReseauElements.AsNoTracking().Where(e => e.Reseau == reseau).MaxAsync(e => (DateTime?)e.MajLe, ct);
                var majComptes = await _db.ReseauComptesJour.AsNoTracking().Where(c => c.Compte!.Reseau == reseau).MaxAsync(c => (DateTime?)c.ReleveLe, ct);
                dernier = majElements > majComptes || majComptes is null ? majElements : majComptes;
            }
            return Ok(new
            {
                reseau,
                etat = etat.Etat,
                raison = etat.Raison,
                dernierReleve = dernier is { } d ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : (DateTime?)null,
                cacheSecondes = live.CacheSecondes,
            });
        }

        /// <summary>
        /// PUBS META SANS RELEVÉ PROGRAMMÉ (10/12/2026, Min's 6089) : le 1er jour de la période de l'écran (de <paramref name="du"/>
        /// à J-7, 90 jours au plus) qui n'a jamais été « fermé » ; null si tous le sont. J-6 → J sont toujours relus par le
        /// direct (fenêtre du relevé programmé : les essais sont attribués jusqu'à 7 jours après le clic). Un jour j n'est
        /// donc « fermé » que s'il a été relu à partir de j+6 (minuit, Paris), comme le dernier passage du collecteur qui
        /// le couvrait — plus dès le lendemain (Omar, 10/12). Un jour sans aucune dépense n'a pas de ligne : il est relu
        /// (une seule requête Meta pour toute la période, sans coût notable).
        /// </summary>
        private async Task<DateOnly?> PremierJourMetaOuvertAsync(DateOnly du, DateTime maintenantUtc, CancellationToken ct)
        {
            var jour = ReseauxLive.JourParis(maintenantUtc);
            var debut = du < jour.AddDays(-ReseauxLive.JoursMetaMax) ? jour.AddDays(-ReseauxLive.JoursMetaMax) : du;
            var fin = jour.AddDays(-ReseauxLive.JoursMetaToujours);
            if (debut > fin) return null;
            var fermes = await _db.ReseauRelevesJour.AsNoTracking()
                .Where(r => r.Element!.Reseau == "meta_ads" && r.Jour >= debut && r.Jour <= fin)
                .GroupBy(r => r.Jour).Select(g => new { Jour = g.Key, Dernier = g.Max(r => r.ReleveLe) })
                .ToDictionaryAsync(x => x.Jour, x => x.Dernier, ct);
            for (var j = debut; j <= fin; j = j.AddDays(1))
                if (!fermes.TryGetValue(j, out var le) || le < DebutDuJourParisUtc(j.AddDays(ReseauxLive.JoursMetaToujours - 1))) return j;
            return null;
        }

        /// <summary>Minuit (Paris) du jour donné, en UTC.</summary>
        public static DateTime DebutDuJourParisUtc(DateOnly jour) =>
            TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(jour.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified), FuseauParis());

        // ================================================================ TIKTOK EN DIRECT (09/12/2026, Min's 5943-5954)

        public sealed record EntreeConnexionTiktok(string? Code, string? State);

        /// <summary>« Connecter TikTok » : l'URL d'autorisation (lecture seule, 3 droits) avec un <c>state</c> gardé 10 min.</summary>
        [HttpPost("tiktok/autoriser")]
        public async Task<IActionResult> AutoriserTiktok([FromServices] ReseauxTiktok tiktok)
        {
            if (!await AutoriseAsync()) return Interdit();
            return tiktok.UrlAutorisation() is { } url
                ? Ok(new { url })
                : BadRequest(new { message = "TikTok n’est pas configuré sur le serveur (clés de l’app absentes)." });
        }

        /// <summary>Retour de TikTok (page front <c>/admin/reseaux/tiktok-retour</c>) : vérifie le <c>state</c>, échange le code, enregistre le jeton chiffré.</summary>
        [HttpPost("tiktok/connexion")]
        public async Task<IActionResult> ConnexionTiktok([FromBody] EntreeConnexionTiktok? e, [FromServices] ReseauxTiktok tiktok, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            if (!tiktok.Configure) return BadRequest(new { message = "TikTok n’est pas configuré sur le serveur (clés de l’app absentes)." });
            if (string.IsNullOrWhiteSpace(e?.Code)) return BadRequest(new { message = "Code TikTok absent." });
            if (!tiktok.ConsommerState(e.State))
                return BadRequest(new { message = "Lien de connexion expiré ou invalide : recommencez depuis « Connecter TikTok »." });
            try
            {
                await tiktok.ConnecterAsync(e.Code.Trim(), ct);
            }
            catch (RefusTiktok r)
            {
                _logger.LogWarning("Connexion TikTok refusée ({Code}).", r.Code);
                return BadRequest(new { message = $"TikTok a refusé la connexion ({r.Code})." });
            }
            catch (HttpRequestException h)
            {
                _logger.LogWarning("Connexion TikTok : échec ({Code}).", h.StatusCode);
                return StatusCode(502, new { message = "TikTok n’a pas pu être joint : réessayez." });
            }
            _logger.LogInformation("TikTok connecté (jeton enregistré, chiffré).");
            return Ok(new { connecte = true });
        }

        /// <summary>
        /// TIKTOK EN DIRECT : lecture au clic (cache 90 s, délai 8 s), sommes de la période (vidéos PUBLIÉES entre
        /// <paramref name="du"/> et <paramref name="au"/>), relevé rangé en base (fusion) si la ligne de compte existe.
        /// En repli : dernières valeurs lues, sinon celles de la base. Un échec TikTok ne touche aucun autre réseau.
        /// </summary>
        [HttpPost("tiktok/live")]
        public async Task<IActionResult> LiveTiktok([FromServices] ReseauxTiktok tiktok, [FromQuery] bool forcer, [FromQuery] DateOnly? du, [FromQuery] DateOnly? au, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            const string reseau = "tiktok";
            var etat = await tiktok.ActualiserAsync(du, forcer, async corps =>
            {
                var idCompte = corps.Compte!.IdExterne!.Trim();
                if (!tiktok.CreerCompte && !await _db.ReseauComptes.AnyAsync(c => c.Reseau == reseau && c.IdExterne == idCompte, ct)) return -1;
                if (ReseauxReleves.Verifier(corps) is { } raison) throw new InvalidOperationException(raison);
                return (await new ReseauxReleves(_db).EnregistrerAsync(corps, DateTime.UtcNow, ct, fusion: true)).Releves;
            }, ct);

            var source = etat.Compte is null ? null : etat.Etat is "direct" or "cache" ? "direct" : "memoire";
            if (etat.Compte is null && etat.Etat is "repli" or "a_reconnecter")
            {
                var base_ = await TiktokEnBaseAsync(ct);
                if (base_ is not null) { etat = etat with { Compte = base_.Value.Compte, Videos = base_.Value.Videos, LuLe = base_.Value.Le }; source = "base"; }
            }
            var totaux = ReseauxTiktok.Totaux(etat.Videos, du, au);
            // COURBE DES ABONNÉS (09/12, Min's 5979) : les relevés quotidiens en base (relevés du clic + historique
            // TikTok Studio injecté), tous les jours ; l'écran garde ceux de la période choisie.
            var jours = await _db.ReseauComptesJour.AsNoTracking()
                .Where(j => j.Compte!.Reseau == reseau && j.Abonnes != null)
                .OrderBy(j => j.Jour)
                .Select(j => new { jour = j.Jour, abonnes = j.Abonnes })
                .ToListAsync(ct);
            bool Dans(VideoTiktok v) => (du is null && au is null) || (v.PublieLe is { } p && ReseauxLive.JourParis(p) is var j && (du is null || j >= du) && (au is null || j <= au));
            return Ok(new
            {
                reseau,
                etat = etat.Etat,
                raison = etat.Raison,
                source,
                dernierReleve = etat.LuLe is { } d ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : (DateTime?)null,
                cacheSecondes = tiktok.CacheSecondes,
                complet = etat.Complet,
                compte = etat.Compte is { } c ? new { c.Nom, c.AvatarUrl, c.Abonnes, c.Abonnements, c.JaimeTotal, c.Videos } : null,
                periode = new { du, au, totaux.NbVideos, totaux.Vues, totaux.Jaime, totaux.Commentaires, totaux.Partages, totaux.Engagement },
                jours,
                videos = etat.Videos.OrderByDescending(v => v.PublieLe ?? DateTime.MinValue).Select(v => new
                {
                    v.Id, v.Titre, publieLe = v.PublieLe is { } p ? DateTime.SpecifyKind(p, DateTimeKind.Utc) : (DateTime?)null,
                    v.DureeS, v.Lien, v.VignetteUrl, v.Vues, v.Jaime, v.Commentaires, v.Partages,
                    engagement = v.Vues is > 0 ? Math.Round((decimal)((v.Jaime ?? 0) + (v.Commentaires ?? 0) + (v.Partages ?? 0)) / v.Vues.Value, 4) : (decimal?)null,
                    dansPeriode = Dans(v),
                }),
            });
        }

        /// <summary>Dernières valeurs TikTok enregistrées en base (repli) ; null si aucun compte tiktok.</summary>
        private async Task<(CompteTiktok Compte, List<VideoTiktok> Videos, DateTime? Le)?> TiktokEnBaseAsync(CancellationToken ct)
        {
            var compte = await _db.ReseauComptes.AsNoTracking().Where(c => c.Reseau == "tiktok").Select(c => new { c.Id, c.IdExterne, c.Nom }).FirstOrDefaultAsync(ct);
            if (compte is null) return null;
            var jour = await _db.ReseauComptesJour.AsNoTracking().Where(c => c.CompteId == compte.Id).OrderByDescending(c => c.Jour)
                .Select(c => new { c.Abonnes, c.Publications, c.ReleveLe }).FirstOrDefaultAsync(ct);
            var elements = await _db.ReseauElements.AsNoTracking().Where(e => e.Reseau == "tiktok" && e.Type == "video")
                .Select(e => new { e.Id, e.IdExterne, e.Nom, e.Lien, e.VignetteUrl, e.PublieLe, e.MajLe }).ToListAsync(ct);
            var ids = elements.Select(e => e.Id).ToList();
            var releves = (await _db.ReseauRelevesJour.AsNoTracking().Where(r => ids.Contains(r.ElementId))
                    .Select(r => new { r.ElementId, r.Jour, r.Vues, r.Jaime, r.Commentaires, r.Partages, r.Autres }).ToListAsync(ct))
                .GroupBy(r => r.ElementId).ToDictionary(g => g.Key, g => g.OrderBy(r => r.Jour).Last());
            var videos = elements.Select(e =>
            {
                releves.TryGetValue(e.Id, out var r);
                return new VideoTiktok(e.IdExterne, e.Nom, e.PublieLe, DureeS(r?.Autres), e.Lien, e.VignetteUrl, r?.Vues, r?.Jaime, r?.Commentaires, r?.Partages);
            }).ToList();
            DateTime? le = jour?.ReleveLe;
            foreach (var m in elements.Select(e => (DateTime?)e.MajLe)) if (m > le || le is null) le = m;
            return (new CompteTiktok(compte.IdExterne, compte.Nom, null, jour?.Abonnes, null, null, jour?.Publications), videos, le);
        }

        /// <summary>
        /// INSTAGRAM (lot 2) : le compte (abonnés jour par jour, à partir du 1er relevé : cas 14) et ses publications
        /// avec leurs TOTAUX jour par jour (chiffres cumulés depuis la publication). Le gain du jour se calcule à l'écran
        /// (cas 12). Une mesure non fournie par Instagram reste null → « — » (cas 13). Aucune donnée de parent (cas 20).
        /// </summary>
        [HttpGet("instagram")]
        public async Task<IActionResult> Instagram(CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();

            const string reseau = "instagram";
            var comptes = await _db.ReseauComptes.AsNoTracking().Where(c => c.Reseau == reseau)
                .Select(c => new { c.Id, c.IdExterne, c.Nom }).ToListAsync(ct);
            var idsComptes = comptes.Select(c => c.Id).ToList();
            var comptesJour = await _db.ReseauComptesJour.AsNoTracking()
                .Where(c => idsComptes.Contains(c.CompteId))
                .OrderBy(c => c.Jour)
                .Select(c => new { c.CompteId, c.Jour, c.Abonnes, c.Publications, c.ReleveLe })
                .ToListAsync(ct);

            var elements = await _db.ReseauElements.AsNoTracking()
                .Where(e => e.Reseau == reseau && TypesInstagram.Contains(e.Type))
                .Select(e => new { e.Id, e.IdExterne, e.Type, e.Nom, e.Statut, e.Lien, e.VignetteUrl, e.PublieLe, e.CompteId, e.MajLe })
                .ToListAsync(ct);
            var ids = elements.Select(e => e.Id).ToList();
            var lignes = await _db.ReseauRelevesJour.AsNoTracking()
                .Where(r => ids.Contains(r.ElementId))
                .OrderBy(r => r.Jour)
                .Select(r => new
                {
                    r.ElementId, r.Jour, r.Vues, r.Portee, r.Jaime, r.Commentaires, r.Enregistrements, r.Partages,
                    r.DureeMoyenneVueMs, r.TauxPassage, r.ReleveLe, r.Autres,
                })
                .ToListAsync(ct);

            DateTime? dernier = null;
            foreach (var d in elements.Select(e => (DateTime?)e.MajLe).Concat(comptesJour.Select(c => (DateTime?)c.ReleveLe)))
                if (d is { } v && (dernier is null || v > dernier)) dernier = v;

            var paris = FuseauParis();
            var parElement = lignes.ToLookup(l => l.ElementId);
            return Ok(new
            {
                dernierReleve = dernier is { } dr ? DateTime.SpecifyKind(dr, DateTimeKind.Utc) : (DateTime?)null,
                comptes = comptes.Select(c => new
                {
                    c.Id,
                    c.IdExterne,
                    c.Nom,
                    jours = comptesJour.Where(j => j.CompteId == c.Id)
                        .Select(j => new { jour = j.Jour.ToString("yyyy-MM-dd"), j.Abonnes, j.Publications }),
                }),
                publications = elements
                    .OrderByDescending(e => e.PublieLe ?? DateTime.MinValue)
                    .Select(e => new
                    {
                        e.Id,
                        e.IdExterne,
                        e.Type,
                        e.Nom,
                        e.Statut,
                        e.Lien,
                        e.VignetteUrl,
                        publieLe = e.PublieLe is { } pl ? DateTime.SpecifyKind(pl, DateTimeKind.Utc) : (DateTime?)null,
                        // le jour de publication À PARIS (cas 12 : ce jour-là, gain = total)
                        jourPublication = e.PublieLe is { } pj
                            ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(pj, DateTimeKind.Utc), paris)).ToString("yyyy-MM-dd")
                            : null,
                        jours = parElement[e.Id].Select(l => new
                        {
                            jour = l.Jour.ToString("yyyy-MM-dd"),
                            l.Vues, l.Portee, l.Jaime, l.Commentaires, l.Enregistrements, l.Partages, l.DureeMoyenneVueMs, l.TauxPassage,
                        }),
                        // « ok | droit_manquant | indisponible » du dernier relevé qui le dit → l'écran explique un « – »
                        insights = parElement[e.Id].Select(l => EtatInsights(l.Autres)).LastOrDefault(i => i is not null),
                    }),
            });
        }

        /// <summary>
        /// X (10/12/2026, Min's Telegram 6083) : X n'a pas d'API chez nous (publié et relevé PAR LE NAVIGATEUR sur le VPS,
        /// `outils/x-publier.mjs stats`, 2×/jour, via `POST releves`) → l'onglet lit SEULEMENT la base, jamais X en direct.
        /// Le compte (abonnés jour par jour), et chaque post avec son DERNIER relevé (compteurs cumulés depuis la
        /// publication) : vues = impressions X, commentaires = réponses, partages = reposts, enregistrements = signets,
        /// <c>autres.citations</c>. Les sommes de la période se font à l'écran (posts publiés dans la période).
        /// </summary>
        [HttpGet("x")]
        public async Task<IActionResult> X(CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();

            const string reseau = "x";
            var compte = await _db.ReseauComptes.AsNoTracking().Where(c => c.Reseau == reseau)
                .OrderBy(c => c.Id).Select(c => new { c.Id, c.IdExterne, c.Nom }).FirstOrDefaultAsync(ct);
            var idCompte = compte?.Id ?? -1;
            var jours = await _db.ReseauComptesJour.AsNoTracking()
                .Where(j => j.CompteId == idCompte)
                .OrderBy(j => j.Jour)
                .Select(j => new { j.Jour, j.Abonnes, j.Publications, j.ReleveLe })
                .ToListAsync(ct);

            var elements = await _db.ReseauElements.AsNoTracking().Where(e => e.Reseau == reseau)
                .Select(e => new { e.Id, e.IdExterne, e.Nom, e.Lien, e.VignetteUrl, e.PublieLe, e.MajLe })
                .ToListAsync(ct);
            var ids = elements.Select(e => e.Id).ToList();
            var derniers = (await _db.ReseauRelevesJour.AsNoTracking()
                    .Where(r => ids.Contains(r.ElementId))
                    .Select(r => new { r.ElementId, r.Jour, r.Vues, r.Jaime, r.Commentaires, r.Partages, r.Enregistrements, r.Autres, r.ReleveLe })
                    .ToListAsync(ct))
                .GroupBy(r => r.ElementId)
                .ToDictionary(g => g.Key, g => g.OrderBy(r => r.Jour).Last());

            DateTime? dernier = null;
            foreach (var d in elements.Select(e => (DateTime?)e.MajLe)
                         .Concat(jours.Select(j => (DateTime?)j.ReleveLe))
                         .Concat(derniers.Values.Select(r => (DateTime?)r.ReleveLe)))
                if (d is { } v && (dernier is null || v > dernier)) dernier = v;

            var dernierJour = jours.LastOrDefault(j => j.Abonnes is not null) ?? jours.LastOrDefault();
            return Ok(new
            {
                reseau,
                dernierReleve = dernier is { } dr ? DateTime.SpecifyKind(dr, DateTimeKind.Utc) : (DateTime?)null,
                compte = compte is null ? null : new
                {
                    nom = compte.Nom,
                    idExterne = compte.IdExterne,
                    abonnes = dernierJour?.Abonnes,
                    publications = jours.LastOrDefault(j => j.Publications is not null)?.Publications,
                },
                jours = jours.Where(j => j.Abonnes is not null).Select(j => new { jour = j.Jour.ToString("yyyy-MM-dd"), abonnes = j.Abonnes }),
                posts = elements
                    .OrderByDescending(e => e.PublieLe ?? DateTime.MinValue)
                    .Select(e =>
                    {
                        derniers.TryGetValue(e.Id, out var r);
                        return new
                        {
                            id = e.IdExterne,
                            titre = e.Nom,
                            publieLe = e.PublieLe is { } pl ? DateTime.SpecifyKind(pl, DateTimeKind.Utc) : (DateTime?)null,
                            lien = e.Lien,
                            vignetteUrl = e.VignetteUrl,
                            jour = r?.Jour.ToString("yyyy-MM-dd"),
                            vues = r?.Vues,
                            jaime = r?.Jaime,
                            reponses = r?.Commentaires,
                            reposts = r?.Partages,
                            signets = r?.Enregistrements,
                            citations = NombreAutres(r?.Autres, "citations"),
                        };
                    }),
            });
        }

        /// <summary>Un nombre entier rangé dans la colonne JSON <c>Autres</c> (ex. <c>citations</c> de X) ; absent ou illisible → null.</summary>
        public static long? NombreAutres(string? autres, string cle)
        {
            if (string.IsNullOrWhiteSpace(autres)) return null;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(autres);
                return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                    && doc.RootElement.TryGetProperty(cle, out var v)
                    && v.ValueKind == System.Text.Json.JsonValueKind.Number && v.TryGetDouble(out var d) && d >= 0 && d < long.MaxValue
                    ? (long)Math.Round(d) : null;
            }
            catch (System.Text.Json.JsonException) { return null; }
        }

        /// <summary><c>autres.insights</c> (texte) d'un relevé Instagram ; absent ou illisible → null.</summary>
        public static string? EtatInsights(string? autres)
        {
            if (string.IsNullOrWhiteSpace(autres)) return null;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(autres);
                return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("insights", out var i) && i.ValueKind == System.Text.Json.JsonValueKind.String
                    ? i.GetString() : null;
            }
            catch (System.Text.Json.JsonException) { return null; }
        }

        public static readonly string[] TypesYoutube = ["short", "video"];
        public const int JoursYoutube = 90;

        /// <summary>
        /// YOUTUBE (08/12/2026, Min's 5335-5336) : la chaîne (abonnés jour par jour), ses vidéos avec leurs TOTAUX cumulés
        /// jour par jour (niveau 1) et, si Min's a autorisé YouTube Analytics, les chiffres DU JOUR par vidéo et pour la
        /// chaîne (niveau 2). Tout est limité aux <see cref="JoursYoutube"/> derniers jours (+1 jour de marge pour la
        /// différence « il y a 30 j »). Toutes les vidéos sont rendues (une vieille vidéo peut encore faire des vues).
        /// </summary>
        [HttpGet("youtube")]
        public async Task<IActionResult> Youtube(CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();

            const string reseau = "youtube";
            var paris = FuseauParis();
            var aujourdhui = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, paris));
            var depuis = aujourdhui.AddDays(-(JoursYoutube + 1));

            var comptes = await _db.ReseauComptes.AsNoTracking().Where(c => c.Reseau == reseau)
                .Select(c => new { c.Id, c.IdExterne, c.Nom }).ToListAsync(ct);
            var idsComptes = comptes.Select(c => c.Id).ToList();
            var comptesJour = await _db.ReseauComptesJour.AsNoTracking()
                .Where(c => idsComptes.Contains(c.CompteId) && c.Jour >= depuis)
                .OrderBy(c => c.Jour)
                .Select(c => new { c.CompteId, c.Jour, c.Abonnes, c.Publications, c.ReleveLe })
                .ToListAsync(ct);
            var chaine = await _db.ReseauComptesAnalytiqueJour.AsNoTracking()
                .Where(c => idsComptes.Contains(c.CompteId) && c.Jour >= depuis)
                .OrderBy(c => c.Jour)
                .Select(c => new { c.CompteId, c.Jour, c.Vues, c.MinutesRegardees, c.DureeMoyenneVueS, c.AbonnesGagnes, c.AbonnesPerdus, c.VuesTotales, c.ReleveLe })
                .ToListAsync(ct);
            // une ligne qui ne porte que vues_totales (niveau 1) n'est pas une ligne niveau 2
            var chaineN2 = chaine.Where(c => c.Vues is not null || c.MinutesRegardees is not null || c.DureeMoyenneVueS is not null
                || c.AbonnesGagnes is not null || c.AbonnesPerdus is not null).ToList();

            var elements = await _db.ReseauElements.AsNoTracking()
                .Where(e => e.Reseau == reseau && TypesYoutube.Contains(e.Type))
                .Select(e => new { e.Id, e.IdExterne, e.Type, e.Nom, e.Statut, e.Lien, e.VignetteUrl, e.PublieLe, e.CompteId, e.MajLe })
                .ToListAsync(ct);
            var ids = elements.Select(e => e.Id).ToList();
            var releves = await _db.ReseauRelevesJour.AsNoTracking()
                .Where(r => ids.Contains(r.ElementId))
                .OrderBy(r => r.Jour)
                .Select(r => new { r.ElementId, r.Jour, r.Vues, r.Jaime, r.Commentaires, r.Autres, r.ReleveLe })
                .ToListAsync(ct);
            var analytique = await _db.ReseauAnalytiquesJour.AsNoTracking()
                .Where(a => ids.Contains(a.ElementId) && a.Jour >= depuis)
                .OrderBy(a => a.Jour)
                .Select(a => new
                {
                    a.ElementId, a.Jour, a.Vues, a.MinutesRegardees, a.DureeMoyenneVueS, a.PourcentageMoyenVu,
                    a.AbonnesGagnes, a.AbonnesPerdus, a.Jaime, a.Commentaires, a.Partages, a.Sources, a.ReleveLe,
                })
                .ToListAsync(ct);

            DateTime? dernier = null;
            foreach (var d in elements.Select(e => (DateTime?)e.MajLe)
                         .Concat(comptesJour.Select(c => (DateTime?)c.ReleveLe))
                         .Concat(chaine.Select(c => (DateTime?)c.ReleveLe)))
                if (d is { } v && (dernier is null || v > dernier)) dernier = v;

            var parElement = releves.ToLookup(l => l.ElementId);
            var analParElement = analytique.ToLookup(a => a.ElementId);

            return Ok(new
            {
                dernierReleve = dernier is { } dr ? DateTime.SpecifyKind(dr, DateTimeKind.Utc) : (DateTime?)null,
                // vrai dès qu'une ligne niveau 2 existe (Min's a autorisé YouTube Analytics et le collecteur l'a envoyée)
                niveau2 = chaineN2.Count > 0 || analytique.Count > 0,
                comptes = comptes.Select(c => new
                {
                    c.Id,
                    c.IdExterne,
                    c.Nom,
                    jours = comptesJour.Where(j => j.CompteId == c.Id)
                        .Select(j => new
                        {
                            jour = j.Jour.ToString("yyyy-MM-dd"), j.Abonnes, j.Publications,
                            // total des vues de la chaîne à ce relevé (niveau 1, contrôle Omar #7) ; null si pas relevé
                            vuesTotales = chaine.FirstOrDefault(a => a.CompteId == c.Id && a.Jour == j.Jour)?.VuesTotales,
                        }),
                    analytique = chaineN2.Where(j => j.CompteId == c.Id).Select(j => new
                    {
                        jour = j.Jour.ToString("yyyy-MM-dd"), j.Vues, j.MinutesRegardees, j.DureeMoyenneVueS, j.AbonnesGagnes, j.AbonnesPerdus,
                    }),
                }),
                videos = elements
                    .OrderByDescending(e => e.PublieLe ?? DateTime.MinValue)
                    .Select(e =>
                    {
                        var tous = parElement[e.Id].ToList();
                        var recents = tous.Where(l => l.Jour >= depuis).ToList();
                        // la ligne juste avant la fenêtre sert de point de départ aux différences « il y a 30 j »
                        var avant = tous.LastOrDefault(l => l.Jour < depuis);
                        if (avant is not null) recents.Insert(0, avant);
                        var dernierReleve = tous.LastOrDefault();
                        var precedent = tous.Count > 1 ? tous[^2] : null;
                        return new
                        {
                            e.Id,
                            e.IdExterne,
                            e.Type,
                            e.Nom,
                            e.Statut,
                            e.Lien,
                            e.VignetteUrl,
                            publieLe = e.PublieLe is { } pl ? DateTime.SpecifyKind(pl, DateTimeKind.Utc) : (DateTime?)null,
                            jourPublication = e.PublieLe is { } pj
                                ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(pj, DateTimeKind.Utc), paris)).ToString("yyyy-MM-dd")
                                : null,
                            dureeS = DureeS(dernierReleve?.Autres),
                            dernier = dernierReleve is null ? null : new { jour = dernierReleve.Jour.ToString("yyyy-MM-dd"), dernierReleve.Vues, dernierReleve.Jaime, dernierReleve.Commentaires },
                            precedent = precedent is null ? null : new { jour = precedent.Jour.ToString("yyyy-MM-dd"), precedent.Vues, precedent.Jaime, precedent.Commentaires },
                            jours = recents.Select(l => new { jour = l.Jour.ToString("yyyy-MM-dd"), l.Vues, l.Jaime, l.Commentaires }),
                            analytique = analParElement[e.Id].Select(a => new
                            {
                                jour = a.Jour.ToString("yyyy-MM-dd"), a.Vues, a.MinutesRegardees, a.DureeMoyenneVueS, a.PourcentageMoyenVu,
                                a.AbonnesGagnes, a.AbonnesPerdus, a.Jaime, a.Commentaires, a.Partages, sources = Sources(a.Sources),
                            }),
                        };
                    }),
            });
        }

        /// <summary>`duree_s` rangé par le collecteur dans la colonne JSON `Autres` du relevé ; illisible → null.</summary>
        public static int? DureeS(string? autres)
        {
            if (string.IsNullOrWhiteSpace(autres)) return null;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(autres);
                return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("duree_s", out var d)
                    && d.ValueKind == System.Text.Json.JsonValueKind.Number && d.TryGetDouble(out var v)
                    ? (int)Math.Round(v) : null;
            }
            catch (System.Text.Json.JsonException) { return null; }
        }

        /// <summary>Les sources de vues { source : vues } ; une valeur non numérique est sautée, JSON illisible → vide.</summary>
        public static Dictionary<string, long> Sources(string? json)
        {
            var res = new Dictionary<string, long>();
            if (string.IsNullOrWhiteSpace(json)) return res;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) return res;
                foreach (var p in doc.RootElement.EnumerateObject())
                    if (p.Value.ValueKind == System.Text.Json.JsonValueKind.Number && p.Value.TryGetDouble(out var v))
                        res[p.Name] = (long)Math.Round(v);
            }
            catch (System.Text.Json.JsonException) { }
            return res;
        }

        // ================================================================ CALENDRIER DES PUBLICATIONS (lot 3)

        private static object Vue(PublicationPrevue p) => new
        {
            p.Id,
            p.Code,
            p.Reseau,
            p.Format,
            p.Titre,
            prevuLe = p.PrevuLe.ToString("yyyy-MM-ddTHH:mm"),
            p.Statut,
            p.Legende,
            p.LienVisuel,
            p.Responsable,
            p.Notes,
            p.Lien,
            p.IdExterne,
            publieLe = p.PublieLe is { } pl ? DateTime.SpecifyKind(pl, DateTimeKind.Utc) : (DateTime?)null,
        };

        private bool CleCollecteurValide() =>
            CleValide(_configuration[CleConfiguration], Request.Headers[EnTeteCle].ToString());

        /// <summary>Les publications prévues entre `du` et `au` inclus (jours de Paris ; vides = tout).</summary>
        [HttpGet("calendrier")]
        public async Task<IActionResult> Calendrier([FromQuery] DateOnly? du, [FromQuery] DateOnly? au, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var debut = du?.ToDateTime(TimeOnly.MinValue);
            var fin = au?.AddDays(1).ToDateTime(TimeOnly.MinValue);
            var liste = await _db.PublicationsPrevues.AsNoTracking()
                .Where(p => (debut == null || p.PrevuLe >= debut) && (fin == null || p.PrevuLe < fin))
                .OrderBy(p => p.PrevuLe).ThenBy(p => p.Id)
                .ToListAsync(ct);
            return Ok(new { publications = liste.Select(Vue) });
        }

        [HttpPost("calendrier")]
        public async Task<IActionResult> AjouterPublication([FromBody] EntreePublication? e, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var (code, corps) = await AjouterAsync(e, ct);
            return StatusCode(code, corps);
        }

        [HttpPut("calendrier/{id:int}")]
        public async Task<IActionResult> ModifierPublication(int id, [FromBody] EntreePublication? e, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            var p = await _db.PublicationsPrevues.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (p is null) return NotFound(new { message = "Publication introuvable." });
            var (code, corps) = await ModifierAsync(p, e, ct);
            return StatusCode(code, corps);
        }

        /// <summary>Import du calendrier existant (CSV) depuis l'écran. Les « remplaçants » ne sont jamais importés.</summary>
        [HttpPost("calendrier/import")]
        [RequestSizeLimit(2_000_000)]
        public async Task<IActionResult> ImporterCalendrier([FromBody] EntreeImport? e, CancellationToken ct)
        {
            if (!await AutoriseAsync()) return Interdit();
            return await ImporterAsync(e, ct);
        }

        // ---- les portes du collecteur du VPS (clé `Reseaux:CleReleves`, comme les relevés)

        /// <summary>Le VPS ajoute ou met à jour une publication repérée par son `code` (ex. IG-07).</summary>
        [HttpPost("calendrier/collecteur")]
        [AllowAnonymous]
        public async Task<IActionResult> CollecteurPublication([FromBody] EntreePublication? e, CancellationToken ct)
        {
            if (!CleCollecteurValide()) return Unauthorized(new { message = "Clé de relevé refusée." });
            if (string.IsNullOrWhiteSpace(e?.Code)) return BadRequest(new { message = "Le code de la publication est obligatoire." });
            var code = e.Code.Trim();
            var p = await _db.PublicationsPrevues.FirstOrDefaultAsync(x => x.Code == code, ct);
            var (statut, corps) = p is null ? await AjouterAsync(e, ct) : await ModifierAsync(p, e, ct);
            return StatusCode(statut, corps);
        }

        /// <summary>Le VPS signale qu'une publication est en ligne : statut « publie » + lien + id Instagram.</summary>
        [HttpPost("calendrier/collecteur/publie")]
        [AllowAnonymous]
        public async Task<IActionResult> CollecteurPublie([FromBody] EntreePublie? e, CancellationToken ct)
        {
            if (!CleCollecteurValide()) return Unauthorized(new { message = "Clé de relevé refusée." });
            if (e is null || (e.Id is null && string.IsNullOrWhiteSpace(e.Code))) return BadRequest(new { message = "id ou code obligatoire." });
            if (string.IsNullOrWhiteSpace(e.Lien) || !CalendrierPublications.LienValide(e.Lien)) return BadRequest(new { message = "Le lien doit commencer par https://" });
            if (e.IdExterne is { Length: > 100 }) return BadRequest(new { message = "Identifiant trop long." });
            var code = e.Code?.Trim();
            var p = await _db.PublicationsPrevues.FirstOrDefaultAsync(x => e.Id != null ? x.Id == e.Id : x.Code == code, ct);
            if (p is null) return NotFound(new { message = "Publication introuvable." });
            var maintenant = DateTime.UtcNow;
            CalendrierPublications.Appliquer(p, new EntreePublication { Statut = "publie", Lien = e.Lien, IdExterne = e.IdExterne }, maintenant);
            if (e.PublieLe is { } pl) p.PublieLe = pl.Kind == DateTimeKind.Local ? pl.ToUniversalTime() : DateTime.SpecifyKind(pl, DateTimeKind.Utc);
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Calendrier : publication {Id} ({Code}) passée en publié par le collecteur.", p.Id, p.Code);
            return Ok(Vue(p));
        }

        [HttpPost("calendrier/collecteur/import")]
        [AllowAnonymous]
        [RequestSizeLimit(2_000_000)]
        public async Task<IActionResult> CollecteurImport([FromBody] EntreeImport? e, CancellationToken ct)
        {
            if (!CleCollecteurValide()) return Unauthorized(new { message = "Clé de relevé refusée." });
            return await ImporterAsync(e, ct);
        }

        private async Task<(int, object)> AjouterAsync(EntreePublication? e, CancellationToken ct)
        {
            var erreur = CalendrierPublications.Verifier(e, ajout: true);
            if (erreur is not null) return (400, new { message = erreur });
            if (CalendrierPublications.VerifierPublie(e!, null) is { } sansLien) return (400, new { message = sansLien });
            var code = string.IsNullOrWhiteSpace(e!.Code) ? null : e.Code.Trim();
            if (code is not null && await _db.PublicationsPrevues.AnyAsync(x => x.Code == code, ct))
                return (409, new { message = $"Le code {code} existe déjà." });
            var maintenant = DateTime.UtcNow;
            var p = new PublicationPrevue { CreeLe = maintenant };
            CalendrierPublications.Appliquer(p, e, maintenant);
            _db.PublicationsPrevues.Add(p);
            await _db.SaveChangesAsync(ct);
            return (201, Vue(p));
        }

        private async Task<(int, object)> ModifierAsync(PublicationPrevue p, EntreePublication? e, CancellationToken ct)
        {
            var erreur = CalendrierPublications.Verifier(e, ajout: false);
            if (erreur is not null) return (400, new { message = erreur });
            if (e!.Titre is not null && string.IsNullOrWhiteSpace(e.Titre)) return (400, new { message = "Le titre est obligatoire." });
            if (CalendrierPublications.VerifierPublie(e, p) is { } sansLien) return (400, new { message = sansLien });
            var code = string.IsNullOrWhiteSpace(e.Code) ? null : e.Code.Trim();
            if (code is not null && code != p.Code && await _db.PublicationsPrevues.AnyAsync(x => x.Code == code && x.Id != p.Id, ct))
                return (409, new { message = $"Le code {code} existe déjà." });
            CalendrierPublications.Appliquer(p, e, DateTime.UtcNow);
            await _db.SaveChangesAsync(ct);
            return (200, Vue(p));
        }

        /// <summary>Import idempotent : une ligne dont le code existe déjà MET À JOUR la publication (sans toucher à une publication déjà publiée).</summary>
        private async Task<IActionResult> ImporterAsync(EntreeImport? e, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(e?.Csv)) return BadRequest(new { message = "CSV vide." });
            var remarques = new List<string>();
            var annee = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, FuseauParis()).Year;
            var lignes = CalendrierPublications.LireCsv(e.Csv, annee, out var ignorees, remarques);
            int ajoutees = 0, maj = 0;
            var maintenant = DateTime.UtcNow;
            var vus = new HashSet<string>();
            foreach (var l in lignes)
            {
                var code = l.Entree.Code;
                if (code is not null && !vus.Add(code)) { ignorees++; remarques.Add($"Ligne {l.Numero} : code {code} en double, ignorée."); continue; }
                var existante = code is null ? null : await _db.PublicationsPrevues.FirstOrDefaultAsync(x => x.Code == code, ct);
                if (existante is null)
                {
                    var p = new PublicationPrevue { CreeLe = maintenant };
                    CalendrierPublications.Appliquer(p, l.Entree, maintenant);
                    _db.PublicationsPrevues.Add(p);
                    ajoutees++;
                }
                else if (existante.Statut != "publie")
                {
                    CalendrierPublications.Appliquer(existante, l.Entree, maintenant);
                    maj++;
                }
                else { ignorees++; remarques.Add($"Ligne {l.Numero} : {code} déjà publiée, inchangée."); }
            }
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Calendrier importé : {Ajoutees} ajoutée(s), {Maj} mise(s) à jour, {Ignorees} ignorée(s).", ajoutees, maj, ignorees);
            return Ok(new ResultatImport(ajoutees, maj, ignorees, remarques));
        }
    }
}
