using System.Text.RegularExpressions;

namespace SchoolWebApp.Domain.Models
{
    /// <summary>
    /// LES CONVERSIONS META, ENVOYÉES PAR LE SERVEUR — Camara, le 01/12/2026 : savoir quelle publicité a amené un essai ou
    /// un abonnement, SANS que le navigateur parle à Meta dans l'espace connecté.
    ///
    /// CE QUI PART, ET RIEN D'AUTRE (« l'identifiant seul », choix de Camara) : l'identifiant que le pixel a posé dans le
    /// navigateur (<c>_fbp</c>), celui du clic sur une publicité s'il existe (<c>_fbc</c>), et le type de navigateur
    /// (Meta l'exige pour un événement de site envoyé par serveur). Jamais le nom, l'adresse, l'IP ni rien des enfants.
    /// Et seulement pour un parent qui avait accepté la PUBLICITÉ dans le bandeau : sans ce « oui », le front n'envoie
    /// rien, et sans repère enregistré, rien ne part.
    ///
    /// DEUX ÉVÉNEMENTS : <c>StartTrial</c> quand l'essai gratuit s'ouvre, <c>Subscribe</c> quand un abonnement est ouvert
    /// après un vrai paiement. Pas les renouvellements, ni les abonnements offerts, ni les recharges.
    /// </summary>
    public static partial class ConversionsMeta
    {
        public const string Reglage = "CONVERSIONS_META";
        public const bool ActifParDefaut = false;

        public const string Essai = "StartTrial";
        public const string Abonnement = "Subscribe";

        /// <summary>Un repère non utilisé est effacé au bout de ce délai (purge quotidienne).</summary>
        public static readonly TimeSpan DureeConservation = TimeSpan.FromDays(90);

        /// <summary>Un essai « vient d'être ouvert » s'il a commencé il y a moins de ce délai (voir l'appel d'ouverture).</summary>
        public static readonly TimeSpan EssaiRecent = TimeSpan.FromMinutes(15);

        /// <summary>
        /// LE REPÈRE RELEVÉ À L'INSCRIPTION (04/12/2026, 0 StartTrial chez Meta). Le parent venu d'une publicité s'inscrit
        /// dans le navigateur intégré de Facebook / Instagram, puis CONFIRME SON ADRESSE depuis sa messagerie, qui ouvre un
        /// AUTRE navigateur : ni le « oui » du bandeau ni le cookie <c>_fbp</c> n'y sont, le front n'envoie aucun repère et
        /// rien ne part. Le serveur d'identité (auth.mimia.fr, qui reçoit les cookies de .mimia.fr) relève donc
        /// <c>_fbp</c> / <c>_fbc</c> au moment de l'inscription — ils n'existent que si le parent a dit oui à la publicité
        /// (le pixel ne se charge qu'après ce oui, et un refus les efface) — et les garde avec le compte. Ils voyagent
        /// ensuite dans le jeton d'accès, comme la case des conditions, pendant <see cref="RepereInscriptionValable"/>.
        /// </summary>
        public const string ClaimFbp = "meta_fbp";
        public const string ClaimFbc = "meta_fbc";
        public const string ClaimNavigateur = "meta_ua";
        public const string ClaimReleveLe = "meta_releve_le";

        /// <summary>Au-delà, le repère de l'inscription ne part plus dans les jetons (l'essai, lui, s'ouvre au 1er accès).</summary>
        public static readonly TimeSpan RepereInscriptionValable = TimeSpan.FromDays(7);

        /// <summary>
        /// Les claims à garder avec le compte à l'inscription, d'après les cookies reçus par auth.mimia.fr ; vide si
        /// <c>_fbp</c> manque (pas de « oui » à la publicité) ou si quelque chose est mal formé.
        /// </summary>
        public static IReadOnlyList<KeyValuePair<string, string>> ClaimsInscription(
            string? fbp, string? fbc, string? navigateurBrut, DateTime maintenantUtc)
        {
            var navigateur = Navigateur(navigateurBrut);
            if (!FbpValide(fbp) || !FbcValide(fbc) || navigateur is null) return Array.Empty<KeyValuePair<string, string>>();

            var claims = new List<KeyValuePair<string, string>>
            {
                new(ClaimFbp, fbp!),
                new(ClaimNavigateur, navigateur),
                new(ClaimReleveLe, DateTime.SpecifyKind(maintenantUtc, DateTimeKind.Utc).ToString("O")),
            };
            if (!string.IsNullOrWhiteSpace(fbc)) claims.Add(new(ClaimFbc, fbc!));
            return claims;
        }

        /// <summary>Le repère de l'inscription part-il encore dans les jetons ? (relevé il y a moins de 7 jours)</summary>
        public static bool RepereInscriptionEnCours(string? releveLe, DateTime maintenantUtc) =>
            DateTime.TryParse(releveLe, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind, out var le)
            && maintenantUtc - le.ToUniversalTime() is var age
            && age >= TimeSpan.Zero - TimeSpan.FromMinutes(5)
            && age < RepereInscriptionValable;

        /// <summary>L'identifiant de déduplication du StartTrial, le même pour le navigateur et le serveur.</summary>
        public static string IdentifiantEssai(int parentId) => $"essai-{parentId}";

        public const int LongueurMaxFbp = 200;
        public const int LongueurMaxFbc = 500;
        public const int LongueurMaxNavigateur = 500;

        // fb.1.1796092107402.932240978936900168 — version, sous-domaine, horodatage, nombre tiré au sort.
        [GeneratedRegex(@"^fb\.\d\.\d{10,16}\.\d{1,30}$")]
        private static partial Regex FormeFbp();

        // fb.1.1796092107402.IwAR… — le dernier morceau est l'identifiant du clic, lettres, chiffres, tirets.
        [GeneratedRegex(@"^fb\.\d\.\d{10,16}\.[A-Za-z0-9_\-]{1,450}$")]
        private static partial Regex FormeFbc();

        /// <summary>Un <c>_fbp</c> bien formé (sinon il n'est pas enregistré).</summary>
        public static bool FbpValide(string? fbp) => !string.IsNullOrWhiteSpace(fbp) && fbp.Length <= LongueurMaxFbp && FormeFbp().IsMatch(fbp);

        /// <summary>Un <c>_fbc</c> bien formé, ou absent.</summary>
        public static bool FbcValide(string? fbc) => string.IsNullOrWhiteSpace(fbc) || (fbc.Length <= LongueurMaxFbc && FormeFbc().IsMatch(fbc));

        /// <summary>Le type de navigateur, borné et sans caractères de contrôle.</summary>
        public static string? Navigateur(string? brut)
        {
            if (string.IsNullOrWhiteSpace(brut)) return null;
            var propre = new string(brut.Where(c => !char.IsControl(c)).ToArray()).Trim();
            return propre.Length == 0 ? null : propre[..Math.Min(propre.Length, LongueurMaxNavigateur)];
        }

        /// <summary>
        /// L'événement tel que l'API Conversions l'attend (un élément de <c>data</c>). <paramref name="identifiant"/> sert à
        /// la déduplication : Meta ne compte jamais deux fois le même (Stripe peut répéter un événement).
        /// </summary>
        public static Dictionary<string, object> Evenement(
            string nom, string identifiant, RepereMeta repere, DateTime maintenantUtc,
            decimal? valeur = null, string? devise = null, string? contenu = null)
        {
            var utilisateur = new Dictionary<string, object>
            {
                ["fbp"] = repere.Fbp,
                ["client_user_agent"] = repere.Navigateur,
            };
            if (!string.IsNullOrWhiteSpace(repere.Fbc)) utilisateur["fbc"] = repere.Fbc!;

            var evenement = new Dictionary<string, object>
            {
                ["event_name"] = nom,
                ["event_time"] = new DateTimeOffset(DateTime.SpecifyKind(maintenantUtc, DateTimeKind.Utc)).ToUnixTimeSeconds(),
                ["event_id"] = identifiant,
                ["action_source"] = "website",
                ["event_source_url"] = "https://mimia.fr/",
                ["user_data"] = utilisateur,
            };

            var donnees = new Dictionary<string, object>();
            if (valeur is decimal v)
            {
                donnees["value"] = v;
                donnees["currency"] = (devise ?? "EUR").ToUpperInvariant();
            }
            if (!string.IsNullOrWhiteSpace(contenu)) donnees["content_name"] = contenu!;
            if (donnees.Count > 0) evenement["custom_data"] = donnees;

            return evenement;
        }
    }

    /// <summary>Le repère publicitaire d'un parent (voir <see cref="ConversionsMeta"/>).</summary>
    public sealed record RepereMeta(int ParentId, string Fbp, string? Fbc, string Navigateur, DateTime ReleveLe, DateTime? EssaiEnvoyeLe);
}
