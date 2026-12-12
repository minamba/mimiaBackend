using System.Globalization;

namespace SchoolWebApp.Domain.Models
{
    /// <summary>
    /// LE THÈME SAISI PAR L'ÉCRAN OU PAR L'API (Min's, 12/12/2026, 7066) : texte libre, un thème nouveau est créé
    /// implicitement. Pour ne pas couper un groupe en deux (« noël » / « Noël »), une saisie qui ne diffère d'un
    /// thème existant que par la casse, les accents ou les espaces reprend l'écriture existante.
    /// Vide ou « Autres » = pas de thème (groupe « Autres »).
    /// </summary>
    public static class ThemeModele
    {
        public const int LongueurMax = 60;

        public const string Autres = "Autres";

        /// <summary>null = rien envoyé (inchangé) ; "" = « Autres » ; sinon le thème à enregistrer.</summary>
        public static string? Aligner(string? saisie, IEnumerable<string?> existants)
        {
            if (saisie is null) return null;
            var propre = string.Join(' ', saisie.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (propre.Length == 0 || Pareil(propre, Autres)) return string.Empty;

            return existants
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t!.Trim())
                .FirstOrDefault(t => Pareil(t, propre)) ?? propre;
        }

        // Sans dépendre de la culture du serveur (conteneur en mode « invariant ») : NFD puis on retire les accents.
        private static bool Pareil(string a, string b) => Cle(a) == Cle(b);

        private static string Cle(string t) => new string(string.Join(' ', t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .ToArray()).ToLowerInvariant();
    }
}
