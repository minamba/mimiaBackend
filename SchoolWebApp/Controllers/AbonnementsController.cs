using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Domain.Models;
using Microsoft.Extensions.Options;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Domain.Repositories;
using Stripe;
using Swashbuckle.AspNetCore.Annotations;

namespace SchoolWebApp.Api.Controllers
{
    /// <summary>
    /// Grille tarifaire et abonnement du parent authentifié.
    ///
    /// Le catalogue est public — la page de tarifs doit s'afficher avant toute
    /// connexion. Tout le reste est rattaché au parent porteur du jeton : aucune
    /// route ne prend d'identifiant de parent en paramètre.
    /// </summary>
    [ApiController]
    [Route("abonnements")]
    public class AbonnementsController : Controller
    {
        private readonly IAbonnementRepository _abonnements;
        private readonly IChatContexteResolver _resolver;
        private readonly ExemptionFacturation _exemptions;
        private readonly ILogger<AbonnementsController> _logger;

        public AbonnementsController(
            IAbonnementRepository abonnements,
            IChatContexteResolver resolver,
            IOptions<ExemptionFacturation> exemptions,
            ILogger<AbonnementsController> logger)
        {
            _abonnements = abonnements ?? throw new ArgumentNullException(nameof(abonnements));
            _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            _exemptions = exemptions?.Value ?? throw new ArgumentNullException(nameof(exemptions));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>La grille tarifaire. Accessible sans être connecté.</summary>
        [HttpGet("offres")]
        [AllowAnonymous]
        [SwaggerResponse(200, "Les formules et les recharges.")]
        public async Task<IActionResult> Offres(CancellationToken ct,
            [FromServices] ICodesPromoService? codes = null)
        {
            try
            {
                return Ok(new
                {
                    formules = await _abonnements.GetOffresAsync(ct),
                    recharges = await _abonnements.GetOffresRechargeAsync(ct),
                    parrainage = await ParrainagePublicAsync(codes, ct),
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors du chargement de la grille tarifaire.");
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// L'ENCART PARRAINAGE DE /tarifs (Min's, 06/12/2026) : les deux pourcentages réglés dans l'administration, pour que
        /// la page n'affiche jamais un chiffre écrit en dur. Lecture seule. `null` (et l'encart se masque) si le parrainage
        /// est éteint, si l'un des deux pourcentages est à 0, ou si les réglages ne se lisent pas — la grille, elle, reste.
        /// </summary>
        private async Task<object?> ParrainagePublicAsync(ICodesPromoService? codes, CancellationToken ct)
        {
            if (codes is null) return null;
            try
            {
                var reglages = await codes.ReglagesAsync(ct);
                if (reglages.PourcentageParrain <= 0 || reglages.PourcentageFilleul <= 0) return null;
                return new { reglages.PourcentageParrain, reglages.PourcentageFilleul };
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Réglages du parrainage illisibles : encart masqué sur /tarifs.");
                return null;
            }
        }

        /// <summary>Où en est la famille de son quota du mois.</summary>
        [HttpGet("mon-quota")]
        [Authorize]
        [SwaggerResponse(200, "L'état du quota.", typeof(EtatQuota))]
        [SwaggerResponse(204, "Aucun abonnement en cours.")]
        public Task<IActionResult> MonQuota(CancellationToken ct) =>
            Executer(async parentId =>
            {
                var etat = await _abonnements.GetEtatQuotaAsync(parentId, ct);
                return etat is null ? NoContent() : Ok(etat);
            });

        /// <summary>
        /// LE SUIVI DE L'ESSAI POUR LE PARENT — Min's, le 12/12/2026 (oui 6820) : pour chaque enfant, minutes utilisées et
        /// restantes, nombre de cours, date du dernier cours et son DERNIER rapport de séance (travaillé / à revoir). Sert le
        /// bandeau « Vos enfants » (carte « Le 1er cours de… », « Essai terminé »). LECTURE SEULE. Contrat de Minamba :
        /// `cerveau/revues/2026-12-12-prospects-clients/CONTRAT-JSON-bandeau-essai.md`. `afficherEssai10` : réglage
        /// `Essai:AfficherEssai10`, ÉTEINT par défaut (oui de Min's attendu, action 2).
        /// </summary>
        [HttpGet("essai/suivi")]
        [Authorize]
        [SwaggerResponse(200, "Le suivi de l'essai.", typeof(SuiviEssai))]
        [SwaggerResponse(204, "Pas en essai (ou aucun abonnement en cours).")]
        public Task<IActionResult> SuiviEssai(
            [FromServices] ISuiviEssaiRepository suivi, [FromServices] IModeleMailRepository modeles,
            [FromServices] IConfiguration configuration, CancellationToken ct) =>
            Executer(async parentId =>
            {
                var etat = await _abonnements.GetEtatQuotaAsync(parentId, ct);
                if (etat is not { EstEssai: true }) return NoContent();

                var cours = await suivi.GetCoursEnfantsAsync(parentId, ct);
                var heure = await suivi.GetHeurePremierCoursAsync(parentId, ct);

                // `rappelActif` (contrôle d'Ismail S2/F2) : faux tant que le modèle RAPPEL_1ER_COURS est éteint ; l'écran
                // masque alors le choix de l'heure (« nous vous enverrons un rappel » serait une promesse fausse).
                var rappelActif = await PremierCoursEssaiService.RappelActifAsync(modeles, ct);
                return Ok(PremierCoursEssai.Suivi(etat, cours, heure, configuration.GetValue("Essai:AfficherEssai10", false), rappelActif));
            });

        public sealed record CorpsHeurePremierCours(DateTime? Heure);

        /// <summary>
        /// L'HEURE CHOISIE POUR LE 1ER COURS (12/12/2026, point c de l'écran) : entre 8 h et 21 h (Paris), à venir, à moins de
        /// 48 h. Modifiable tant que le rappel n'est pas parti. Rien n'est écrit sur le parent ni l'enfant : l'heure vit dans
        /// le journal des envois automatiques (code RAPPEL_1ER_COURS). Le courriel de rappel a son propre interrupteur.
        /// </summary>
        [HttpPost("essai/heure-premier-cours")]
        [HttpPut("essai/heure-premier-cours")]
        [Authorize]
        [SwaggerResponse(204, "L'heure enregistrée.")]
        [SwaggerResponse(400, "Heure refusée (hors 8 h – 21 h, passée, ou trop lointaine).")]
        [SwaggerResponse(409, "Pas en essai, ou rappel déjà parti / annulé.")]
        public Task<IActionResult> HeurePremierCours(
            [FromBody] CorpsHeurePremierCours corps, [FromServices] ISuiviEssaiRepository suivi, CancellationToken ct) =>
            Executer(async parentId =>
            {
                if (corps?.Heure is not { } brute) return BadRequest(new { message = "Choisissez une heure." });

                var heureUtc = brute.Kind == DateTimeKind.Local ? brute.ToUniversalTime() : DateTime.SpecifyKind(brute, DateTimeKind.Utc);
                var maintenant = DateTime.UtcNow;
                var refus = PremierCoursEssai.RefusHeure(heureUtc, HeureFrance.Locale(heureUtc), maintenant);
                if (refus is not null) return BadRequest(new { message = refus });

                var etat = await _abonnements.GetEtatQuotaAsync(parentId, ct);
                if (etat is not { EstEssai: true }) return Conflict(new { message = "Le choix de l’heure concerne l’essai gratuit." });

                if (!await suivi.EnregistrerHeurePremierCoursAsync(parentId, heureUtc, maintenant, ct))
                {
                    return Conflict(new { message = "Le rappel du 1er cours est déjà passé." });
                }

                return NoContent();
            });

        /// <summary>
        /// Combien d'enfants ce compte peut encore enregistrer.
        ///
        /// Une route à part de `mon-quota` : la liste des enfants doit pouvoir
        /// la consulter sans avoir besoin de tout l'état du forfait, et elle
        /// répond même quand aucun abonnement n'existe.
        /// </summary>
        [HttpGet("capacite-enfants")]
        [Authorize]
        [SwaggerResponse(200, "La capacité restante.", typeof(CapaciteEnfants))]
        public Task<IActionResult> CapaciteEnfants(CancellationToken ct) =>
            Executer(async parentId => Ok(await _abonnements.CapaciteAsync(parentId, ct)));

        /// <summary>
        /// Souscrit une formule.
        ///
        /// DEUX SORTIES POSSIBLES, ET LE FRONT DOIT LES DISTINGUER.
        ///
        /// Le cas courant renvoie `{ urlPaiement }` : la formule se paie, et
        /// le navigateur doit aller à cette adresse. AUCUN abonnement n'est
        /// ouvert à ce moment-là — c'est le webhook qui le fera quand Stripe
        /// confirmera l'encaissement.
        ///
        /// Le cas gratuit renvoie l'état du quota, comme avant : l'essai et
        /// les comptes de l'exploitant n'ont pas de caisse à passer.
        /// </summary>
        [HttpPost("souscrire")]
        [Authorize]
        [SwaggerResponse(200, "L'abonnement ouvert (formule gratuite), ou l'adresse de paiement.")]
        [SwaggerResponse(404, "Formule inconnue.")]
        [SwaggerResponse(503, "Formule payante alors que Stripe n'est pas configuré.")]
        public Task<IActionResult> Souscrire(
            [FromQuery] string offre,
            [FromQuery] string periodicite,
            [FromServices] ICaisseStripeService caisse,
            [FromServices] IOptions<OptionsStripe> stripe,
            [FromServices] SchoolWebApp.Api.Services.Publicite.IConversionsMetaService conversions,
            [FromServices] ITelegramService telegram,
            [FromServices] ICodesPromoService codes,
            CancellationToken ct,
            [FromQuery] string? code = null) =>
            Executer(async parentId =>
            {
                if (string.IsNullOrWhiteSpace(offre)) return BadRequest(new { message = "Formule absente." });

                // Le rythme de facturation est EXIGÉ, pas déduit : un défaut
                // silencieux ferait souscrire au mois un parent qui croyait
                // prendre l'année, et il ne s'en apercevrait qu'au prélèvement.
                if (!PeriodiciteAbonnement.EstValide(periodicite))
                {
                    return BadRequest(new { message = "Rythme de facturation absent ou invalide (Mensuel ou Annuel)." });
                }

                var formule = (await _abonnements.GetOffresAsync(ct)).FirstOrDefault(
                    o => string.Equals(o.Code, offre, StringComparison.OrdinalIgnoreCase));

                if (formule is null) return NotFound(new { message = "Formule inconnue." });

                // QUI PASSE À LA CAISSE, ET QUI NON.
                //
                // L'essai est gratuit : lui présenter une page de carte
                // bancaire arrêterait net l'inscription qu'il est censé
                // faciliter. Les comptes de l'exploitant sont exemptés pour la
                // même raison pratique — c'est avec eux qu'on teste, et chaque
                // essai deviendrait un paiement à rembourser.
                //
                // Le court-circuit est ICI et non dans un log : jusqu'à
                // présent la règle était constatée sans être appliquée, ce qui
                // aurait envoyé nos propres comptes devant la caisse.
                var gratuite = formule.EstEssai || !await DoitPayerAsync();

                if (gratuite)
                {
                    _logger.LogInformation(
                        "Souscription {Offre} sans passer par la caisse ({Motif}).",
                        offre, formule.EstEssai ? "essai gratuit" : "compte exempte");

                    var direct = await _abonnements.SouscrireAsync(parentId, offre, periodicite, null, ct);

                    // PUBLICITÉ (01/12/2026) : l'essai pris depuis la page des tarifs compte comme celui de « Commencer
                    // gratuitement » (jamais un compte exempté, qui n'est pas un essai).
                    if (formule.EstEssai && EssaiToutJusteOuvert(direct)) await conversions.EssaiOuvertAsync(parentId, ct);
                    return direct is null ? NotFound(new { message = "Formule inconnue." }) : Ok(direct);
                }

                if (!stripe.Value.EstConfigure)
                {
                    _logger.LogError(
                        "Souscription payante {Offre} demandee alors qu'aucune cle Stripe n'est configuree.",
                        offre);

                    return StatusCode(503, new
                    {
                        message = "Le paiement n'est pas disponible pour le moment.",
                    });
                }

                // DÉJÀ UN ABONNEMENT STRIPE ? ON LE MODIFIE, ON N'EN OUVRE PAS
                // UN SECOND.
                //
                // Rouvrir une caisse créait un deuxième abonnement chez Stripe
                // pendant que l'ancien continuait de courir : deux
                // prélèvements par mois, invisibles depuis l'application, qui
                // ne montre jamais que l'abonnement courant. Le parent l'aurait
                // découvert sur son relevé bancaire.
                //
                // Le changement est immédiat et ne demande aucune carte : elle
                // est déjà enregistrée chez Stripe.
                // LE CODE PROMO OU DE PARRAINAGE (05/12/2026) : vérifié AVANT tout geste chez Stripe. Refusé, rien ne
                // bouge et l'écran dit pourquoi sous le champ.
                CodeAccepte? accepte = null;
                var enCours = !string.IsNullOrWhiteSpace(await _abonnements.AbonnementStripeCourantAsync(parentId, ct));
                if (!string.IsNullOrWhiteSpace(code))
                {
                    var verifie = await codes.VerifierAsync(parentId, code, formule.Code, enCours, ct);
                    if (verifie.Accepte is null) return BadRequest(new { message = verifie.Erreur, champ = "code" });
                    accepte = verifie.Accepte;
                }

                // LA DIFFÉRENCE EST PRÉLEVÉE TOUT DE SUITE (07/12/2026) : une carte refusée fait refuser le
                // changement par Stripe. Rien n'a bougé, ni chez Stripe ni en base ; le parent le lit à l'écran.
                EtatQuota? change;
                try
                {
                    change = await caisse.ChangerDeFormuleAsync(parentId, offre, periodicite, ct);
                }
                catch (StripeException ex) when (ex.StripeError?.Type == "card_error"
                                                 || ex.HttpStatusCode == System.Net.HttpStatusCode.PaymentRequired)
                {
                    _logger.LogWarning(
                        "Changement de formule refuse par Stripe pour le parent {ParentId} ({Offre}) : {Code}",
                        parentId, offre, ex.StripeError?.Code ?? ex.StripeError?.DeclineCode);
                    return StatusCode(402, new
                    {
                        message = "Le paiement de la différence a été refusé par votre banque : votre formule n’a pas changé. "
                                  + "Mettez à jour votre carte dans « Mon forfait », puis réessayez.",
                    });
                }

                if (change is not null)
                {
                    // Un code tapé en changeant de formule : posé sur l'abonnement, pour sa prochaine facture.
                    if (accepte is not null)
                    {
                        var pose = await codes.AppliquerAuAbonnementEnCoursAsync(parentId, accepte.Code, ct);
                        if (pose.Accepte is null)
                        {
                            _logger.LogWarning("Formule changee mais code {Code} non pose : {Erreur}", accepte.Code, pose.Erreur);
                        }
                    }

                    // ALERTE ICI ET PAS DANS LE WEBHOOK. Un changement de
                    // formule ne repasse pas par la caisse — la carte est déjà
                    // chez Stripe, l'abonnement est modifié sur place. Aucun
                    // `checkout.session.completed` n'arrivera, et l'attendre
                    // laisserait ce cas sans alerte.
                    await telegram.NotifierAbonnementAsync(
                        await _resolver.ResoudreParentAsync(),
                        change.OffreLibelle ?? offre, change.Periodicite, changement: true);

                    return Ok(change);
                }

                var ouverture = await caisse.OuvrirAsync(parentId, offre, periodicite, ct, accepte);

                // Null = tarif absent chez Stripe, donc catalogue non
                // synchronisé. C'est notre défaut, pas celui du parent : il
                // reçoit un message neutre, la cause est dans les logs.
                return ouverture is null
                    ? StatusCode(503, new { message = "Cette formule n'est pas disponible à la vente." })
                    : Ok(new { urlPaiement = ouverture.Url });
            });

        /// <summary>
        /// VÉRIFIE UN CODE SANS RIEN POSER (05/12/2026) : la page des tarifs et « Mon forfait » montrent tout de suite
        /// « -10 % sur une facture », ou pourquoi le code est refusé. `offre` : la formule visée ; absente, celle en cours.
        /// </summary>
        [HttpGet("code")]
        [Authorize]
        public Task<IActionResult> VerifierCode(
            [FromQuery] string? valeur, [FromQuery] string? offre,
            [FromServices] ICodesPromoService codes, CancellationToken ct) =>
            Executer(async parentId =>
            {
                var enCours = !string.IsNullOrWhiteSpace(await _abonnements.AbonnementStripeCourantAsync(parentId, ct));
                // Sans formule visée : celle en cours pour un abonné ; sinon aucune encore (vérifiée à la souscription).
                var formule = !string.IsNullOrWhiteSpace(offre)
                    ? offre
                    : enCours ? (await _abonnements.GetEtatQuotaAsync(parentId, ct))?.OffreCode : null;

                // Depuis la page des tarifs avec un abonnement en cours, la formule visée remplace l'actuelle : c'est un
                // changement, le code se posera sur l'abonnement existant.
                var verifie = await codes.VerifierAsync(parentId, valeur, formule, enCours, ct);
                return verifie.Accepte is { } a
                    ? Ok(new
                    {
                        code = a.Code, type = a.Type, pourcentage = a.Pourcentage, libelle = a.Libelle,
                        // De quoi barrer les prix des cartes (05/12/2026) : la durée et les formules visées (vide = toutes).
                        duree = a.Duree, dureeMois = a.DureeMois, formules = a.FormulesVisees,
                    })
                    : BadRequest(new { message = verifie.Erreur });
            });

        /// <summary>« Mon forfait » : pose un code promo sur l'abonnement payant en cours (sa prochaine facture).</summary>
        [HttpPost("code")]
        [Authorize]
        public Task<IActionResult> AppliquerCode(
            [FromQuery] string? valeur, [FromServices] ICodesPromoService codes, CancellationToken ct) =>
            Executer(async parentId =>
            {
                var resultat = await codes.AppliquerAuAbonnementEnCoursAsync(parentId, valeur, ct);
                return resultat.Accepte is { } a
                    ? Ok(new
                    {
                        code = a.Code, type = a.Type, pourcentage = a.Pourcentage, libelle = a.Libelle,
                        // De quoi barrer les prix des cartes (05/12/2026) : la durée et les formules visées (vide = toutes).
                        duree = a.Duree, dureeMois = a.DureeMois, formules = a.FormulesVisees,
                    })
                    : BadRequest(new { message = resultat.Erreur });
            });

        /// <summary>Le parrainage du parent connecté : son code, ses filleuls, ce qui l'attend.</summary>
        [HttpGet("parrainage")]
        [Authorize]
        public async Task<IActionResult> Parrainage(
            [FromServices] ICodesPromoService codes, [FromServices] ICurrentUserAccessor utilisateur, CancellationToken ct)
        {
            try
            {
                var parent = await _resolver.ResoudreParentAsync();
                // « Voir comme le parent » : l'admin voit le code s'il existe, sans le créer au nom du parent.
                return Ok(await codes.EtatPourParentAsync(parent, creerLeCode: !utilisateur.VueAdmin, ct));
            }
            catch (UnauthorizedAccessException)
            {
                return Unauthorized();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur sur la lecture du parrainage.");
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }

        /// <summary>
        /// Rattrape un paiement dont le webhook n'est pas arrivé.
        ///
        /// Appelée par la page de retour, après le paiement. Le webhook reste
        /// le chemin principal — celui-ci n'existe que parce qu'un webhook peut
        /// se perdre, et qu'un parent qui a payé sans rien recevoir n'a aucun
        /// moyen de s'en sortir seul.
        ///
        /// Sans effet quand tout s'est bien passé : l'abonnement est déjà
        /// enregistré, la route rend simplement l'état courant.
        /// </summary>
        [HttpPost("rattraper")]
        [Authorize]
        [SwaggerResponse(200, "L'état du forfait, rattrapé ou non.", typeof(EtatQuota))]
        [SwaggerResponse(204, "Aucun abonnement : il n'y avait rien à rattraper.")]
        public Task<IActionResult> Rattraper(
            [FromServices] ICaisseStripeService caisse, CancellationToken ct) =>
            Executer(async parentId =>
            {
                var rattrape = await caisse.RattraperAsync(parentId, ct);

                // Rien à rattraper n'est pas une erreur : c'est le cas normal
                // quand le webhook a fait son travail. On rend alors l'état
                // courant, que l'écran affichera de toute façon.
                var etat = rattrape ?? await _abonnements.GetEtatQuotaAsync(parentId, ct);

                return etat is null ? NoContent() : Ok(etat);
            });

        /// <summary>
        /// Ouvre l'essai gratuit, sans passer par la page des tarifs.
        ///
        /// C'est ce que « Commencer gratuitement » doit faire : le visiteur a
        /// cliqué sur une promesse de gratuité, l'envoyer choisir une formule
        /// après s'être inscrit lui demande de re-décider quelque chose qu'il
        /// avait déjà décidé — et la page des tarifs, à ce moment-là, ressemble
        /// à un péage.
        ///
        /// Sans danger pour un compte existant : le dépôt refuse d'ouvrir un
        /// second essai et rend l'état courant tel quel.
        /// </summary>
        [HttpPost("essai")]
        [Authorize]
        [SwaggerResponse(200, "L'essai ouvert, ou l'abonnement déjà en place.", typeof(EtatQuota))]
        [SwaggerResponse(404, "Aucune offre d'essai active.")]
        public Task<IActionResult> Essai(
            [FromServices] SchoolWebApp.Api.Services.Publicite.IConversionsMetaService conversions, CancellationToken ct) =>
            Executer(async parentId =>
            {
                var etat = await _abonnements.OuvrirEssaiAsync(parentId, ct);

                // PUBLICITÉ (01/12/2026) : l'essai vient VRAIMENT de s'ouvrir (la route rend aussi l'état d'un compte
                // déjà abonné) — StartTrial, si le parent avait accepté la publicité. Jamais bloquant.
                if (EssaiToutJusteOuvert(etat)) await conversions.EssaiOuvertAsync(parentId, ct);

                return etat is null
                    ? NotFound(new { message = "Aucune offre d'essai disponible." })
                    : Ok(etat);
            });

        /// <summary>Un essai qui commence à l'instant (et non un abonnement existant rendu tel quel).</summary>
        private static bool EssaiToutJusteOuvert(EtatQuota? etat) =>
            etat is { EstEssai: true }
            && DateTime.UtcNow - DateTime.SpecifyKind(etat.PeriodeDebut, DateTimeKind.Utc) < ConversionsMeta.EssaiRecent;

        /// <summary>
        /// Annule une descente de gamme programmée.
        ///
        /// Le pendant de « je change d'avis » : tant que la bascule n'a pas eu
        /// lieu, le parent doit pouvoir revenir dessus — sinon la seule façon
        /// de rester sur sa formule serait de la reprendre après coup, en
        /// repassant par la caisse.
        /// </summary>
        [HttpPost("annuler-changement")]
        [Authorize]
        [SwaggerResponse(200, "Le forfait, changement annulé.", typeof(EtatQuota))]
        [SwaggerResponse(404, "Aucun abonnement en cours.")]
        public Task<IActionResult> AnnulerChangement(
            [FromServices] ICaisseStripeService caisse, CancellationToken ct) =>
            Executer(async parentId =>
            {
                var etat = await caisse.AnnulerLeChangementAsync(parentId, ct);

                return etat is null
                    ? NotFound(new { message = "Aucun abonnement en cours." })
                    : Ok(etat);
            });

        /// <summary>
        /// Ouvre le portail de facturation Stripe : changer de carte, lire ses
        /// factures, résilier.
        ///
        /// Trois écrans que Stripe fournit déjà, traduits et à jour. Les
        /// réécrire nous obligerait à manipuler des moyens de paiement.
        /// </summary>
        [HttpGet("prochaine-facture")]
        [Authorize]
        [SwaggerResponse(200, "Le montant du prochain prélèvement et ses lignes.")]
        [SwaggerResponse(204, "Aucun prélèvement prévu (essai, offert, résilié) ou Stripe indisponible.")]
        public Task<IActionResult> ProchaineFacture(
            [FromServices] ICaisseStripeService caisse, CancellationToken ct) =>
            Executer(async parentId =>
            {
                // UN APERÇU, JAMAIS UN BLOCAGE : Stripe muet ou abonnement sans prochaine facture (résilié), le
                // forfait s'affiche sans le montant plutôt qu'avec une erreur.
                try
                {
                    var facture = await caisse.ProchaineFactureAsync(parentId, ct);
                    return facture is null ? NoContent() : Ok(facture);
                }
                catch (StripeException ex)
                {
                    _logger.LogInformation(
                        "Prochaine facture indisponible pour le parent {ParentId} : {Code}", parentId, ex.StripeError?.Code);
                    return NoContent();
                }
            });

        [HttpPost("portail")]
        [Authorize]
        [SwaggerResponse(200, "L'adresse du portail.")]
        [SwaggerResponse(404, "Ce compte n'a jamais rien payé : il n'a pas de portail.")]
        public Task<IActionResult> Portail(
            [FromServices] ICaisseStripeService caisse,
            [FromServices] IOptions<OptionsStripe> stripe,
            CancellationToken ct) =>
            Executer(async parentId =>
            {
                if (!stripe.Value.EstConfigure)
                {
                    return StatusCode(503, new { message = "Le paiement n'est pas disponible." });
                }

                var ouverture = await caisse.OuvrirPortailAsync(parentId, ct);

                return ouverture is null
                    ? NotFound(new { message = "Aucune facturation sur ce compte." })
                    : Ok(new { urlPortail = ouverture.Url });
            });

        /// <summary>
        /// Met l'abonnement en pause pour un mois. Une fois par année glissante.
        /// </summary>
        /// <summary>Une part choisie par le parent : l'enfant et ses minutes.</summary>
        public record PartEnfant(int EleveId, int Minutes);

        /// <summary>Le choix du parent. `Parts` absent ou vide : retour à la répartition par défaut.</summary>
        public record DemandeRepartition(List<PartEnfant>? Parts);

        /// <summary>
        /// LE PARENT RÉPARTIT LES HEURES DU FORFAIT ENTRE SES ENFANTS (Camara, 07/12/2026) : tout sur un seul, plus
        /// pour l'un que pour l'autre, ou retour aux parts égales. Rend le forfait recalculé.
        /// </summary>
        [HttpPut("repartition")]
        [Authorize]
        [SwaggerResponse(200, "Le forfait avec les nouvelles parts.", typeof(EtatQuota))]
        [SwaggerResponse(400, "Un enfant hors du compte, une part négative, ou rien à répartir.")]
        public Task<IActionResult> Repartir(
            [FromBody] DemandeRepartition demande, [FromServices] ICurrentUserAccessor utilisateur, CancellationToken ct) =>
            Executer(async parentId =>
            {
                // LE PARENT SEUL : le jeton d'un enfant porte le « sub » de son parent ; sans ce test, un enfant
                // pourrait prendre pour lui les heures de ses frères et sœurs.
                if (utilisateur.EleveId is not null) return StatusCode(StatusCodes.Status403Forbidden);

                var parts = demande?.Parts is { Count: > 0 } liste
                    ? liste.GroupBy(p => p.EleveId).ToDictionary(g => g.Key, g => g.Last().Minutes)
                    : null;

                if (!await _abonnements.RepartirLesHeuresAsync(parentId, parts, ct))
                    return BadRequest(new { message = "Cette répartition n'est pas possible. Rechargez la page et réessayez." });

                var etat = await _abonnements.GetEtatQuotaAsync(parentId, ct);
                return etat is null ? NoContent() : Ok(etat);
            });

        [HttpPost("pause")]
        [Authorize]
        [SwaggerResponse(200, "L'abonnement mis en pause.", typeof(EtatQuota))]
        [SwaggerResponse(409, "Pause indisponible : déjà utilisée cette année, ou offre d'essai.")]
        public Task<IActionResult> Pause(CancellationToken ct) =>
            Executer(async parentId =>
            {
                var etat = await _abonnements.MettreEnPauseAsync(parentId, ct);

                return etat is null
                    ? Conflict(new
                    {
                        message = "La pause n'est pas disponible : elle a déjà été utilisée cette année, "
                                  + "ou votre formule ne le permet pas.",
                    })
                    : Ok(etat);
            });

        /// <summary>
        /// Résilie l'abonnement, sans motif et sans frais.
        ///
        /// Cette route existe parce que l'article L215-1-1 du Code de la
        /// consommation impose, pour un contrat conclu en ligne, une
        /// résiliation en ligne aussi simple que la souscription. Une adresse
        /// e-mail à laquelle écrire ne suffit pas.
        ///
        /// L'accès n'est pas coupé : il court jusqu'à la fin de la période
        /// déjà réglée.
        /// </summary>
        [HttpPost("resilier")]
        [Authorize]
        [SwaggerResponse(200, "La résiliation est enregistrée.", typeof(EtatQuota))]
        [SwaggerResponse(409, "Aucun abonnement à résilier.")]
        public Task<IActionResult> Resilier(
            [FromServices] ICaisseStripeService caisse,
            [FromServices] ITelegramService telegram,
            CancellationToken ct) =>
            Executer(async parentId =>
            {
                var etat = await _abonnements.ResilierAsync(parentId, ct);

                if (etat is null)
                {
                    return Conflict(new
                    {
                        message = "Aucun abonnement en cours à résilier.",
                    });
                }

                // ALERTE AVANT MÊME LA COUPURE CHEZ STRIPE, et c'est voulu :
                // la décision du parent est prise, c'est elle qu'on veut
                // connaître. Si l'appel à Stripe échouait juste après, on
                // voudrait d'autant plus l'avoir su.
                await telegram.NotifierResiliationAsync(
                    await _resolver.ResoudreParentAsync(),
                    etat.OffreLibelle, etat.PeriodeFin);

                // ET CHEZ STRIPE, SANS QUOI LE PRÉLÈVEMENT CONTINUE.
                //
                // La ligne ci-dessus n'arrête que l'accès, à la fin de la
                // période. Sans celle-ci, la carte serait débitée tous les mois
                // pour un abonnement que le parent a résilié et dont il n'a
                // plus rien. Après l'enregistrement local et non avant : si
                // Stripe est injoignable, la résiliation reste acquise pour le
                // parent, et c'est un log d'erreur qui appelle la reprise à la
                // main.
                await caisse.ArreterLaReconductionAsync(parentId, ct);

                _logger.LogInformation(
                    "Résiliation demandée par le parent {ParentId}, effet au {Fin:yyyy-MM-dd}.",
                    parentId, etat.FinPrevue);

                return Ok(etat);
            });

        /// <summary>
        /// Revient sur une résiliation tant que la période court encore.
        ///
        /// Sans ce chemin, un parent qui se ravise devrait résilier puis
        /// re-souscrire — donc repayer une période déjà réglée.
        /// </summary>
        [HttpPost("annuler-resiliation")]
        [Authorize]
        [SwaggerResponse(200, "La résiliation est annulée.", typeof(EtatQuota))]
        [SwaggerResponse(409, "Trop tard : l'abonnement est déjà clos.")]
        public Task<IActionResult> AnnulerResiliation(
            [FromServices] ICaisseStripeService caisse, CancellationToken ct) =>
            Executer(async parentId =>
            {
                var etat = await _abonnements.AnnulerResiliationAsync(parentId, ct);

                // Symétrique de la résiliation : sans ça, l'accès reprendrait
                // chez nous pendant que Stripe cesserait de facturer à
                // l'échéance — un abonnement gratuit à vie, créé par un simple
                // aller-retour sur un bouton.
                if (etat is not null) await caisse.ReprendreLaReconductionAsync(parentId, ct);

                return etat is null
                    ? Conflict(new
                    {
                        message = "L'abonnement est déjà clos : souscrivez à nouveau pour reprendre les cours.",
                    })
                    : Ok(etat);
            });

        [HttpPost("reprendre")]
        [Authorize]
        [SwaggerResponse(200, "L'abonnement repris.", typeof(EtatQuota))]
        public Task<IActionResult> Reprendre(CancellationToken ct) =>
            Executer(async parentId =>
            {
                var etat = await _abonnements.ReprendreAsync(parentId, ct);
                return etat is null ? NoContent() : Ok(etat);
            });

        /// <summary>
        /// Ajoute un pack d'heures sur la période en cours.
        /// Comme la souscription, le paiement n'est pas encore branché.
        /// </summary>
        [HttpPost("recharger")]
        [Authorize]
        [SwaggerResponse(200, "Le quota rechargé.", typeof(EtatQuota))]
        [SwaggerResponse(404, "Pack inconnu, ou aucun abonnement en cours.")]
        [SwaggerResponse(409, "L'essai gratuit ne permet pas d'acheter des heures.")]
        public Task<IActionResult> Recharger(
            [FromQuery] string pack,
            [FromServices] ICaisseStripeService caisse,
            [FromServices] IOptions<OptionsStripe> stripe,
            CancellationToken ct) =>
            Executer(async parentId =>
            {
                if (string.IsNullOrWhiteSpace(pack)) return BadRequest(new { message = "Pack absent." });

                // Le refus de l'essai est distingué AVANT l'appel, pour qu'il
                // porte son vrai motif. Le dépôt rend `null` dans les trois cas
                // — pack inconnu, aucun abonnement, essai — et répondre « Pack
                // inconnu » à un parent en essai l'enverrait chercher une faute
                // de frappe là où il n'y en a pas.
                var courant = await _abonnements.GetEtatQuotaAsync(parentId, ct);

                if (courant?.EstEssai == true)
                {
                    return Conflict(new
                    {
                        message = "L'essai gratuit ne permet pas d'acheter des heures. "
                                  + "Choisissez une formule pour en ajouter.",
                    });
                }

                // LE PAIEMENT D'ABORD, LES HEURES ENSUITE.
                //
                // Cette route créditait directement : n'importe quel parent
                // abonné pouvait s'offrir autant de packs qu'il voulait, en
                // cliquant. C'était la principale source de revenu variable, et
                // elle était ouverte.
                //
                // Elle rend maintenant une URL de paiement, comme la
                // souscription. Les heures sont créditées par le webhook, après
                // encaissement, et à cet endroit-là seulement.
                if (await DoitPayerAsync())
                {
                    if (!stripe.Value.EstConfigure)
                    {
                        _logger.LogError("Recharge demandee sans configuration Stripe.");
                        return StatusCode(503, new
                        {
                            message = "Le paiement est momentanément indisponible. Réessayez plus tard.",
                        });
                    }

                    var ouverture = await caisse.OuvrirRechargeAsync(parentId, pack, ct);

                    return ouverture is null
                        ? NotFound(new { message = "Pack inconnu." })
                        : Ok(new { urlPaiement = ouverture.Url });
                }

                // Compte exempté : on crédite sans passer par la caisse, comme
                // pour la souscription. Aucune session Stripe, donc aucune
                // trace de paiement — c'est exactement ce que la colonne
                // `stripe_session_id` laisse à nul.
                var etat = await _abonnements.RechargerAsync(parentId, pack, ct);
                return etat is null ? NotFound(new { message = "Pack inconnu." }) : Ok(etat);
            });

        /// <summary>
        /// L'encart « Fiches de révision » de « Mon forfait » (16/10/2026) : la
        /// réserve de la famille, les fiches du mois de chaque enfant, les
        /// packs en vente. Séparé des heures, comme à l'écran.
        /// </summary>
        [HttpGet("fiches")]
        [Authorize]
        [SwaggerResponse(200, "Réserve, fiches du mois par enfant, packs.")]
        public Task<IActionResult> Fiches(
            [FromServices] SchoolWebApp.Api.Services.MesFiches.QuotaFichesService quota,
            [FromServices] ICreditsFichesRepository fiches,
            [FromServices] AccesForfaitService acces,
            CancellationToken ct) =>
            Executer(async parentId =>
            {
                var (credits, maximum, remiseLe, enfants) = await quota.LireFamilleAsync(parentId, ct);
                var porte = await acces.LireAsync(parentId, ct);
                var packs = (await fiches.GetOffresAsync(ct))
                    .Select(p => new { p.Code, p.Libelle, p.Fiches, p.PrixCentimes })
                    .ToList();

                return Ok(new
                {
                    // Sans vrai forfait, l'encadré le dit au lieu de vendre des
                    // crédits qui ne serviraient à rien (16/10/2026).
                    forfait = porte.Ouvert,
                    motif = porte.Motif,
                    credits,
                    maximum,
                    remiseLe,
                    enfants = enfants.Select(e => new { e.Id, e.Prenom, e.Utilisees }),
                    packs,
                });
            });

        /// <summary>
        /// Achète un pack de fiches de révision pour la famille (15/10/2026).
        ///
        /// Même chemin que les heures : une URL de paiement, et le crédit par
        /// le webhook seulement. Réservé au parent — cette route n'a pas
        /// `AutoriseEleve`, l'enfant reçoit un 403 du filtre global.
        ///
        /// L'essai n'est PAS refusé, à la différence des heures : les crédits
        /// tiennent à la famille et n'expirent pas, rien ne se perd à la fin
        /// de l'essai.
        /// </summary>
        [HttpPost("fiches")]
        [Authorize]
        [SwaggerResponse(200, "L'URL de paiement, ou le nouveau solde pour un compte exempté.")]
        [SwaggerResponse(404, "Pack inconnu.")]
        public Task<IActionResult> AcheterFiches(
            [FromQuery] string pack,
            [FromQuery] string? retour,
            [FromServices] ICaisseStripeService caisse,
            [FromServices] ICreditsFichesRepository fiches,
            [FromServices] AccesForfaitService acces,
            [FromServices] IOptions<OptionsStripe> stripe,
            CancellationToken ct) =>
            Executer(async parentId =>
            {
                if (string.IsNullOrWhiteSpace(pack)) return BadRequest(new { message = "Pack absent." });

                // PAS DE CRÉDITS SANS FORFAIT (16/10/2026) : les fiches sont
                // fermées en essai, en pause ou sans abonnement — on ne vend pas
                // ce qui ne pourrait pas servir.
                if (!(await acces.LireAsync(parentId, ct)).Ouvert)
                {
                    return Conflict(new
                    {
                        message = "Les fiches de révision sont réservées aux familles abonnées. "
                                  + "Choisissez une formule pour acheter des crédits.",
                    });
                }

                if (await DoitPayerAsync())
                {
                    if (!stripe.Value.EstConfigure)
                    {
                        _logger.LogError("Achat de fiches demande sans configuration Stripe.");
                        return StatusCode(503, new
                        {
                            message = "Le paiement est momentanément indisponible. Réessayez plus tard.",
                        });
                    }

                    var ouverture = await caisse.OuvrirAchatFichesAsync(parentId, pack, ct, NaturesCours.Fiches, retour);

                    return ouverture is not null
                        ? Ok(new { urlPaiement = ouverture.Url })
                        : await RefusPackAsync(fiches, pack, ct);
                }

                var solde = await fiches.CrediterAsync(parentId, pack, null, null, ct);
                return solde is null ? NotFound(new { message = "Pack inconnu." }) : Ok(new { credits = solde });
            });

        /// <summary>
        /// L'encart « Podcasts » de « Mon forfait » (15/11/2026) : la même chose que les fiches, compteur à part — la
        /// réserve de crédits de podcasts de la famille, les podcasts du mois de chaque enfant, les packs en vente.
        /// </summary>
        [HttpGet("podcasts")]
        [Authorize]
        [SwaggerResponse(200, "Réserve, podcasts du mois par enfant, packs.")]
        public Task<IActionResult> Podcasts(
            [FromServices] SchoolWebApp.Api.Services.MesFiches.QuotaFichesService quota,
            [FromServices] ICreditsFichesRepository credits,
            [FromServices] AccesForfaitService acces,
            CancellationToken ct) =>
            Executer(async parentId =>
            {
                // Toute la portée ne voit plus que les podcasts (même contexte que le quota).
                credits.Nature = NaturesCours.Podcasts;

                var (solde, maximum, remiseLe, enfants) = await quota.LireFamilleAsync(parentId, ct);
                var porte = await acces.LireAsync(parentId, ct);
                var packs = (await credits.GetOffresAsync(ct))
                    .Select(p => new { p.Code, p.Libelle, p.Fiches, p.PrixCentimes })
                    .ToList();

                return Ok(new
                {
                    forfait = porte.Ouvert,
                    motif = porte.Motif,
                    // PAS DE PODCASTS AVEC STARTER (15/11/2026) : l'encadré se masque, rien à acheter.
                    nonInclus = !await acces.PodcastsOuvertsAsync(parentId, ct),
                    credits = solde,
                    maximum,
                    remiseLe,
                    enfants = enfants.Select(e => new { e.Id, e.Prenom, e.Utilisees }),
                    packs,
                });
            });

        /// <summary>Achète un pack de crédits de podcasts pour la famille (15/11/2026) — le même chemin que les fiches.</summary>
        [HttpPost("podcasts")]
        [Authorize]
        [SwaggerResponse(200, "L'URL de paiement, ou le nouveau solde pour un compte exempté.")]
        [SwaggerResponse(404, "Pack inconnu.")]
        public Task<IActionResult> AcheterPodcasts(
            [FromQuery] string pack,
            [FromQuery] string? retour,
            [FromServices] ICaisseStripeService caisse,
            [FromServices] ICreditsFichesRepository credits,
            [FromServices] AccesForfaitService acces,
            [FromServices] IOptions<OptionsStripe> stripe,
            CancellationToken ct) =>
            Executer(async parentId =>
            {
                if (string.IsNullOrWhiteSpace(pack)) return BadRequest(new { message = "Pack absent." });

                if (!(await acces.LireAsync(parentId, ct)).Ouvert)
                {
                    return Conflict(new
                    {
                        message = "Les podcasts sont réservés aux familles abonnées. Choisissez une formule pour acheter des crédits.",
                    });
                }

                // PAS DE PODCASTS AVEC STARTER (15/11/2026) : pas de crédits à acheter pour ce qu'on ne peut pas ouvrir.
                if (!await acces.PodcastsOuvertsAsync(parentId, ct))
                {
                    return Conflict(new { message = PodcastsEleve.MessageNonInclusParent });
                }

                credits.Nature = NaturesCours.Podcasts;

                if (await DoitPayerAsync())
                {
                    if (!stripe.Value.EstConfigure)
                    {
                        _logger.LogError("Achat de podcasts demande sans configuration Stripe.");
                        return StatusCode(503, new { message = "Le paiement est momentanément indisponible. Réessayez plus tard." });
                    }

                    var ouverture = await caisse.OuvrirAchatFichesAsync(parentId, pack, ct, NaturesCours.Podcasts, retour);
                    credits.Nature = NaturesCours.Podcasts;
                    return ouverture is not null
                        ? Ok(new { urlPaiement = ouverture.Url })
                        : await RefusPackAsync(credits, pack, ct);
                }

                var solde = await credits.CrediterAsync(parentId, pack, null, null, ct);
                return solde is null ? NotFound(new { message = "Pack inconnu." }) : Ok(new { credits = solde });
            });

        /// <summary>
        /// LE PAIEMENT D'UN PACK N'A PAS PU S'OUVRIR (17/11/2026) — Camara a lu « Pack inconnu » en achetant des crédits de
        /// podcasts : le pack existait bien, mais il n'avait pas encore de tarif Stripe (le catalogue n'avait pas été
        /// resynchronisé depuis l'ajout des podcasts, Admin › Modes). Un pack absent reste « inconnu » ; un pack connu mais
        /// pas encore relié au paiement dit qu'il n'est pas disponible pour le moment (le journal porte déjà la cause).
        /// </summary>
        private async Task<IActionResult> RefusPackAsync(ICreditsFichesRepository packs, string code, CancellationToken ct)
        {
            var existe = (await packs.GetOffresAsync(ct))
                .Any(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));

            return existe
                ? StatusCode(503, new { message = "Ce pack n’est pas encore disponible au paiement. Réessayez un peu plus tard." })
                : NotFound(new { message = "Pack inconnu." });
        }

        /// <summary>
        /// Résout le parent du jeton puis délègue. Extrait parce que les cinq
        /// routes authentifiées partagent la même résolution et le même filet
        /// d'exceptions — cinq copies finiraient par diverger.
        /// </summary>
        /// <summary>
        /// Ce compte doit-il passer par le paiement ?
        ///
        /// Aujourd'hui la question ne change rien : rien n'est facturé, tout le
        /// monde souscrit directement. Elle est posée quand même, et posée ICI,
        /// pour que l'arrivée de Stripe ne soit qu'un branchement de plus au
        /// lieu d'une règle à se rappeler.
        /// </summary>
        private async Task<bool> DoitPayerAsync()
        {
            var parent = await _resolver.ResoudreParentAsync();

            // LES ADMINISTRATEURS NE PAIENT PAS — Camara, le 16/09/2026 :
            // l'exemption, jusque-là une liste d'adresses (le
            // super-administrateur, le compte de démonstration), suit
            // désormais le RÔLE. « Quand ils choisissent, ça s'affecte
            // directement » : forfait ou pack d'heures, sans passer par la
            // caisse — même chemin que l'essai gratuit, plus haut.
            //
            // LE DRAPEAU EN BASE D'ABORD, LE JETON ENSUITE. Le rôle ne rentre
            // dans le jeton qu'à la prochaine connexion ; la base, elle, dit
            // le droit à l'instant où il est accordé. Le jeton couvre le
            // super-administrateur, dont le rôle vient de la configuration et
            // non de la base.
            var administrateur = parent.EstAdministrateur
                                 || User.HasClaim("role", "Admin")
                                 || User.HasClaim("role", "SuperAdmin");

            return !administrateur && !_exemptions.EstExempte(parent.Mail);
        }

        private async Task<IActionResult> Executer(Func<int, Task<IActionResult>> action)
        {
            try
            {
                var parent = await _resolver.ResoudreParentAsync();
                return await action(parent.Id);
            }
            catch (UnauthorizedAccessException)
            {
                return Unauthorized();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur sur une operation d'abonnement.");
                return StatusCode(500, new { message = "Une erreur est survenue, veuillez réessayer." });
            }
        }
    }
}
