using System.Text.RegularExpressions;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Api.Services.Paiement
{
    /// <summary>
    /// LE PARRAINAGE DANS LES MAILS ENVOYÉS À LA MAIN (Min's, 05/12/2026, tâche Mins 0540) : `{{code_parrain}}` = le code
    /// de parrainage du destinataire (créé s'il n'en a pas, par le même chemin que l'onglet « Parrainage et code promo » :
    /// `ICodesPromoRepository.CodeDeParrainageAsync`, jamais de doublon) ; `{{reduction_parrain}}` / `{{reduction_filleul}}`
    /// = les réglages lus au moment de l'envoi, « 15 % » / « 10 % » (le template écrit lui-même le « - »).
    /// Un des deux réglages à 0 (parrainage éteint) et le template emploie une de ces variables : envoi REFUSÉ.
    /// Règles pures, sans base : testées seules.
    /// </summary>
    public static class ParrainageMail
    {
        public const string CleCode = "code_parrain";
        public const string CleReductionParrain = "reduction_parrain";
        public const string CleReductionFilleul = "reduction_filleul";

        /// <summary>Le code du refus, pour l'écran.</summary>
        public const string CodeRefus = "parrainage_refuse";

        private static readonly Regex Marqueur = new(
            @"\{\{\s*(code_parrain|reduction_parrain|reduction_filleul)\s*\}\}", RegexOptions.Compiled);

        private static readonly Regex MarqueurCode = new(@"\{\{\s*code_parrain\s*\}\}", RegexOptions.Compiled);

        public const string RefusParentInconnu =
            "Ce template affiche {{code_parrain}} : il ne part qu’à l’adresse d’un parent inscrit (son code de parrainage).";

        /// <summary>Le template emploie-t-il une des 3 variables du parrainage (objet, titre ou texte) ?</summary>
        public static bool Emploie(params string?[] textes) =>
            textes.Any(t => !string.IsNullOrEmpty(t) && Marqueur.IsMatch(t));

        /// <summary>Le template emploie-t-il `{{code_parrain}}` (un code par destinataire, à créer au besoin) ?</summary>
        public static bool EmploieLeCode(params string?[] textes) =>
            textes.Any(t => !string.IsNullOrEmpty(t) && MarqueurCode.IsMatch(t));

        /// <summary>« 15 % », avec l'espace insécable des remises du code promo.</summary>
        public static string Pourcentage(int pourcentage) => pourcentage + " %";

        /// <summary>
        /// Les deux réductions, ou le refus si une des deux vaut 0 (sinon le mail annoncerait « -0 % »).
        /// </summary>
        public static (Dictionary<string, ValeurVariable>? Variables, string? Refus) Reductions(ReglagesParrainage reglages)
        {
            if (reglages.PourcentageParrain <= 0 || reglages.PourcentageFilleul <= 0)
            {
                return (null,
                    $"Le parrainage est éteint (parrain {reglages.PourcentageParrain} %, filleul {reglages.PourcentageFilleul} %) : "
                    + "ce template affiche le parrainage ({{code_parrain}}, {{reduction_parrain}}, {{reduction_filleul}}) et "
                    + "annoncerait « -0 % ». Réglez les deux pourcentages dans Codes promo › Parrainage, ou retirez ces variables.");
            }

            return (new Dictionary<string, ValeurVariable>
            {
                [CleReductionParrain] = new(Pourcentage(reglages.PourcentageParrain)),
                [CleReductionFilleul] = new(Pourcentage(reglages.PourcentageFilleul)),
            }, null);
        }

        /// <summary>Le code d'exemple de l'aperçu (l'aperçu ne crée jamais de code).</summary>
        public const string CodeExemple = "CAMILLE-7K2M";
    }
}
