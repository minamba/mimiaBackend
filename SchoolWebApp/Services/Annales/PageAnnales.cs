using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services.AnnalesExamens
{
    /// <summary>
    /// LA PAGE OFFICIELLE DES SUJETS, LUE SANS MODÈLE (29/11/2026). « Brevet, Bac et CAP : les sujets des examens
    /// AAAA » range ses PDF sous des titres de zone (« Métropole, La Réunion, Mayotte », « Antilles et Guyane »…). On
    /// en garde les liens de MÉTROPOLE, hors versions aménagées et hors CAP.
    ///
    /// LES TITRES DE LA PAGE PEUVENT MENTIR : en 2026, le sujet de maths du brevet était rangé sous « Sciences ». Le
    /// rattachement à une épreuve se fait donc sur l'EN-TÊTE du PDF (lu ensuite), pas sur ce libellé.
    ///
    /// Tout est public et sans réseau, pour être testé.
    /// </summary>
    public static class PageAnnales
    {
        public const string Site = "https://www.education.gouv.fr";

        /// <summary>Un PDF de la page, avec le titre de sa zone et celui de son groupe (brevet, français, spécialités…).</summary>
        public sealed record Lien(string Groupe, string Zone, string Libelle, string Url)
        {
            public string NomFichier => Url[(Url.LastIndexOf('/') + 1)..];
        }

        private static readonly Regex Elements = new(
            @"<h([2-4])[^>]*>(?<titre>.*?)</h\1>|<a\s[^>]*href=""(?<href>[^""]+\.pdf)""[^>]*>(?<texte>.*?)</a>",
            RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Tous les PDF de la page, dans l'ordre, avec leur zone et leur groupe.</summary>
        public static List<Lien> Liens(string html)
        {
            var sortie = new List<Lien>();
            var groupe = string.Empty;
            var zone = string.Empty;
            var vus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Match m in Elements.Matches(html ?? string.Empty))
            {
                if (m.Groups["titre"].Success && m.Groups["titre"].Length > 0)
                {
                    var titre = Texte(m.Groups["titre"].Value);
                    if (titre.Length == 0) continue;

                    if (EstUneZone(titre)) zone = titre;
                    else
                    {
                        groupe = titre;
                        zone = string.Empty;
                    }

                    continue;
                }

                var url = Absolue(WebUtility.HtmlDecode(m.Groups["href"].Value));
                if (url is null || !vus.Add(url)) continue;

                sortie.Add(new Lien(groupe, zone, Texte(m.Groups["texte"].Value), url));
            }

            return sortie;
        }

        /// <summary>
        /// Les liens qui peuvent servir : zone de métropole, ni version aménagée (dictée aménagée, braille, gros
        /// caractères), ni CAP, ni série agricole. Le reste (série générale ou professionnelle, jour 1 ou 2) est trié
        /// au rattachement.
        /// </summary>
        public static List<Lien> Candidats(IEnumerable<Lien> liens) =>
            liens.Where(l =>
            {
                var zone = SansAccents(l.Zone);
                var tout = SansAccents($"{l.Groupe} {l.Libelle} {l.NomFichier}");
                return zone.Contains("metropole")
                    && !tout.Contains("amenage") && !tout.Contains("braille") && !tout.Contains("agricole")
                    && !tout.Contains("gros caractere") && !Regex.IsMatch(tout, @"(^|[^a-z])cap([^a-z]|$)");
            }).ToList();

        /// <summary>Une zone géographique (et non un groupe d'épreuves) : Métropole, Antilles, Amérique, Asie, centres étrangers…</summary>
        public static bool EstUneZone(string titre)
        {
            var t = SansAccents(titre);
            return t.Contains("metropole") || t.Contains("antilles") || t.Contains("guyane") || t.Contains("amerique")
                || t.Contains("asie") || t.Contains("etranger") || t.Contains("reunion") || t.Contains("polynesie")
                || t.Contains("caledonie") || t.Contains("liban") || t.Contains("afrique") || t.Contains("pondichery");
        }

        /// <summary>
        /// Une adresse absolue de education.gouv.fr. Les copies de l'Internet Archive préfixent les liens par
        /// « /web/AAAAMMJJhhmmss/ » : on revient à l'adresse d'origine (les PDF se téléchargent en direct).
        /// </summary>
        public static string? Absolue(string href)
        {
            var h = (href ?? string.Empty).Trim();
            var archive = Regex.Match(h, @"^(?:https?://web\.archive\.org)?/web/\d+[a-z_]*/(?<origine>.+)$", RegexOptions.IgnoreCase);
            if (archive.Success) h = archive.Groups["origine"].Value;

            if (h.StartsWith("//", StringComparison.Ordinal)) h = "https:" + h;
            if (h.StartsWith('/')) h = Site + h;
            if (h.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) h = "https://" + h[7..];

            return Uri.TryCreate(h, UriKind.Absolute, out var uri)
                && uri.Host.EndsWith("education.gouv.fr", StringComparison.OrdinalIgnoreCase)
                ? uri.ToString()
                : null;
        }

        /// <summary>
        /// L'adresse la plus récente de la page de l'année dans l'index de l'Internet Archive (réponse JSON du CDX :
        /// une ligne d'en-tête, puis [horodatage, adresse, statut]). Null si aucune copie.
        /// </summary>
        public static (string Url, string Horodatage)? DerniereCopie(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                (string, string)? retenue = null;

                foreach (var ligne in doc.RootElement.EnumerateArray().Skip(1))
                {
                    if (ligne.GetArrayLength() < 2) continue;
                    var horodatage = ligne[0].GetString() ?? string.Empty;
                    var url = ligne[1].GetString() ?? string.Empty;

                    // Les adresses avec paramètres (?fbclid=…) sont des doublons partagés sur les réseaux.
                    if (url.Contains('?') || horodatage.Length < 8) continue;
                    if (retenue is null || string.CompareOrdinal(horodatage, retenue.Value.Item2) > 0) retenue = (url, horodatage);
                }

                return retenue;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static string Texte(string html) =>
            Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")), @"\s+", " ").Trim();

        public static string SansAccents(string texte)
        {
            var decompose = (texte ?? string.Empty).ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sortie = new StringBuilder(decompose.Length);
            foreach (var c in decompose)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sortie.Append(c);
            }

            return sortie.ToString().Replace('-', ' ');
        }
    }
}
