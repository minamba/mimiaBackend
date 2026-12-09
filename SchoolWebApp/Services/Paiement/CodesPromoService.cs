using System.Globalization;
using System.Net;
using Microsoft.Extensions.Options;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Stripe;

namespace SchoolWebApp.Api.Services.Paiement
{
    /// <summary>Un code accepté, ou la phrase qui dit au parent pourquoi il ne l'est pas.</summary>
    public record ResultatCode(CodeAccepte? Accepte, string? Erreur)
    {
        public static ResultatCode Refus(string erreur) => new(null, erreur);
    }

    /// <summary>Ce que « Mon forfait » montre du parrainage.</summary>
    public record EtatParrainage(
        bool Actif, string? Code, int PourcentageFilleul, int PourcentageParrain, int Filleuls,
        int ReductionEnAttente);

    /// <summary>
    /// CODES PROMO ET PARRAINAGE — Camara, le 05/12/2026.
    ///
    /// UN SEUL CHAMP « CODE » pour les deux : le parent tape un code promo (« BIENVENUE10 ») ou le code de parrainage
    /// d'un autre parent (« CAMILLE-7K2M »). Un seul code par paiement : on ne cumule pas les deux.
    ///
    /// LA RÉDUCTION EST CALCULÉE PAR STRIPE, sous la forme d'un coupon posé sur la caisse ou sur l'abonnement. Les
    /// règles (expiration, formule, parent visé, une fois par parent, parrainage) sont vérifiées ici.
    ///
    /// LE PARRAIN EST RÉCOMPENSÉ À LA PREMIÈRE FACTURE PAYÉE (montant non nul) DU FILLEUL, par le webhook : jamais à
    /// l'ouverture de la caisse. Ses réductions s'additionnent sur sa prochaine facture, plafonnées à 100 % ; le
    /// surplus attend la facture suivante.
    /// </summary>
    public interface ICodesPromoService
    {
        Task<ReglagesParrainage> ReglagesAsync(CancellationToken ct = default);

        Task EnregistrerReglagesAsync(ReglagesParrainage reglages, CancellationToken ct = default);

        /// <param name="codeOffre">La formule visée (caisse) ou en cours (abonnement en cours).</param>
        /// <param name="enCours">Vrai pour un abonnement déjà payant : le parrainage n'y est pas permis.</param>
        Task<ResultatCode> VerifierAsync(
            int parentId, string? code, string? codeOffre, bool enCours, CancellationToken ct = default);

        /// <summary>Le coupon Stripe d'un code accepté, créé s'il n'existe pas. Null pour une remise de 0 %.</summary>
        Task<string?> CouponAsync(StripeClient client, CodeAccepte code, CancellationToken ct = default);

        /// <summary>Les étiquettes à porter sur l'abonnement Stripe ouvert avec ce code.</summary>
        Dictionary<string, string> Etiquettes(CodeAccepte code);

        /// <summary>« Mon forfait » : pose un code promo sur l'abonnement payant en cours (sa prochaine facture).</summary>
        Task<ResultatCode> AppliquerAuAbonnementEnCoursAsync(int parentId, string? code, CancellationToken ct = default);

        /// <summary>Le webhook `invoice.paid` : utilisation des codes, parrainage, report des réductions du parrain.</summary>
        Task ApresFacturePayeeAsync(Invoice facture, CancellationToken ct = default);

        /// <param name="creerLeCode">Faux en « Voir comme le parent » : le code existant ou null, rien n'est créé.</param>
        Task<EtatParrainage> EtatPourParentAsync(Parent parent, bool creerLeCode = true, CancellationToken ct = default);

        /// <summary>
        /// Changement de rythme (mensuel ⇄ annuel) : les remises à poser avec le nouveau tarif, le coupon de parrain
        /// converti dans la forme du nouveau rythme (euros en annuel, % en mensuel). Null : rien à changer.
        /// `PointsARendre` : les points qui ne tiennent plus dans le coupon (au-delà de 100 au retour au mois, ou coupon
        /// retiré faute de prix), à remettre EN ATTENTE par l'appelant une fois le changement accepté par Stripe.
        /// </summary>
        Task<ConversionParrain?> RemisesAuChangementDeRythmeAsync(
            StripeClient client, Subscription abonnement, OffreTarif offre, bool annuel, CancellationToken ct = default);

        /// <summary>Remet des points du parrain EN ATTENTE (jamais d'exception : un échec est journalisé).</summary>
        Task RendrePointsAsync(int parrainId, int points, CancellationToken ct = default);
    }

    /// <summary>Remises à poser au changement de rythme, et points du parrain qui n'y tiennent plus.</summary>
    public sealed record ConversionParrain(List<SubscriptionDiscountOptions> Remises, int PointsARendre);

    public class CodesPromoService : ICodesPromoService
    {
        public const string CleReglageFilleul = "PARRAINAGE_POURCENTAGE_FILLEUL";
        public const string CleReglageParrain = "PARRAINAGE_POURCENTAGE_PARRAIN";

        public const string EtiquetteCodePromo = "code_promo_id";
        public const string EtiquetteParrain = "parrain_id";
        public const string EtiquettePourcentageFilleul = "parrainage_filleul_pct";
        public const string EtiquettePourcentageParrain = "parrainage_parrain_pct";

        /// <summary>Le préfixe des coupons qui portent les réductions d'un parrain : c'est ainsi qu'on les reconnaît.</summary>
        public const string PrefixeCouponParrain = "mimia-parrain-";

        private readonly ICodesPromoRepository _codes;
        private readonly IReglageRepository _reglages;
        private readonly IAbonnementRepository _abonnements;
        private readonly IParentRepository _parents;
        private readonly IOptions<OptionsStripe> _options;
        private readonly ILogger<CodesPromoService> _logger;
        private readonly IModeleMailRepository? _modeles;
        private readonly IComposeurModeleMail? _composeur;
        private readonly IServiceEmail? _email;
        private readonly IEnvoiAutomatiqueRepository? _envois;
        private readonly ITelegramService? _telegram;
        private readonly IOptions<OptionsEmail>? _optionsEmail;

        public CodesPromoService(
            ICodesPromoRepository codes,
            IReglageRepository reglages,
            IAbonnementRepository abonnements,
            IParentRepository parents,
            IOptions<OptionsStripe> options,
            ILogger<CodesPromoService> logger,
            IModeleMailRepository? modeles = null,
            IComposeurModeleMail? composeur = null,
            IServiceEmail? email = null,
            IEnvoiAutomatiqueRepository? envois = null,
            ITelegramService? telegram = null,
            IOptions<OptionsEmail>? optionsEmail = null)
        {
            _codes = codes;
            _reglages = reglages;
            _abonnements = abonnements;
            _parents = parents;
            _options = options;
            _logger = logger;
            _modeles = modeles;
            _composeur = composeur;
            _email = email;
            _envois = envois;
            _telegram = telegram;
            _optionsEmail = optionsEmail;
        }

        /// <summary>Remplaçable par les tests : l'accès à Stripe.</summary>
        public Func<StripeClient>? FabriqueClient { get; init; }

        private StripeClient Client() => FabriqueClient?.Invoke() ?? new StripeClient(_options.Value.CleSecrete);

        // ---- Réglages ----------------------------------------------------

        public async Task<ReglagesParrainage> ReglagesAsync(CancellationToken ct = default) =>
            new(Pourcentage(await _reglages.LireAsync(CleReglageFilleul, ct)),
                Pourcentage(await _reglages.LireAsync(CleReglageParrain, ct)));

        public async Task EnregistrerReglagesAsync(ReglagesParrainage reglages, CancellationToken ct = default)
        {
            await _reglages.EcrireAsync(CleReglageFilleul, Borner(reglages.PourcentageFilleul).ToString(CultureInfo.InvariantCulture), ct);
            await _reglages.EcrireAsync(CleReglageParrain, Borner(reglages.PourcentageParrain).ToString(CultureInfo.InvariantCulture), ct);
        }

        private static int Pourcentage(string? valeur) =>
            int.TryParse(valeur, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? Borner(p) : 0;

        private static int Borner(int pourcentage) => Math.Clamp(pourcentage, 0, 100);

        // ---- Vérification ------------------------------------------------

        public async Task<ResultatCode> VerifierAsync(
            int parentId, string? code, string? codeOffre, bool enCours, CancellationToken ct = default)
        {
            var normalise = Dal.Repositories.CodesPromoRepository.Normaliser(code);
            if (normalise.Length == 0) return ResultatCode.Refus("Saisissez un code.");

            var promo = await _codes.TrouverAsync(normalise, ct);
            if (promo is not null)
            {
                var refus = RefusPromo(promo, parentId, codeOffre, DateTime.UtcNow);
                if (refus is not null) return ResultatCode.Refus(refus);

                if (await _codes.DejaUtiliseAsync(promo.Id, parentId, ct))
                    return ResultatCode.Refus("Vous avez déjà utilisé ce code.");

                if (promo.Portee == PorteeCodePromo.Essai && !await _codes.EstEnEssaiAsync(parentId, ct))
                    return ResultatCode.Refus("Ce code est réservé aux parents en période d’essai.");

                return new ResultatCode(new CodeAccepte(
                    CodeAccepte.TypePromo, promo.Code, promo.Pourcentage, promo.Duree, promo.DureeMois,
                    promo.Id, null, 0,
                    promo.Portee == PorteeCodePromo.Formules ? promo.Formules : null), null);
            }

            var parrainId = await _codes.ParrainDuCodeAsync(normalise, ct);
            if (parrainId is null) return ResultatCode.Refus("Ce code n’existe pas. Vérifiez l’orthographe.");

            var reglages = await ReglagesAsync(ct);
            if (!reglages.Actif) return ResultatCode.Refus("Le parrainage n’est pas ouvert en ce moment.");
            if (parrainId == parentId) return ResultatCode.Refus("Vous ne pouvez pas utiliser votre propre code de parrainage.");
            if (enCours) return ResultatCode.Refus("Un code de parrainage se saisit lors d’un premier abonnement.");
            if (await _codes.EstDejaParraineAsync(parentId, ct)) return ResultatCode.Refus("Vous avez déjà été parrainé.");

            // DÉJÀ ABONNÉ UN JOUR : le parrainage récompense l'arrivée d'un nouveau client, pas un retour.
            if ((await _abonnements.AbonnementsStripeAsync(parentId, ct)).Count > 0)
                return ResultatCode.Refus("Le parrainage est réservé à un premier abonnement.");

            return new ResultatCode(new CodeAccepte(
                CodeAccepte.TypeParrainage, normalise, reglages.PourcentageFilleul, DureeCodePromo.UneFois, null,
                null, parrainId, reglages.PourcentageParrain), null);
        }

        /// <summary>Les règles d'un code promo qui ne demandent pas la base. Null s'il passe.</summary>
        public static string? RefusPromo(CodePromoInfo promo, int parentId, string? codeOffre, DateTime maintenantUtc)
        {
            if (!promo.Actif || promo.Pourcentage <= 0) return "Ce code n’est plus valable.";
            if (promo.ExpireLe is DateTime fin && fin < maintenantUtc) return "Ce code a expiré.";

            if (promo.Portee == PorteeCodePromo.Parent && promo.ParentId != parentId)
                return "Ce code n’est pas valable pour votre compte.";

            // FORMULE PAS ENCORE CHOISIE (le champ du code, en haut de la page des tarifs) : la formule sera vérifiée à
            // la souscription, quand le parent clique sur une carte.
            if (promo.Portee == PorteeCodePromo.Formules
                && !string.IsNullOrWhiteSpace(codeOffre)
                && !promo.Formules.Contains(codeOffre, StringComparer.OrdinalIgnoreCase))
                return "Ce code n’est pas valable pour cette formule.";

            return null;
        }

        // ---- Coupons Stripe ----------------------------------------------

        /// <summary>
        /// UN IDENTIFIANT DE COUPON QUI DIT TOUT CE QU'IL FAIT : le même code avec les mêmes réglages retrouve le même
        /// coupon ; changer le pourcentage ou la durée d'un code en crée un autre, sans toucher aux abonnements qui
        /// portent déjà l'ancien.
        /// </summary>
        public static (string Id, string Nom) IdentifiantCoupon(CodeAccepte code) => code.Type switch
        {
            CodeAccepte.TypeParrainage => ($"mimia-filleul-{code.Pourcentage}", $"Parrainage (-{code.Pourcentage} %)"),
            _ => ($"mimia-promo-{code.CodePromoId}-{code.Pourcentage}-{code.Duree}{(code.Duree == DureeCodePromo.PlusieursMois ? $"-{code.DureeMois}" : string.Empty)}",
                  Tronquer($"Code {code.Code} (-{code.Pourcentage} %)", 40)),
        };

        public static string IdentifiantCouponParrain(int pourcentage) => $"{PrefixeCouponParrain}{pourcentage}";

        public Task<string?> CouponAsync(StripeClient client, CodeAccepte code, CancellationToken ct = default)
        {
            if (code.Pourcentage <= 0) return Task.FromResult<string?>(null);
            var (id, nom) = IdentifiantCoupon(code);
            return AssurerCouponAsync(client, id, nom, code.Pourcentage, code.Duree, code.DureeMois, ct)!;
        }

        private static async Task<string?> AssurerCouponAsync(
            StripeClient client, string id, string nom, int pourcentage, string duree, int? mois, CancellationToken ct)
        {
            var service = new CouponService(client);

            try
            {
                await service.GetAsync(id, cancellationToken: ct);
                return id;
            }
            catch (StripeException e) when (e.HttpStatusCode == HttpStatusCode.NotFound)
            {
                // Pas encore créé : on le crée.
            }

            try
            {
                await service.CreateAsync(new CouponCreateOptions
                {
                    Id = id,
                    Name = nom,
                    PercentOff = pourcentage,
                    Duration = duree,
                    DurationInMonths = duree == DureeCodePromo.PlusieursMois ? Math.Max(1, mois ?? 1) : null,
                }, cancellationToken: ct);
            }
            catch (StripeException e) when (e.StripeError?.Code == "resource_already_exists")
            {
                // Créé entre-temps par une autre requête : c'est le même.
            }

            return id;
        }

        public Dictionary<string, string> Etiquettes(CodeAccepte code) => code.Type switch
        {
            CodeAccepte.TypeParrainage => new()
            {
                [EtiquetteParrain] = code.ParrainId!.Value.ToString(CultureInfo.InvariantCulture),
                [EtiquettePourcentageFilleul] = code.Pourcentage.ToString(CultureInfo.InvariantCulture),
                [EtiquettePourcentageParrain] = code.PourcentageParrain.ToString(CultureInfo.InvariantCulture),
            },
            _ => new() { [EtiquetteCodePromo] = code.CodePromoId!.Value.ToString(CultureInfo.InvariantCulture) },
        };

        // ---- Abonnement en cours ----------------------------------------

        public async Task<ResultatCode> AppliquerAuAbonnementEnCoursAsync(
            int parentId, string? code, CancellationToken ct = default)
        {
            if (!_options.Value.EstConfigure) return ResultatCode.Refus("Le paiement n’est pas disponible pour le moment.");

            var identifiant = await _abonnements.AbonnementStripeCourantAsync(parentId, ct);
            if (string.IsNullOrWhiteSpace(identifiant))
            {
                return ResultatCode.Refus(
                    "Vous n’avez pas d’abonnement payant en cours : saisissez ce code au moment de choisir votre formule.");
            }

            var etat = await _abonnements.GetEtatQuotaAsync(parentId, ct);
            var verifie = await VerifierAsync(parentId, code, etat?.OffreCode, enCours: true, ct);
            if (verifie.Accepte is not { } accepte) return verifie;

            try
            {
                var client = Client();
                var coupon = await CouponAsync(client, accepte, ct);
                if (coupon is not null) await AjouterCouponAsync(client, identifiant, coupon, null, ct);
            }
            catch (StripeException ex)
            {
                _logger.LogError(ex, "Code {Code} non pose sur l'abonnement {Sub} du parent {Parent}.",
                    accepte.Code, identifiant, parentId);
                return ResultatCode.Refus(
                    "Le code n’a pas pu être appliqué pour le moment. Réessayez plus tard ou écrivez à support@mimia.fr.");
            }

            await _codes.InscrireUtilisationAsync(accepte.CodePromoId!.Value, parentId, ct);

            _logger.LogWarning("Code {Code} pose sur l'abonnement en cours {Sub} du parent {Parent}.",
                accepte.Code, identifiant, parentId);

            return verifie;
        }

        /// <summary>
        /// Ajoute un coupon aux remises d'un abonnement en GARDANT les autres. <paramref name="remplacerPrefixe"/> : les
        /// remises dont le coupon commence ainsi sont retirées (le coupon du parrain, remplacé par le nouveau total).
        /// </summary>
        private static async Task AjouterCouponAsync(
            StripeClient client, string abonnementId, string coupon, string? remplacerPrefixe, CancellationToken ct)
        {
            var service = new SubscriptionService(client);
            var abonnement = await service.GetAsync(
                abonnementId, new SubscriptionGetOptions { Expand = ["discounts"] }, cancellationToken: ct);

            var gardees = (abonnement.Discounts ?? [])
                .Where(d => d is not null && !d.Deleted.GetValueOrDefault())
                .Where(d => remplacerPrefixe is null || !(CouponDe(d)?.StartsWith(remplacerPrefixe, StringComparison.Ordinal) ?? false))
                .Select(d => new SubscriptionDiscountOptions { Discount = d.Id })
                .ToList();

            gardees.Add(new SubscriptionDiscountOptions { Coupon = coupon });

            await service.UpdateAsync(abonnementId, new SubscriptionUpdateOptions
            {
                Discounts = gardees,
                ProrationBehavior = "none",
            }, cancellationToken: ct);
        }

        private static string? CouponDe(Discount remise) => remise.Source?.Coupon?.Id ?? remise.Source?.CouponId;

        // ---- Webhook -----------------------------------------------------

        public async Task ApresFacturePayeeAsync(Invoice facture, CancellationToken ct = default)
        {
            var etiquettes = facture.Parent?.SubscriptionDetails?.Metadata;

            int parentId;
            if (etiquettes is not null
                && etiquettes.TryGetValue(CaisseStripeService.EtiquetteParent, out var brut)
                && int.TryParse(brut, out var lu))
            {
                parentId = lu;
            }
            else if (!string.IsNullOrWhiteSpace(facture.CustomerId)
                     && await _parents.GetParentParClientStripeAsync(facture.CustomerId, ct) is { } trouve)
            {
                parentId = trouve.Id;
            }
            else
            {
                return;
            }

            // 1. LE CODE PROMO DE LA CAISSE : noté comme utilisé (idempotent).
            if (Entier(etiquettes, EtiquetteCodePromo) is int codeId)
            {
                await _codes.InscrireUtilisationAsync(codeId, parentId, ct);
            }

            // 2. LE PARRAINAGE : à la première facture vraiment payée (montant non nul) du filleul.
            if (Entier(etiquettes, EtiquetteParrain) is int parrainId
                && facture.AmountPaid > 0
                && parrainId != parentId)
            {
                var cree = await _codes.CreerParrainageAsync(
                    parrainId, parentId,
                    Borner(Entier(etiquettes, EtiquettePourcentageFilleul) ?? 0),
                    Borner(Entier(etiquettes, EtiquettePourcentageParrain) ?? 0),
                    DateTime.UtcNow, ct);

                if (cree is not null) await RecompenserAsync(cree, ct);
            }

            // 3. CE PARENT EST PEUT-ÊTRE LUI-MÊME PARRAIN : sa facture vient de consommer sa réduction, le reste (au-delà
            // de 100 %) passe sur la suivante.
            await PoserReductionsDuParrainAsync(parentId, ct);
        }

        private static int? Entier(IDictionary<string, string>? etiquettes, string cle) =>
            etiquettes is not null && etiquettes.TryGetValue(cle, out var v)
            && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

        private async Task RecompenserAsync(ParrainageInfo parrainage, CancellationToken ct)
        {
            var posee = parrainage.PourcentageParrain > 0 && await PoserReductionsDuParrainAsync(parrainage.ParrainId, ct);
            var (total, rythme) = await ReductionTotaleAsync(parrainage.ParrainId, ct);

            var parrain = await _parents.GetParentByIdAsync(parrainage.ParrainId);
            var filleul = await _parents.GetParentByIdAsync(parrainage.FilleulId);

            var envoye = false;
            if (parrain is not null && parrainage.PourcentageParrain > 0)
            {
                envoye = await EcrireAuParrainAsync(parrain, parrainage, total, rythme, posee, ct);
            }

            _logger.LogWarning(
                "Parrainage recompense : parrain {Parrain}, filleul {Filleul}, {Pct} % (total {Total} %, posee {Posee}).",
                parrainage.ParrainId, parrainage.FilleulId, parrainage.PourcentageParrain, total, posee);

            if (_telegram is not null)
            {
                try
                {
                    await _telegram.NotifierParrainageAsync(
                        parrain, filleul, parrainage.PourcentageParrain, parrainage.PourcentageFilleul, total, posee, envoye);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Telegram du parrainage {Id} non envoye.", parrainage.Id);
                }
            }
        }

        /// <summary>
        /// Ce qui attend le parrain : la remise déjà posée sur sa prochaine facture, plus ce qui n'a pas encore pu
        /// l'être.
        /// </summary>
        private async Task<(int Total, RythmeParrain? Rythme)> ReductionTotaleAsync(int parrainId, CancellationToken ct)
        {
            var enAttente = (await _codes.ReductionsEnAttenteAsync(parrainId, ct)).Sum(p => p.ReductionRestante);
            var (pose, rythme) = await ReductionPoseeAsync(parrainId, ct);
            return (enAttente + pose, rythme);
        }

        private async Task<(int Pose, RythmeParrain? Rythme)> ReductionPoseeAsync(int parrainId, CancellationToken ct)
        {
            if (!_options.Value.EstConfigure) return (0, null);
            var identifiant = await _abonnements.AbonnementStripeCourantAsync(parrainId, ct);
            if (string.IsNullOrWhiteSpace(identifiant)) return (0, null);

            try
            {
                var abonnement = await new SubscriptionService(Client()).GetAsync(
                    identifiant, new SubscriptionGetOptions { Expand = ["discounts"] }, cancellationToken: ct);
                return (PourcentageParrainPose(abonnement), await RythmeAsync(parrainId, abonnement, ct));
            }
            catch (StripeException ex)
            {
                _logger.LogWarning(ex, "Remises de l'abonnement {Sub} illisibles.", identifiant);
                return (0, null);
            }
        }

        /// <summary>
        /// Les points de parrainage posés sur cet abonnement, ou 0 : « mimia-parrain-30 » (mensuel, 30 % de la facture)
        /// → 30 ; « mimia-parrain-an-105-9900 » (annuel, 105 % du prix mensuel de 99 €) → 105.
        /// </summary>
        public static int PourcentageParrainPose(Subscription abonnement) =>
            (abonnement.Discounts ?? [])
                .Where(d => d is not null && !d.Deleted.GetValueOrDefault())
                .Select(CouponDe)
                .Where(c => c is not null && c.StartsWith(PrefixeCouponParrain, StringComparison.Ordinal))
                .Select(c => PointsDuCoupon(c![PrefixeCouponParrain.Length..]))
                .DefaultIfEmpty(0)
                .Max();

        private static int PointsDuCoupon(string suffixe)
        {
            if (suffixe.StartsWith(MarqueAnnuel, StringComparison.Ordinal))
            {
                var morceaux = suffixe[MarqueAnnuel.Length..].Split('-');
                suffixe = morceaux[0];
            }

            return int.TryParse(suffixe, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : 0;
        }

        // ---- Parrain en abonnement ANNUEL (Min's, 06/12/2026) -----------
        //
        // Un point de parrainage = 1 % du prix MENSUEL de la formule du parrain. Les réductions en attente sont
        // toujours comptées en points (−15 par filleul payé, lu dans `Reglage`) : rien ne change en base.
        //  • Parrain MENSUEL : les points sont un pourcentage de sa prochaine facture (coupon « mimia-parrain-30 »),
        //    plafond 100 points = 100 % de la facture. Inchangé.
        //  • Parrain ANNUEL : les points deviennent des EUROS sur sa prochaine facture annuelle : 15 points × 99 € par
        //    mois = 14,85 € (coupon à montant fixe « mimia-parrain-an-15-9900 »). Plafond = le montant de sa facture
        //    annuelle (100 % de la facture) ; le reste attend la facture suivante, comme en mensuel.

        private const string MarqueAnnuel = "an-";

        /// <summary>Le rythme de la prochaine facture du parrain.</summary>
        /// <param name="PrixMensuelCentimes">Prix mensuel de SA formule (base du calcul en annuel).</param>
        /// <param name="FactureCentimes">Montant de sa prochaine facture annuelle (le plafond).</param>
        public record RythmeParrain(bool Annuel, long PrixMensuelCentimes, long FactureCentimes)
        {
            public static readonly RythmeParrain Mensuel = new(false, 0, 0);
        }

        /// <summary>Le plafond, en points : 100 en mensuel ; en annuel, autant de points que la facture en contient.</summary>
        public static int PlafondEnPoints(RythmeParrain rythme) =>
            !rythme.Annuel ? 100
            : rythme.PrixMensuelCentimes <= 0 ? 0
            : (int)Math.Min(int.MaxValue, rythme.FactureCentimes * 100 / rythme.PrixMensuelCentimes);

        /// <summary>Le montant, en centimes, de <paramref name="points"/> points d'un prix mensuel (arrondi au centime).</summary>
        public static long MontantEnCentimes(int points, long prixMensuelCentimes) =>
            (long)Math.Round(points * prixMensuelCentimes / 100m, MidpointRounding.AwayFromZero);

        public static string IdentifiantCouponParrainAnnuel(int points, long prixMensuelCentimes) =>
            $"{PrefixeCouponParrain}{MarqueAnnuel}{points}-{prixMensuelCentimes.ToString(CultureInfo.InvariantCulture)}";

        /// <summary>« 14,85 € » (espace insécable avant le symbole).</summary>
        public static string Euros(long centimes) =>
            (centimes / 100m).ToString("#,##0.00", CultureInfo.GetCultureInfo("fr-FR")) + " €";

        /// <summary>
        /// Lit le rythme de l'abonnement Stripe du parrain. Null si l'abonnement est annuel mais que le prix mensuel de
        /// sa formule est introuvable : mieux vaut laisser la réduction en attente que la calculer faux.
        /// </summary>
        private async Task<RythmeParrain?> RythmeAsync(int parrainId, Subscription abonnement, CancellationToken ct)
        {
            var article = abonnement.Items?.Data?.FirstOrDefault(a => a?.Price is not null);
            if (article?.Price?.Recurring?.Interval != "year") return RythmeParrain.Mensuel;

            var offres = (await _abonnements.GetOffresAsync(ct)).ToList();
            var offre = offres.FirstOrDefault(o => o.StripePrixAnnuelId is not null && o.StripePrixAnnuelId == article.Price.Id);
            if (offre is null)
            {
                var etat = await _abonnements.GetEtatQuotaAsync(parrainId, ct);
                offre = offres.FirstOrDefault(o => string.Equals(o.Code, etat?.OffreCode, StringComparison.OrdinalIgnoreCase));
            }

            var facture = (article.Price.UnitAmount ?? offre?.PrixAnnuelCentimes ?? 0) * Math.Max(1, article.Quantity);
            if (offre is null || offre.PrixMensuelCentimes <= 0 || facture <= 0)
            {
                _logger.LogError("Parrain {Parent} en annuel : prix mensuel de sa formule introuvable, reduction en attente.",
                    parrainId);
                return null;
            }

            return new RythmeParrain(true, offre.PrixMensuelCentimes, facture);
        }

        /// <summary>
        /// POSE LES RÉDUCTIONS EN ATTENTE DU PARRAIN SUR SA PROCHAINE FACTURE, jusqu'à 100 % de cette facture. Le
        /// coupon déjà posé (pas encore consommé) est remplacé par le nouveau total. Faux si rien n'a pu être posé
        /// (pas d'abonnement payant en cours, Stripe indisponible) : les réductions restent en attente.
        /// </summary>
        public async Task<bool> PoserReductionsDuParrainAsync(int parrainId, CancellationToken ct = default)
        {
            var enAttente = (await _codes.ReductionsEnAttenteAsync(parrainId, ct)).Sum(p => p.ReductionRestante);
            if (enAttente <= 0 || !_options.Value.EstConfigure) return false;

            var identifiant = await _abonnements.AbonnementStripeCourantAsync(parrainId, ct);
            if (string.IsNullOrWhiteSpace(identifiant)) return false;

            try
            {
                var client = Client();
                var abonnement = await new SubscriptionService(client).GetAsync(
                    identifiant, new SubscriptionGetOptions { Expand = ["discounts"] }, cancellationToken: ct);

                var rythme = await RythmeAsync(parrainId, abonnement, ct);
                if (rythme is null) return false;

                var dejaPose = PourcentageParrainPose(abonnement);
                var (total, pris) = Cumuler(dejaPose, enAttente, PlafondEnPoints(rythme));
                if (pris <= 0) return dejaPose > 0;

                string? coupon;
                if (rythme.Annuel)
                {
                    var montant = MontantEnCentimes(total, rythme.PrixMensuelCentimes);
                    coupon = await AssurerCouponMontantAsync(
                        client, IdentifiantCouponParrainAnnuel(total, rythme.PrixMensuelCentimes),
                        $"Parrainage (-{Euros(montant)})", montant, ct);
                }
                else
                {
                    coupon = await AssurerCouponAsync(
                        client, IdentifiantCouponParrain(total), $"Parrainage (-{total} %)", total, DureeCodePromo.UneFois, null, ct);
                }

                await AjouterCouponAsync(client, identifiant, coupon!, PrefixeCouponParrain, ct);
                await _codes.ConsommerAsync(parrainId, pris, ct);

                _logger.LogWarning("Reduction de parrain posee : parent {Parent}, {Total} points ({Rythme}) sur l'abonnement {Sub}.",
                    parrainId, total, rythme.Annuel ? "annuel" : "mensuel", identifiant);
                return true;
            }
            catch (StripeException ex)
            {
                _logger.LogError(ex, "Reduction du parrain {Parent} non posee : elle reste en attente.", parrainId);
                return false;
            }
        }

        /// <summary>
        /// CHANGEMENT DE RYTHME (« Passer à l'année », ou retour au mois) AVEC UN COUPON DE PARRAIN DÉJÀ POSÉ — Ismail,
        /// 06/12/2026. Le coupon « une fois » s'applique à la PROCHAINE facture : après le passage à l'année, c'est la
        /// facture annuelle. Un « mimia-parrain-15 » (15 %) y vaudrait 163,35 € au lieu de 14,85 € (décision 4716).
        /// Les points posés sont donc re-posés dans la forme du NOUVEAU rythme : euros (points × prix mensuel de la
        /// formule visée, plafonné à sa facture annuelle) vers l'annuel, pourcentage (plafond 100) vers le mensuel.
        /// Rend la liste complète des remises à donner à Stripe DANS LA MÊME mise à jour que le changement de tarif
        /// (Stripe facture tout de suite un changement d'intervalle), ou null s'il n'y a rien à changer.
        /// </summary>
        /// <param name="abonnement">L'abonnement Stripe actuel, remises développées (`discounts`).</param>
        public async Task<ConversionParrain?> RemisesAuChangementDeRythmeAsync(
            StripeClient client, Subscription abonnement, OffreTarif offre, bool annuel, CancellationToken ct = default)
        {
            var remises = (abonnement.Discounts ?? []).Where(d => d is not null && !d.Deleted.GetValueOrDefault()).ToList();
            var duParrain = remises.Where(d => CouponDe(d)?.StartsWith(PrefixeCouponParrain, StringComparison.Ordinal) ?? false).ToList();
            var points = PourcentageParrainPose(abonnement);
            if (duParrain.Count == 0 || points <= 0) return null;

            var gardees = remises.Except(duParrain).Select(d => new SubscriptionDiscountOptions { Discount = d.Id }).ToList();
            string? coupon;
            int total;

            if (annuel)
            {
                var rythme = new RythmeParrain(true, offre.PrixMensuelCentimes, offre.PrixAnnuelCentimes);
                total = Math.Min(points, PlafondEnPoints(rythme));
                if (total <= 0)
                {
                    // Jamais un pourcentage sur une facture annuelle : sans prix pour convertir, le coupon est retiré.
                    _logger.LogError(
                        "Passage a l'annee de l'abonnement {Sub} : prix de la formule {Offre} introuvable, coupon de "
                        + "parrain ({Points} points) RETIRE, remis en attente.", abonnement.Id, offre.Code, points);
                    return new ConversionParrain(gardees, points);
                }

                var montant = MontantEnCentimes(total, offre.PrixMensuelCentimes);
                var id = IdentifiantCouponParrainAnnuel(total, offre.PrixMensuelCentimes);
                if (duParrain.Count == 1 && CouponDe(duParrain[0]) == id) return null; // déjà dans la bonne forme
                coupon = await AssurerCouponMontantAsync(client, id, $"Parrainage (-{Euros(montant)})", montant, ct);
            }
            else
            {
                total = Math.Min(points, 100);
                var id = IdentifiantCouponParrain(total);
                if (duParrain.Count == 1 && CouponDe(duParrain[0]) == id) return null;
                coupon = await AssurerCouponAsync(
                    client, id, $"Parrainage (-{total} %)", total, DureeCodePromo.UneFois, null, ct);
            }

            if (total < points)
            {
                _logger.LogError(
                    "Changement de rythme de l'abonnement {Sub} : {Perdus} points de parrain au-dela du plafond, remis en attente.",
                    abonnement.Id, points - total);
            }

            gardees.Add(new SubscriptionDiscountOptions { Coupon = coupon });

            _logger.LogWarning("Coupon de parrain converti au changement de rythme : {Sub}, {Points} points ({Rythme}).",
                abonnement.Id, total, annuel ? "annuel, en euros" : "mensuel, en %");
            return new ConversionParrain(gardees, points - total);
        }

        public async Task RendrePointsAsync(int parrainId, int points, CancellationToken ct = default)
        {
            if (points <= 0) return;

            try
            {
                var sansPlace = await _codes.RendreAsync(parrainId, points, ct);
                _logger.LogWarning("Parrain {Parent} : {Points} points remis en attente au changement de rythme.",
                    parrainId, points - sansPlace);
                if (sansPlace > 0)
                    _logger.LogError("Parrain {Parent} : {Points} points sans place, a reposer a la main.", parrainId, sansPlace);
            }
            catch (Exception ex)
            {
                // Le changement de formule est déjà fait chez Stripe : il ne doit pas échouer pour autant.
                _logger.LogError(ex, "Parrain {Parent} : {Points} points NON remis en attente, a reposer a la main.",
                    parrainId, points);
            }
        }

        /// <summary>Un coupon Stripe « une fois » à montant fixe en euros, créé s'il n'existe pas.</summary>
        private static async Task<string> AssurerCouponMontantAsync(
            StripeClient client, string id, string nom, long centimes, CancellationToken ct)
        {
            var service = new CouponService(client);

            try
            {
                await service.GetAsync(id, cancellationToken: ct);
                return id;
            }
            catch (StripeException e) when (e.HttpStatusCode == HttpStatusCode.NotFound)
            {
                // Pas encore créé : on le crée.
            }

            try
            {
                await service.CreateAsync(new CouponCreateOptions
                {
                    Id = id,
                    Name = Tronquer(nom, 40),
                    AmountOff = centimes,
                    Currency = "eur",
                    Duration = DureeCodePromo.UneFois,
                }, cancellationToken: ct);
            }
            catch (StripeException e) when (e.StripeError?.Code == "resource_already_exists")
            {
                // Créé entre-temps par une autre requête : c'est le même.
            }

            return id;
        }

        /// <summary>Le nouveau total posé (plafond en points, 100 par défaut) et ce qu'il prend aux réductions en attente.</summary>
        public static (int Total, int Pris) Cumuler(int dejaPose, int enAttente, int plafond = 100)
        {
            var place = Math.Max(0, plafond - dejaPose);
            var pris = Math.Min(place, Math.Max(0, enAttente));
            return (dejaPose + pris, pris);
        }

        /// <summary>
        /// Les variables {{reduction}} et {{reductionTotale}} du courriel au parrain : des pourcentages en mensuel (ou
        /// sans abonnement payant), des euros en annuel (« 14,85 € », « 103,95 € »).
        /// </summary>
        public static (string Reduction, string Totale) TextesReduction(int pourcentageParrain, int total, RythmeParrain? rythme)
        {
            if (rythme is { Annuel: true } annuel)
            {
                var plafond = PlafondEnPoints(annuel);
                var totale = Euros(MontantEnCentimes(total, annuel.PrixMensuelCentimes));
                return (Euros(MontantEnCentimes(pourcentageParrain, annuel.PrixMensuelCentimes)),
                    total > plafond
                        ? $"{totale} ({Euros(MontantEnCentimes(plafond, annuel.PrixMensuelCentimes))} sur votre prochaine facture, le reste sur les suivantes)"
                        : totale);
            }

            return ($"{pourcentageParrain} %",
                total > 100 ? $"{total} % (100 % sur votre prochaine facture, le reste sur les suivantes)" : $"{total} %");
        }

        private async Task<bool> EcrireAuParrainAsync(
            Parent parrain, ParrainageInfo parrainage, int total, RythmeParrain? rythme, bool posee, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(parrain.Mail) || _modeles is null || _composeur is null || _email is null
                || _envois is null) return false;

            var modele = await _modeles.GetParCodeAsync(CodeModeleMail.ParrainageRecompense, ct);
            if (modele is null || !modele.Actif || string.IsNullOrWhiteSpace(modele.Sujet) || string.IsNullOrWhiteSpace(modele.Texte))
                return false;

            var reservation = await _envois.ReserverAsync(
                CodeModeleMail.ParrainageRecompense, parrain.Id, $"parrainage:{parrainage.Id}", DateTime.UtcNow, ct);
            if (reservation is null) return true;

            var site = (_optionsEmail?.Value.UrlSite ?? "https://mimia.fr").TrimEnd('/');
            var filleuls = (await _codes.ParrainagesDuParrainAsync(parrain.Id, ct)).Count;
            var code = await _codes.CodeDeParrainageAsync(parrain.Id, parrain.Prenom ?? string.Empty, ct);
            var (reduction, reductionTotale) = TextesReduction(parrainage.PourcentageParrain, total, rythme);

            var variables = new Dictionary<string, ValeurVariable>
            {
                ["prenom"] = new(parrain.Prenom?.Trim() ?? string.Empty),
                ["reduction"] = new(reduction),
                ["reductionTotale"] = new(reductionTotale),
                ["quandReduction"] = new(posee
                    ? "sur votre prochaine facture"
                    : "dès que vous reprendrez un abonnement"),
                ["filleuls"] = new(filleuls.ToString(CultureInfo.InvariantCulture)),
                ["codeParrainage"] = new(code),
                ["lienForfait"] = new("Mon compte › Forfait", MailPaiementRefuseService.LienForfait(site)),
                ["lienParrainage"] = new("Mon compte › Parrainage", LienParrainage(site)),
            };

            bool parti;
            try
            {
                var pieces = await _modeles.GetPiecesAsync(modele.Id, ct);
                var courriel = _composeur.Composer(modele, pieces, variables);

                await using var session = _email.OuvrirSession();
                parti = await session.EnvoyerAsync(
                    parrain.Mail!, courriel.Sujet, "diffusion", courriel.Valeurs, courriel.Images, courriel.Documents, null, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Courriel « Parrainage recompense » : echec vers le parent {Parent}.", parrain.Id);
                parti = false;
            }

            await _envois.MarquerAsync(
                reservation.Value, parti ? StatutEnvoiAutomatique.Envoye : StatutEnvoiAutomatique.Echec, ct);
            return parti;
        }

        // ---- Mon forfait -------------------------------------------------

        public async Task<EtatParrainage> EtatPourParentAsync(Parent parent, bool creerLeCode = true, CancellationToken ct = default)
        {
            var reglages = await ReglagesAsync(ct);
            if (!reglages.Actif) return new EtatParrainage(false, null, 0, 0, 0, 0);

            var code = creerLeCode
                ? await _codes.CodeDeParrainageAsync(parent.Id, parent.Prenom ?? string.Empty, ct)
                : await _codes.CodeDeParrainageExistantAsync(parent.Id, ct);
            var parrainages = await _codes.ParrainagesDuParrainAsync(parent.Id, ct);

            return new EtatParrainage(
                true, code, reglages.PourcentageFilleul, reglages.PourcentageParrain, parrainages.Count,
                parrainages.Sum(p => p.ReductionRestante));
        }

        /// <summary>L'onglet « Parrainage et code promo » du parent, en passant par la connexion s'il le faut.</summary>
        public static string LienParrainage(string site) =>
            $"{site.TrimEnd('/')}/connexion?suite={Uri.EscapeDataString("/profil?onglet=parrainage")}";

        private static string Tronquer(string texte, int longueur) =>
            texte.Length <= longueur ? texte : texte[..longueur];
    }
}
