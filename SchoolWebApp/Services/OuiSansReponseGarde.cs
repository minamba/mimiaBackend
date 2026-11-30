using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// « OUI » N'EST JAMAIS LA RÉPONSE AU MOT DONNÉ — GARANTIE DU CODE — KO retest #72 lot 10 (Adam, 30/11/2026, CE1,
    /// Adrien, contraires). « Un autre contraire : joyeux. » → « oui » → « Oui, « joyeux » et « triste » vont ensemble ! »
    /// + tableau « joyeux → triste », puis le rapport « a trouvé seul le contraire de « joyeux » ». 3e retour du même bug :
    /// au lot 8, le fait du code partait et le modèle l'a ignoré (il reprend l'ouverture « Oui, … ! » de son propre
    /// message). Une consigne de plus ne tiendrait pas : le code garde la sortie.
    ///
    /// Actif SEULEMENT quand le fait nommé de <see cref="CalculAuTableau.MotDonneDuFait"/> est parti (l'élève n'a écrit
    /// qu'un acquiescement, le dernier message du prof donnait un mot sans rien demander). La réponse est retenue en
    /// entier (réponse courte, rare), puis :
    ///   - elle VALIDE (ouverture « Oui / Bravo / Super… », « vont ensemble », le contraire donné entre guillemets à côté
    ///     du mot, ou le mot rempli au tableau « joyeux → triste ») → remplacée par le message du code, qui redemande ;
    ///   - sinon elle passe telle quelle, avec la question du code à la fin si elle n'en posait aucune.
    /// </summary>
    public sealed partial class OuiSansReponseGarde(string cite, string mot, bool contraires)
    {
        private readonly StringBuilder _tampon = new();

        /// <summary>Le message du code, si la réponse du modèle a été remplacée.</summary>
        public string? Remplacement { get; private set; }

        /// <summary>Vrai si la question du code a été ajoutée à la fin.</summary>
        public bool QuestionAjoutee { get; private set; }

        public string Passer(string? fragment)
        {
            if (!string.IsNullOrEmpty(fragment)) _tampon.Append(fragment);
            return string.Empty;
        }

        public string Terminer()
        {
            var texte = _tampon.ToString();
            _tampon.Clear();
            if (Valide(texte, mot))
            {
                // Contrôle d'Ismail (v2) : les blocs de clôture ([RAPPORT], [FICHE], [FIN_SEANCE]) sont recopiés après le
                // message du code (sinon le compte rendu de fin de séance serait perdu). Jamais l'[ARDOISE] (la réponse).
                Remplacement = MessageDuCode(cite, mot, contraires);
                var cloture = string.Concat(Cloture().Matches(texte).Select(c => "\n\n" + c.Value.Trim()));
                return Remplacement + cloture;
            }
            if (Dit(texte).Contains('?')) return texte;
            QuestionAjoutee = true;
            return texte.TrimEnd() + (texte.Trim().Length == 0 ? "" : "\n\n") + Question(mot, contraires);
        }

        /// <summary>Le jeu des contraires est-il en cours (« contraire » dans les derniers messages du prof) ?</summary>
        public static bool JeuDesContraires(IEnumerable<string?> derniersMessagesDuProf) =>
            derniersMessagesDuProf.Any(m => m is not null && Normaliser(m).Contains("contraire"));

        public static string Question(string mot, bool contraires)
        {
            var m = mot.ToLower(CultureInfo.GetCultureInfo("fr-FR"));
            return contraires ? $"Quel est le contraire de « {m} » ?" : $"Quelle est ta réponse pour « {m} » ?";
        }

        public static string MessageDuCode(string cite, string mot, bool contraires)
        {
            var c = string.IsNullOrWhiteSpace(cite) ? "Oui" : char.ToUpper(cite.Trim()[0], CultureInfo.GetCultureInfo("fr-FR")) + cite.Trim()[1..];
            var m = mot.ToLower(CultureInfo.GetCultureInfo("fr-FR"));
            return $"« {c} », ce n'est pas encore une réponse pour « {m} ». {Question(mot, contraires)}";
        }

        /// <summary>La réponse valide-t-elle le « oui », ou donne-t-elle la réponse pour <paramref name="mot"/> ?</summary>
        public static bool Valide(string texte, string mot)
        {
            var dit = Dit(texte);
            var n = Normaliser(dit);
            if (Ouverture().IsMatch(n) || Eloge().IsMatch(n)) return true;

            var motN = Normaliser(mot);
            // Le contraire donné à côté du mot : une phrase dite qui cite le mot ET un autre mot entre guillemets.
            foreach (var phrase in Regex.Split(dit, @"(?<=[.!?…])\s+|\n+"))
            {
                var cites = Regex.Matches(phrase, "«\\s*([^»]+?)\\s*»").Select(x => Normaliser(x.Groups[1].Value)).ToList();
                if (cites.Contains(motN) && cites.Any(x => x.Length > 0 && x != motN)) return true;
            }

            // Le mot rempli au tableau : « joyeux → triste » (une case encore à trouver, « joyeux → ? », ne compte pas).
            foreach (Match bloc in Blocs().Matches(texte))
            {
                foreach (var ligne in bloc.Value.Split('\n'))
                {
                    var l = Regex.Match(ligne, @"^\s*[«""]?\s*(?<g>[^→=:\-<>]+?)\s*[»""]?\s*(?:→|->|=>|=|:|–|—)\s*(?<d>.*?)\s*$");
                    if (!l.Success || Normaliser(l.Groups["g"].Value) != motN) continue;
                    var droite = Regex.Replace(l.Groups["d"].Value, @"\[/?[A-Z][A-Z_]*[^\]]*\]", "");
                    if (Regex.Replace(droite, @"[?？…_.\s]", "").Length > 0) return true;
                }
            }
            return false;
        }

        /// <summary>Le texte dit : sans les blocs [BALISE]…[/BALISE] (tableau compris) ni les balises seules.</summary>
        private static string Dit(string texte) => Regex.Replace(Blocs().Replace(texte, "\n"), @"\[[^\]]*\]", " ");

        [GeneratedRegex(@"\[(?<b>[A-Z][A-Z_]*)[^\]]*\][\s\S]*?\[/\k<b>\]")]
        private static partial Regex Blocs();

        [GeneratedRegex(@"\[(?<b>RAPPORT|FICHE)\b[^\]]*\][\s\S]*?\[/\k<b>\]|\[FIN_SEANCE\]")]
        private static partial Regex Cloture();

        [GeneratedRegex(@"^(?:oh\s+)?(?:oui|ouais|bravo|super|exact|exactement|parfait|tres bien|bien joue|genial|c est ca|bonne reponse|voila|excellent|magnifique|bien vu|tout a fait|absolument|yes|top|impeccable|felicitations|waouh|wahou|formidable|incroyable)(?![a-z])")]
        private static partial Regex Ouverture();

        [GeneratedRegex(@"(?<![a-z])(?:vont (?:bien |tres bien )?ensemble|va (?:bien )?avec|bonne reponse|bien trouve|tu as trouve|tu l as trouve|c est (?:bien |tout a fait )?(?:ca|juste|exact)|bravo)(?![a-z])")]
        private static partial Regex Eloge();

        /// <summary>Minuscules, sans accents ; apostrophes, tirets et ponctuation en espaces.</summary>
        private static string Normaliser(string texte)
        {
            var sansAccents = new string(texte.Normalize(NormalizationForm.FormD)
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                .ToArray());
            var espaces = Regex.Replace(sansAccents.ToLowerInvariant(), @"['’\-–—,;:!?.…«»""*]", " ");
            return Regex.Replace(espaces, @"\s+", " ").Trim();
        }
    }
}
