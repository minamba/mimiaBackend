using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using SchoolWebApp.Api.Services.Notifications;
using Stripe;

namespace SchoolWebApp.Api.Services.Paiement
{
    /// <summary>
    /// Ce que Stripe dit d'un code promo (promotion code + son coupon), lu en LECTURE SEULE.
    /// Dates en UTC ; `MontantOff` en centimes ; `Duree` = once | repeating | forever.
    /// </summary>
    public record CodePromoStripe(
        string Code,
        bool Actif,
        DateTime? ExpireLeUtc,
        decimal? PourcentOff,
        long? MontantOff,
        string? Devise,
        string? Duree,
        long? DureeMois,
        bool CouponValide,
        DateTime? CouponJusquAuUtc,
        long? Maximum,
        long Utilisations);

    /// <summary>Lecture des codes promo chez Stripe. Aucune écriture.</summary>
    public interface ICodesPromoStripe
    {
        /// <summary>Le code de ce nom (insensible à la casse, comme chez Stripe) ; null s'il n'existe pas.</summary>
        Task<CodePromoStripe?> LireAsync(string code, CancellationToken ct = default);
    }

    public class CodesPromoStripe : ICodesPromoStripe
    {
        private readonly IOptions<OptionsStripe> _options;

        public CodesPromoStripe(IOptions<OptionsStripe> options) => _options = options;

        public async Task<CodePromoStripe?> LireAsync(string code, CancellationToken ct = default)
        {
            var reglages = _options.Value;
            if (!reglages.EstConfigure) throw new InvalidOperationException("Stripe n'est pas configuré sur ce serveur.");

            var liste = await new PromotionCodeService(new StripeClient(reglages.CleSecrete)).ListAsync(
                new PromotionCodeListOptions
                {
                    Code = code,
                    Limit = 10,
                    Expand = ["data.promotion.coupon"],
                },
                cancellationToken: ct);

            // Un seul code ACTIF peut porter un nom donné ; à défaut, le plus récent (pour dire « désactivé » ou « expiré »).
            var choisi = liste.Data
                .OrderByDescending(p => p.Active)
                .ThenByDescending(p => p.Created)
                .FirstOrDefault();

            return choisi is null ? null : Convertir(choisi);
        }

        internal static CodePromoStripe Convertir(PromotionCode p)
        {
            var coupon = p.Promotion?.Coupon;
            return new CodePromoStripe(
                p.Code,
                p.Active,
                p.ExpiresAt,
                coupon?.PercentOff,
                coupon?.AmountOff,
                coupon?.Currency,
                coupon?.Duration,
                coupon?.DurationInMonths,
                coupon is not null && coupon.Valid && coupon.Deleted != true,
                coupon?.RedeemBy,
                p.MaxRedemptions,
                p.TimesRedeemed);
        }
    }

    /// <summary>
    /// LE CODE PROMO DANS LES MAILS ADMIN (Min's, 05/12/2026) : un template qui emploie {{code_promo}}, {{remise}},
    /// {{duree_remise}} ou {{validite_code}} ne part (diffusion ou envoi à un parent) qu'avec un code promo saisi,
    /// ACTIF et non expiré chez Stripe ; ses valeurs viennent de Stripe, jamais d'une saisie.
    /// </summary>
    public interface ICodePromoMail
    {
        /// <summary>Les 4 variables du code, ou la raison du refus (message pour l'admin).</summary>
        Task<(Dictionary<string, ValeurVariable>? Variables, string? Refus)> VariablesAsync(
            string? code, CancellationToken ct = default);
    }

    public class CodePromoMailService : ICodePromoMail
    {
        private readonly ICodesPromoStripe _stripe;
        private readonly ILogger<CodePromoMailService> _logger;

        public CodePromoMailService(ICodesPromoStripe stripe, ILogger<CodePromoMailService> logger)
        {
            _stripe = stripe;
            _logger = logger;
        }

        /// <summary>Stripe muet ou lent : on n'attend pas plus (l'admin réessaie).</summary>
        public TimeSpan DelaiStripe { get; init; } = TimeSpan.FromSeconds(5);

        /// <summary>L'heure de référence (tests).</summary>
        public Func<DateTime> Maintenant { get; init; } = () => DateTime.UtcNow;

        public async Task<(Dictionary<string, ValeurVariable>? Variables, string? Refus)> VariablesAsync(
            string? code, CancellationToken ct = default)
        {
            var saisi = code?.Trim() ?? string.Empty;
            if (saisi.Length == 0) return (null, CodePromoMail.RefusSansCode);

            CodePromoStripe? lu;
            try
            {
                using var delai = CancellationTokenSource.CreateLinkedTokenSource(ct);
                delai.CancelAfter(DelaiStripe);
                lu = await _stripe.LireAsync(saisi, delai.Token);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Le message d'erreur Stripe ne contient pas la clé ; on ne journalise que son type et son texte.
                _logger.LogWarning("Code promo « {Code} » : lecture Stripe impossible ({Type} : {Message}).", saisi, ex.GetType().Name, ex.Message);
                return (null, "Stripe n’a pas répondu pour vérifier le code promo : réessayez dans un instant.");
            }

            return CodePromoMail.Variables(saisi, lu, Maintenant());
        }
    }

    /// <summary>Les règles et la mise en forme, sans Stripe ni réseau (testées seules).</summary>
    public static class CodePromoMail
    {
        public static readonly string[] Cles = ["code_promo", "remise", "duree_remise", "validite_code"];

        private static readonly Regex Marqueur = new(
            @"\{\{\s*(code_promo|remise|duree_remise|validite_code)\s*\}\}", RegexOptions.Compiled);

        private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

        public const string RefusSansCode =
            "Ce template affiche un code promo ({{code_promo}}, {{remise}}…) : saisissez le code promo à envoyer.";

        /// <summary>Le template emploie-t-il une des 4 variables du code promo (objet, titre ou texte) ?</summary>
        public static bool Emploie(params string?[] textes) =>
            textes.Any(t => !string.IsNullOrEmpty(t) && Marqueur.IsMatch(t));

        /// <summary>Des valeurs d'exemple pour l'aperçu sans code saisi.</summary>
        public static Dictionary<string, ValeurVariable> Exemples() => new()
        {
            ["code_promo"] = new("BIENVENUE20"),
            ["remise"] = new("20 %"),
            ["duree_remise"] = new("sur le premier mois"),
            ["validite_code"] = new(", valable jusqu’au 31 décembre 2026 inclus"),
        };

        public static (Dictionary<string, ValeurVariable>? Variables, string? Refus) Variables(
            string saisi, CodePromoStripe? lu, DateTime maintenantUtc)
        {
            if (lu is null) return (null, $"Le code promo « {saisi} » n’existe pas chez Stripe.");

            var nom = lu.Code;
            if (!lu.Actif) return (null, $"Le code promo « {nom} » est désactivé chez Stripe : réactivez-le ou choisissez-en un autre.");

            var fin = FinEffective(lu);
            if (fin is { } f && f <= maintenantUtc)
            {
                return (null, $"Le code promo « {nom} » a expiré le {Paris(f):dd/MM/yyyy}.");
            }

            if (!lu.CouponValide) return (null, $"Le code promo « {nom} » n’est plus valable chez Stripe (coupon expiré ou supprimé).");

            if (lu.Maximum is { } max && lu.Utilisations >= max)
            {
                return (null, $"Le code promo « {nom} » a déjà servi {lu.Utilisations} fois sur {max} autorisées.");
            }

            var remise = Remise(lu);
            if (remise is null) return (null, $"Le code promo « {nom} » n’a pas de remise lisible chez Stripe.");

            var duree = Duree(lu);
            if (duree is null) return (null, $"Le code promo « {nom} » n’a pas de durée lisible chez Stripe.");

            return (new Dictionary<string, ValeurVariable>
            {
                ["code_promo"] = new(nom),
                ["remise"] = new(remise),
                ["duree_remise"] = new(duree),
                ["validite_code"] = new(fin is { } jusqua ? $", valable jusqu’au {DernierJour(jusqua)} inclus" : string.Empty),
            }, null);
        }

        /// <summary>La première des deux limites : celle du code et celle du coupon (« redeem_by »).</summary>
        public static DateTime? FinEffective(CodePromoStripe lu) =>
            (lu.ExpireLeUtc, lu.CouponJusquAuUtc) switch
            {
                ({ } a, { } b) => a < b ? a : b,
                ({ } a, null) => a,
                (null, { } b) => b,
                _ => null,
            };

        public static string? Remise(CodePromoStripe lu)
        {
            if (lu.PourcentOff is { } pourcent && pourcent > 0)
            {
                return pourcent.ToString("0.##", Francais) + " %";
            }

            if (lu.MontantOff is { } centimes && centimes > 0)
            {
                var euros = centimes / 100m;
                var montant = euros == decimal.Truncate(euros) ? euros.ToString("0", Francais) : euros.ToString("0.00", Francais);
                var devise = (lu.Devise ?? "eur").ToLowerInvariant() == "eur" ? "€" : lu.Devise!.ToUpperInvariant();
                return montant + " " + devise;
            }

            return null;
        }

        public static string? Duree(CodePromoStripe lu) => lu.Duree switch
        {
            "once" => "sur le premier mois",
            "repeating" when lu.DureeMois is { } mois && mois > 0 => $"pendant {mois} mois",
            "forever" => "sur toute la durée de l’abonnement",
            _ => null,
        };

        /// <summary>
        /// Le DERNIER JOUR où le code marche, à l'heure de Paris, en toutes lettres (« 31 décembre 2026 », « 1er janvier
        /// 2027 »). Une fin à minuit pile (00:00) = le jour d'avant est le dernier jour entier.
        /// </summary>
        public static string DernierJour(DateTime finUtc)
        {
            var local = Paris(finUtc);
            var jour = local.TimeOfDay == TimeSpan.Zero ? local.Date.AddDays(-1) : local.Date;
            var numero = jour.Day == 1 ? "1er" : jour.Day.ToString(Francais);
            return $"{numero} {jour.ToString("MMMM yyyy", Francais)}";
        }

        private static DateTime Paris(DateTime utc) =>
            HeureFrance.Locale(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
    }
}
