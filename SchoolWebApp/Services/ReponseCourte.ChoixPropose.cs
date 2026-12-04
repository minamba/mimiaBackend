using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LA RÉPONSE QUI REPREND UN DES CHOIX DE LA QUESTION — signalement #122 (Adam, 30/11/2026, CE1 / Français /
    /// compréhension, lot 16). Adrien écrit « Le chat de Léa » au tableau et demande « Dis-moi, Léa, c'est un garçon ou une
    /// fille ? ». L'élève répond « une fille ». Adrien : « « une fille » ne dit pas le nom, Adam ! Essaie de me dire comment
    /// s'appelle la petite fille. » — et le bilan écrit qu'il « a eu besoin d'aide pour repérer le prénom Léa ».
    ///
    /// Aucun fait du code ne partait (le fait #80 <see cref="FaitNomDuTexte"/> exige une question de nom) : le modèle a jugé
    /// une QUESTION FERMÉE comme si elle demandait un nom. Le code ne sait pas quel choix est le bon, mais il sait que la
    /// réponse est l'un des choix que le professeur a lui-même proposés : c'est une vraie réponse à SA question. Le fait le
    /// dit, et interdit de réclamer autre chose (un nom, une phrase) avant de l'avoir jugée.
    ///
    /// QUAND : la dernière question du professeur (hors tableau) finit par « A ou B ? » ; la réponse courte de l'élève,
    /// articles retirés, est exactement A ou B (articles retirés). Pas pour « oui ou non » (rien à ajouter, voir #72), ni
    /// pour une question sur le choix de l'élève lui-même (« tu veux… ou… ? », « ton cahier ou le clavier ? »).
    /// PORTÉE GÉNÉRIQUE : tous les professeurs, même chemin que <see cref="Rappel"/>.
    /// </summary>
    public static partial class ReponseCourte
    {
        /// <summary>« … A ou B ? » en fin de question : jusqu'à 3 mots de chaque côté.</summary>
        [GeneratedRegex(
            @"(?<a>(?:[\p{L}'’\-]+\s+){0,2}[\p{L}\-]+)\s*,?\s+ou\s+(?<b>(?:[\p{L}'’\-]+\s+){0,2}[\p{L}\-]+)\s*\?\s*$",
            RegexOptions.IgnoreCase)]
        private static partial Regex ChoixEnFinDeQuestion();

        /// <summary>
        /// La question propose un CHOIX D'ACTIVITÉ à l'élève (son envie, sa façon de faire) : « tu veux… », « tu préfères… »,
        /// « tu l'écris sur ton cahier ou au clavier ? », « … ou autre chose ? ». Pas de bonne réponse : pas de fait.
        /// #122 (CORRIGER d'Ismail) : un simple « tu / ton / te » ne suffit plus — « Un ballon de foot, à ton avis, il est
        /// dur ou mou ? », « Qu'est-ce que ça te dit sur le verbe, ser ou estar ? » sont des questions de CONNAISSANCE.
        /// </summary>
        [GeneratedRegex(
            @"\b(?:tu|vous)\s+(?:veux|voudrais|voulez|voudriez|pr[ée]f[èe]res|pr[ée]f[ée]rez|aimerais|aimeriez|choisis|choisissez"
            + @"|as\s+envie|avez\s+envie|as\s+(?:une\s+)?autre|avez\s+(?:une\s+)?autre)\b"
            + @"|\b(?:tu|vous)\s+(?:l['’]\s*|les\s+|la\s+|le\s+)?[ée]cri(?:s|vez)\b|\b(?:cahier|clavier)\b"
            + @"|\bautre\s+chose\b|\bquelque\s+chose\s+d['’]\s*autre\b|\b(?:une\s+)?autre\s+(?:id[ée]e|question)\b"
            + @"|\bon\s+(?:passe|continue|reprend|enchaîne|enchaine|termine|fait|la\s+laisse|le\s+laisse|change)\b"
            + @"|(?<!que\s)\b[çc]a\s+te\s+dit\s+(?:de|d['’])|\bje\s+te\s+propose\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex QuestionALEleve();

        /// <summary>Ce qui précède le premier choix sans en faire partie (« c'est », « est-ce », « plutôt »…).</summary>
        private static readonly HashSet<string> AvantLeChoix = new(StringComparer.OrdinalIgnoreCase)
        {
            "c", "est", "ce", "ces", "sont", "il", "elle", "ils", "elles", "plutot", "plutôt", "dis", "moi", "alors",
            "qu", "que", "quoi", "tu", "penses", "crois", "veux", "preferes", "préfères", "à", "a",
        };

        private static readonly HashSet<string> Articles = new(StringComparer.OrdinalIgnoreCase)
        {
            "un", "une", "le", "la", "les", "l", "des", "du", "de", "d", "au", "aux",
        };

        /// <summary>Le fait du tour, ou null.</summary>
        public static string? FaitChoixPropose(string? messageEleve, string? dernierDuProfesseur)
        {
            if (string.IsNullOrWhiteSpace(messageEleve) || string.IsNullOrWhiteSpace(dernierDuProfesseur)) return null;
            if (!Concerne(messageEleve, dernierDuProfesseur)) return null;

            var horsTableau = Tableau().Replace(dernierDuProfesseur, "\n");
            var questions = Regex.Matches(horsTableau, @"[^.!?\n]*\?");
            if (questions.Count == 0) return null;
            var m = ChoixEnFinDeQuestion().Match(questions[^1].Value);
            if (!m.Success) return null;
            // Une question à l'élève sur SON choix d'activité (« tu l'écris sur ton cahier ou au clavier ? », « tu veux… ou… ? »)
            // n'a pas de bonne réponse : pas de fait (corpus : 62 questions « A ou B ? », la plupart de ce genre). « À ton avis »,
            // « selon toi », « ça te dit… » devant une question de connaissance ne l'excluent pas (#122, CORRIGER d'Ismail).
            if (QuestionALEleve().IsMatch(questions[^1].Value)) return null;

            var a = Mots(m.Groups["a"].Value);
            // Le 1er choix commence après « c'est », « est-ce »… : on garde les mots de la fin qui ne sont pas de ce genre.
            var debut = a.FindLastIndex(w => AvantLeChoix.Contains(w));
            if (debut >= 0) a = a.Skip(debut + 1).ToList();
            var b = Mots(m.Groups["b"].Value);
            var choixA = SansArticles(a);
            var choixB = SansArticles(b);
            if (choixA.Count == 0 || choixB.Count == 0) return null;
            if (EstOuiNon(choixA) && EstOuiNon(choixB)) return null;

            var dit = Regex.Replace(messageEleve, @"\[[^\]]*\]", " ");
            var reponse = SansArticles(Mots(dit));
            if (reponse.Count == 0) return null;

            string? choisi = null;
            if (Pareil(reponse, choixA)) choisi = string.Join(' ', a);
            else if (Pareil(reponse, choixB)) choisi = string.Join(' ', b);
            if (choisi is null) return null;

            return $"[CHOIX DE TA QUESTION — VÉRIFIÉ PAR L'APPLICATION : ta question proposait deux choix, « {string.Join(' ', a)} » "
                + $"ou « {string.Join(' ', b)} ». Sa réponse « {dit.Trim().TrimEnd('.', '!', '…')} » est l'un d'eux : c'est une vraie "
                + "réponse à TA question, complète. Juge seulement si ce choix est le bon (« Oui » s'il l'est) ; ne lui reproche pas "
                + "de ne pas donner un nom, un mot du texte ou une phrase entière que ta question ne demandait pas.]";
        }

        private static List<string> Mots(string texte) =>
            Regex.Matches(texte, @"[\p{L}\-]+").Select(x => x.Value.ToLowerInvariant()).ToList();

        private static List<string> SansArticles(List<string> mots) =>
            mots.Where(w => !Articles.Contains(w)).ToList();

        private static bool Pareil(List<string> x, List<string> y) =>
            x.Select(SansAccents).SequenceEqual(y.Select(SansAccents), StringComparer.Ordinal);

        private static bool EstOuiNon(List<string> choix) =>
            choix.Count == 1 && (choix[0] == "oui" || choix[0] == "non");
    }
}
