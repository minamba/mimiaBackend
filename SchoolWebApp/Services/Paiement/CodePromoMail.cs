using System.Globalization;
using System.Text.RegularExpressions;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.Paiement
{
    /// <summary>
    /// LE CODE PROMO DANS LES MAILS ADMIN (Min's, 05/12/2026) : un template qui emploie {{code_promo}}, {{remise}},
    /// {{duree_remise}} ou {{validite_code}} ne part (diffusion ou envoi à un parent) qu'avec un code promo saisi, ACTIF
    /// et non expiré dans la table CodePromo de l'appli (Admin › Codes promo) ; ses valeurs viennent de cette table,
    /// jamais d'une saisie ni de Stripe (le pourcentage est défini dans l'appli, Min's 4479). Lecture seule.
    /// </summary>
    public interface ICodePromoMail
    {
        /// <summary>Les 4 variables du code et le code lu, ou la raison du refus (message pour l'admin).</summary>
        Task<(Dictionary<string, ValeurVariable>? Variables, string? Refus, CodePromoInfo? Code)> VariablesAsync(
            string? code, CancellationToken ct = default);

        /// <summary>
        /// Pourquoi CE parent ne doit pas recevoir ce code (déjà utilisé, réservé à un autre parent, abonné à une formule
        /// que le code ne vise pas) ; null s'il peut le recevoir. Les mêmes règles que l'onglet « Parrainage et code promo ».
        /// </summary>
        Task<string?> ExclusionAsync(CodePromoInfo code, int parentId, CancellationToken ct = default);
    }

    public class CodePromoMailService : ICodePromoMail
    {
        private readonly ICodesPromoRepository _codes;
        private readonly IAbonnementRepository _abonnements;
        private readonly ILogger<CodePromoMailService> _logger;

        public CodePromoMailService(
            ICodesPromoRepository codes, IAbonnementRepository abonnements, ILogger<CodePromoMailService> logger)
        {
            _codes = codes;
            _abonnements = abonnements;
            _logger = logger;
        }

        /// <summary>L'heure de référence (tests).</summary>
        public Func<DateTime> Maintenant { get; init; } = () => DateTime.UtcNow;

        public async Task<(Dictionary<string, ValeurVariable>? Variables, string? Refus, CodePromoInfo? Code)> VariablesAsync(
            string? code, CancellationToken ct = default)
        {
            var saisi = code?.Trim() ?? string.Empty;
            if (saisi.Length == 0) return (null, CodePromoMail.RefusSansCode, null);

            CodePromoInfo? lu;
            try
            {
                lu = await _codes.TrouverAsync(saisi, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Code promo « {Code} » : lecture de la table impossible.", saisi);
                return (null, "Le code promo n’a pas pu être vérifié : réessayez dans un instant.", null);
            }

            var (variables, refus) = CodePromoMail.Variables(saisi, lu, Maintenant());
            return (variables, refus, refus is null ? lu : null);
        }

        public async Task<string?> ExclusionAsync(CodePromoInfo code, int parentId, CancellationToken ct = default)
        {
            if (code.Portee == PorteeCodePromo.Parent && code.ParentId != parentId) return "code réservé à un autre parent";

            if (await _codes.DejaUtiliseAsync(code.Id, parentId, ct)) return "a déjà utilisé ce code";

            // LES PARENTS EN ESSAI (05/12/2026) : les autres ne pourraient pas l'utiliser.
            if (code.Portee == PorteeCodePromo.Essai && !await _codes.EstEnEssaiAsync(parentId, ct)) return "n’est pas en essai";

            // FORMULES : un abonné en cours à une formule que le code ne vise pas ne pourrait pas l'utiliser dans son compte
            // (« Ce code n'est pas valable pour cette formule ») ; un non-abonné peut encore choisir une formule visée.
            if (code.Portee == PorteeCodePromo.Formules && code.Formules.Count > 0
                && !string.IsNullOrWhiteSpace(await _abonnements.AbonnementStripeCourantAsync(parentId, ct)))
            {
                var formule = (await _abonnements.GetEtatQuotaAsync(parentId, ct))?.OffreCode;
                if (!string.IsNullOrWhiteSpace(formule) && !code.Formules.Contains(formule, StringComparer.OrdinalIgnoreCase))
                    return "abonné à une formule que le code ne vise pas";
            }

            return null;
        }
    }

    /// <summary>Les règles et la mise en forme, sans base (testées seules).</summary>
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

        /// <summary>Un code réservé à un parent précis ne part jamais en diffusion (refus, pas un envoi à 1 sur 300).</summary>
        public static string RefusDiffusionReserve(CodePromoInfo code) =>
            $"Le code promo « {code.Code} » est réservé à un parent précis : envoyez-le avec le bouton « Mail » de ce parent, pas en diffusion.";

        public static (Dictionary<string, ValeurVariable>? Variables, string? Refus) Variables(
            string saisi, CodePromoInfo? lu, DateTime maintenantUtc)
        {
            if (lu is null) return (null, $"Le code promo « {saisi} » n’existe pas (Admin › Codes promo).");

            var nom = lu.Code;
            if (!lu.Actif) return (null, $"Le code promo « {nom} » est éteint (Admin › Codes promo) : rallumez-le ou choisissez-en un autre.");

            if (lu.ExpireLe is { } fin && fin <= maintenantUtc)
            {
                return (null, $"Le code promo « {nom} » a expiré le {Paris(fin):dd/MM/yyyy}.");
            }

            if (lu.Pourcentage <= 0) return (null, $"Le code promo « {nom} » n’a pas de réduction (0 %).");

            var duree = Duree(lu);
            if (duree is null) return (null, $"Le code promo « {nom} » n’a pas de durée lisible (Admin › Codes promo).");

            return (new Dictionary<string, ValeurVariable>
            {
                ["code_promo"] = new(nom),
                ["remise"] = new(lu.Pourcentage.ToString(Francais) + " %"),
                ["duree_remise"] = new(duree),
                ["validite_code"] = new(lu.ExpireLe is { } jusqua ? $", valable jusqu’au {DernierJour(jusqua)} inclus" : string.Empty),
            }, null);
        }

        /// <summary>
        /// Les libellés de durée de l'appli (Admin › Codes promo : « Une seule facture », « Plusieurs mois », « Tant que
        /// l’abonnement dure »), tournés en fin de phrase. « Une seule facture » se dit au parent « sur le premier mois »
        /// (Min's, 05/12/2026, 4631 : « 10 % de réduction sur le premier mois »).
        /// </summary>
        public static string? Duree(CodePromoInfo lu) => lu.Duree switch
        {
            DureeCodePromo.UneFois => "sur le premier mois",
            DureeCodePromo.PlusieursMois when lu.DureeMois is { } mois && mois > 0 => $"pendant {mois} mois",
            DureeCodePromo.Toujours => "tant que l’abonnement dure",
            _ => null,
        };

        /// <summary>
        /// Le DERNIER JOUR où le code marche, à l'heure de Paris, en toutes lettres (« 31 décembre 2026 », « 1er janvier
        /// 2027 »). L'admin enregistre « valable jusqu'au » à 23:59:59 ; une fin à minuit pile (00:00) = le jour d'avant.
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
