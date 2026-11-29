using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// L'ÉLÈVE NE CONNAÎT PAS ENCORE LA DATE DE SON CONTRÔLE : ON NE LA LUI
    /// REDEMANDE PLUS (signalement #101, 29/11/2026).
    ///
    /// Adam, en espagnol (Seconde puis 3e) : l'élève annonce « un examen la
    /// semaine prochaine », Lucía demande le jour, l'élève répond « No sé el
    /// día exacto » — et Lucía redemande le jour au tour suivant, puis deux
    /// tours plus tard (« dis-moi vite quel jour exactement c'est »), en
    /// disant au passage « C'est noté » alors que rien n'était enregistré
    /// ([CONTROLE_PROGRAMME] exige une date). La consigne commune disait
    /// « s'il ne sait pas encore quand, tu insistes gentiment ».
    ///
    /// LE FAIT, TENU PAR LE CODE : dès que l'élève a dit ne pas connaître la
    /// date (ou le jour, ou « quand ») d'un contrôle sur lequel le professeur
    /// venait de l'interroger, et tant qu'aucun [CONTROLE_PROGRAMME] n'a été
    /// écrit depuis, chaque tour porte <see cref="Fait"/>. Rien n'est ajouté
    /// dans les autres conversations (aucun coût).
    ///
    /// PORTÉE GÉNÉRIQUE : tous les professeurs, toutes les langues de l'élève
    /// (français, espagnol, anglais).
    /// </summary>
    public static partial class DateDeControleInconnue
    {
        /// <summary>Messages relus en remontant le fil (la séance en cours, à peu près).</summary>
        private const int Fenetre = 16;

        public const string Fait =
            "[DATE DU CONTRÔLE INCONNUE — FAIT DU CODE : l'élève t'a dit qu'il ne connaît pas encore la date "
            + "de son contrôle. NE LA LUI REDEMANDE PLUS dans cette séance, et ne dis pas que c'est noté ou "
            + "enregistré : sans date, rien ne l'est. Si tu ne l'as pas encore fait, dis-lui en une phrase "
            + "qu'il pourra l'ajouter dans « Mes contrôles » dès qu'il la connaîtra, puis reprends le cours. "
            + "S'il te donne la date de lui-même, écris alors [CONTROLE_PROGRAMME] normalement.]";

        /// <summary>
        /// Vrai si l'élève a dit (dans ce message ou plus tôt dans la fenêtre)
        /// ne pas connaître la date d'un contrôle que le professeur lui
        /// demandait, sans [CONTROLE_PROGRAMME] écrit depuis.
        /// </summary>
        /// <param name="fil">Historique, sans le message du tour.</param>
        /// <param name="contenu">Message de l'élève à ce tour.</param>
        public static bool Tient(IReadOnlyList<(string? Role, string? Contenu)> fil, string? contenu)
        {
            var messages = new List<(string? Role, string? Contenu)>(fil);

            if (!string.IsNullOrWhiteSpace(contenu))
            {
                messages.Add(("user", contenu));
            }

            var debut = Math.Max(0, messages.Count - Fenetre);

            for (var i = messages.Count - 1; i >= debut; i--)
            {
                var (role, texte) = messages[i];

                if (EstProfesseur(role))
                {
                    // Un bloc écrit APRÈS le « je ne sais pas » : la date est venue, le fait s'éteint.
                    if (texte?.Contains("[CONTROLE_PROGRAMME]", StringComparison.Ordinal) == true)
                    {
                        return false;
                    }

                    continue;
                }

                if (!EstEleve(role) || string.IsNullOrWhiteSpace(texte))
                {
                    continue;
                }

                if (NeSaitPasLaDate(texte, QuestionDeDateAvant(messages, i, debut)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// L'élève dit ne pas connaître la date. Avec <paramref name="questionDeDate"/>
        /// (le professeur venait de demander la date d'un contrôle), un simple
        /// « je sais pas » court suffit ; sinon la phrase doit nommer la date,
        /// le jour ou « quand » ET un contrôle.
        /// </summary>
        public static bool NeSaitPasLaDate(string texte, bool questionDeDate)
        {
            if (questionDeDate)
            {
                return NeSaitPasDate().IsMatch(texte)
                    || (NeSaitPasSeul().IsMatch(texte) && Mots().Count(texte) <= 8);
            }

            return NeSaitPasDate().IsMatch(texte) && MotControle().IsMatch(texte);
        }

        /// <summary>Le dernier message du professeur avant l'indice demande la date d'un contrôle.</summary>
        private static bool QuestionDeDateAvant(List<(string? Role, string? Contenu)> messages, int indice, int debut)
        {
            for (var j = indice - 1; j >= debut; j--)
            {
                if (!EstProfesseur(messages[j].Role))
                {
                    continue;
                }

                var texte = messages[j].Contenu ?? string.Empty;

                if (!QuestionDate().IsMatch(texte))
                {
                    return false;
                }

                // Le contrôle est nommé par le professeur, ou juste avant par l'élève (« tengo un examen… » →
                // « Tu sais exactement quel jour ? »).
                for (var k = j; k >= Math.Max(debut, j - 2); k--)
                {
                    if (MotControle().IsMatch(messages[k].Contenu ?? string.Empty))
                    {
                        return true;
                    }
                }

                return false;
            }

            return false;
        }

        private static bool EstProfesseur(string? role) =>
            string.Equals(role, "assistant", StringComparison.OrdinalIgnoreCase);

        private static bool EstEleve(string? role) =>
            string.Equals(role, "user", StringComparison.OrdinalIgnoreCase);

        // « je (ne) sais pas (encore) la date », « je connais pas le jour », « j'sais pas quand »,
        // « no sé el día exacto », « todavía no sé la fecha », « I don't know the date / when ».
        [GeneratedRegex(
            @"(?:\b(?:sais|sait|connais|connait|connaît)\s+pas\b|\bno\s+(?:lo\s+)?s[ée]\b|\bno\s+(?:la\s+|lo\s+)?conozco\b|\b(?:don'?t|do\s+not|dunno)\s+know\b|\b(?:don'?t|do\s+not)\s+have\b|\bpas\s+encore\s+(?:eu|re[çc]u)\b)[^.?!\n]{0,40}?\b(?:date|jour|quand|d[ií]a|fecha|cu[aá]ndo|day|when)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex NeSaitPasDate();

        // Réponse courte à la question de date : « Je sais pas », « je ne sais pas encore », « No sé », « aucune idée ».
        [GeneratedRegex(
            @"(?:\b(?:sais|sait|connais)\s+pas\b|\bno\s+(?:lo\s+)?s[ée]\b|\b(?:don'?t|do\s+not|dunno)\s+know\b|\baucune\s+id[ée]e\b|\bni\s+idea\b|\bno\s+idea\b)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex NeSaitPasSeul();

        [GeneratedRegex(
            @"\b(?:contr[ôo]les?|interros?|interrogations?|[ée]valuations?|evaluaci[óo]n|ex[áa]m(?:en|enes|ens)?|exam|prueba|test|devoir\s+sur\s+table)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex MotControle();

        [GeneratedRegex(
            @"\b(?:quel\s+jour|quelle\s+date|la\s+date|le\s+jour|quand|qu[ée]\s+d[ií]a|cu[aá]ndo|fecha|what\s+day|which\s+day|when|the\s+date)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex QuestionDate();

        [GeneratedRegex(@"\S+")]
        private static partial Regex Mots();
    }
}
