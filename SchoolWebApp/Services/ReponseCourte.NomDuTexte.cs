using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LE NOM DEMANDÉ DANS LE TEXTE DU TABLEAU — signalement #80 (Adam, 24/11/2026, CE1 / Français / compréhension). Adrien
    /// écrit au tableau « Le petit chat noir » (« Léo a un petit chat noir. Il s'appelle Minou… ») et demande « comment
    /// s'appelle le petit chat de Léo ? ». L'élève répond « Noir ». Adrien : « La réponse n'est pas tout à fait complète,
    /// mais tu as bien repéré une partie du mot ! ». « Noir » n'est pas une partie de « Minou » : l'enfant croit qu'il était
    /// presque juste.
    ///
    /// LA MÊME FAMILLE QUE LE LOT (#70 → #79) : le professeur juge sans vérifier. Ici il invente un « presque » à une
    /// réponse fausse. Le rappel des réponses courtes (<see cref="Rappel"/>) ne parlait que des réponses justes.
    ///
    /// CE QUE LE CODE PEUT VÉRIFIER, ET RIEN DE PLUS : il ne connaît pas la réponse attendue. Il sait en revanche lire les
    /// noms propres du texte au tableau, et dire si la réponse de l'élève en est un, ou un morceau (« Min », « Minous »).
    /// Le fait est donc toujours VRAI : « Noir » n'est aucun des noms du texte, ni un morceau de l'un d'eux. Le verdict
    /// reste conditionnel (« si le nom que tu attends est l'un d'eux »), parce que « comment s'appelle l'animal de Léo ? »
    /// attend « un chat », un nom commun.
    ///
    /// QUAND : une question du professeur qui demande un nom (« comment s'appelle… », « quel est le nom / le prénom de… »),
    /// hors question sur l'élève lui-même (« comment s'appelle ton chat ? ») ou sur un titre ; un texte au tableau qui donne
    /// au moins un nom (« s'appelle Minou », « se nomme », « nommé », « prénom est ») ; une réponse courte dont aucun mot
    /// n'est un nom du texte, ni proche d'un nom (faute d'orthographe, début du nom : là, « une partie du mot » peut être vrai).
    ///
    /// PORTÉE GÉNÉRIQUE : tous les professeurs, à chaque réponse courte (même chemin que <see cref="Rappel"/>).
    /// </summary>
    public static partial class ReponseCourte
    {
        /// <summary>Les derniers messages du professeur où chercher le texte au tableau.</summary>
        public const int MessagesSuivis = 6;

        [GeneratedRegex(@"\[ARDOISE\](.*?)\[/ARDOISE\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
        private static partial Regex ContenuDuTableau();

        /// <summary>Une question qui demande un nom (texte sans accents, en minuscules).</summary>
        [GeneratedRegex(
            @"\bcomment\s+(?:est-ce\s+qu['’]\s*)?(?:\w+\s+)?s['’]\s*appell?e(?:nt)?\b"
            + @"|\bs['’]\s*appell?e(?:nt)?\s+comment\b"
            + @"|\bcomment\s+(?:\w+\s+)?se\s+nomme(?:nt)?\b"
            + @"|\bquel(?:le)?s?\s+est\s+(?:le|son|leur)\s+(?:pre)?nom\b"
            + @"|\bquel\s+(?:est\s+)?(?:le\s+)?(?:pre)?nom\s+(?:de|du|des|d['’]|porte|a)\b"
            + @"|\bc['’]\s*est\s+quoi\s+(?:le|son)\s+(?:pre)?nom\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex QuestionDeNom();

        /// <summary>La question porte sur l'élève (« ton chat », « chez toi ») ou sur un titre : ce n'est pas un nom du texte.</summary>
        [GeneratedRegex(
            @"\b(?:ton|ta|tes|toi|votre|vos|titre|auteur|autrice)\b"
            + @"|\bt['’]\s*appell?es?\b"
            + @"|\btu\s+(?:as|avais|aimerais|voudrais|veux|choisirais|donnerais|connais)\b"
            + @"|\b(?:appell?e(?:nt)?|nom|prenom)\s+(?:le|la|l['’]|ce|cet|cette|du|de\s+la|de\s+l['’]|de\s+ce|de\s+cette)\s*"
            + @"(?:texte|histoire|livre|poeme|conte|album|chapitre|chanson|film)\b"
            // Un nom COMMUN est attendu : « comment s'appelle l'animal de Léo ? » (un chat), « le petit de la vache » (le veau).
            + @"|\b(?:animal|animaux|bete|metier|objet|fruit|legume|fleur|arbre|plante|outil|couleur|forme|lettre|mot|"
            + @"signe|bebe|petit\s+(?:de|du|des|d['’])|femelle|male|maison|abri|nid|instrument|jeu|sport|plat|repas|piece|meuble)\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex QuestionHorsDuTexte();

        /// <summary>Le texte DONNE un nom : « s'appelle Minou », « se nomme Léo », « nommée Lili », « son prénom est Tom ».</summary>
        [GeneratedRegex(
            @"(?:s['’]\s*appell?e(?:nt)?|se\s+nomme(?:nt)?|nomm[ée]e?s?|appel[ée]e?s?|pr[ée]nom\s+(?:est|c['’]est)|nom\s+(?:est|c['’]est))\s+(\p{Lu}[\p{L}\-]*)",
            RegexOptions.None)]
        private static partial Regex NomDonne();

        /// <summary>Un mot qui commence par une majuscule, et ce qui le précède (début de phrase ou non).</summary>
        [GeneratedRegex(@"\b\p{Lu}[\p{L}\-]*")]
        private static partial Regex MotMajuscule();

        /// <summary>Les mots qui commencent une phrase sans être des noms, et les mots outils d'une réponse.</summary>
        private static readonly HashSet<string> MotsOutils = new(StringComparer.Ordinal)
        {
            "le", "la", "les", "l", "un", "une", "des", "du", "de", "d", "au", "aux", "ce", "cet", "cette", "ces",
            "mon", "ma", "mes", "ton", "ta", "tes", "son", "sa", "ses", "notre", "nos", "votre", "vos", "leur", "leurs",
            "il", "elle", "ils", "elles", "on", "je", "j", "tu", "nous", "vous", "c", "ca", "cela", "ceci", "qui", "que",
            "qu", "quoi", "quand", "ou", "comment", "pourquoi", "combien", "quel", "quelle", "et", "mais", "donc", "or",
            "ni", "car", "puis", "alors", "ensuite", "apres", "avant", "enfin", "soudain", "hier", "aujourd", "hui",
            "demain", "tous", "toutes", "tout", "toute", "chaque", "dans", "sur", "sous", "avec", "sans", "pour", "par",
            "chez", "en", "y", "oui", "non", "voici", "voila", "est", "s", "appelle", "appellent", "nom", "prenom",
            "lis", "lisons", "lire", "texte", "question", "questions", "reponse", "titre", "a", "ne", "pas", "bien",
            "peut", "etre", "crois", "pense", "sais", "euh", "ben", "bah", "madame", "monsieur", "maitre",
            "maitresse", "trouve", "vrai", "faux", "ok", "accord", "moi", "lui", "eux", "ici", "tres", "m", "t",
        };

        /// <summary>Couleurs : « noir, c'est sa couleur, pas son nom » (attendu d'Adam).</summary>
        private static readonly HashSet<string> Couleurs = new(StringComparer.Ordinal)
        {
            "noir", "noire", "noirs", "noires", "blanc", "blanche", "blancs", "blanches", "gris", "grise", "grises",
            "roux", "rousse", "rousses", "marron", "brun", "brune", "bruns", "brunes", "jaune", "jaunes", "rouge",
            "rouges", "bleu", "bleue", "bleus", "bleues", "vert", "verte", "verts", "vertes", "orange", "rose", "roses",
            "violet", "violette", "violets", "violettes", "beige", "dore", "doree", "tigre", "tigree",
        };

        /// <summary>
        /// Le fait du tour, ou null. <paramref name="messagesDuProfesseur"/> : ses derniers messages, dans l'ordre (le
        /// tableau y est lu) ; <paramref name="dernierDuProfesseur"/> : celui qui pose la question.
        /// </summary>
        public static string? FaitNomDuTexte(
            string? messageEleve, string? dernierDuProfesseur, IReadOnlyList<string?> messagesDuProfesseur)
        {
            if (string.IsNullOrWhiteSpace(messageEleve) || string.IsNullOrWhiteSpace(dernierDuProfesseur)) return null;
            if (!Concerne(messageEleve, dernierDuProfesseur)) return null;

            // La dernière question du professeur, hors tableau.
            var horsTableau = Tableau().Replace(dernierDuProfesseur, "\n");
            var questions = Regex.Matches(horsTableau, @"[^.!?\n]*\?");
            if (questions.Count == 0) return null;
            var question = SansAccents(questions[^1].Value);
            if (!QuestionDeNom().IsMatch(question) || QuestionHorsDuTexte().IsMatch(question)) return null;

            // Le texte au tableau : ses noms donnés, et tous ses mots à majuscule qui ne sont pas des mots outils.
            var tableau = new StringBuilder();
            foreach (var message in messagesDuProfesseur.TakeLast(MessagesSuivis))
            {
                if (string.IsNullOrWhiteSpace(message)) continue;
                foreach (Match bloc in ContenuDuTableau().Matches(message)) tableau.Append(bloc.Groups[1].Value).Append('\n');
            }
            var texte = tableau.ToString();
            if (texte.Length == 0) return null;

            var donnes = NomDonne().Matches(texte).Select(m => m.Groups[1].Value).Distinct().ToList();
            if (donnes.Count == 0) return null;

            var noms = new List<string>(donnes);
            foreach (Match m in MotMajuscule().Matches(texte))
            {
                var mot = m.Value;
                if (MotsOutils.Contains(SansAccents(mot)) || noms.Contains(mot)) continue;
                noms.Add(mot);
            }

            // Les mots de la réponse (hors mots outils et faits entre crochets).
            var dit = Regex.Replace(messageEleve, @"\[[^\]]*\]", " ").Trim();
            var motsDits = Mot().Matches(dit).Select(m => m.Value).ToList();
            // Les mots repris de la question (« le chat de Léo s'appelle Noir ») ne disent rien de sa réponse.
            var motsDeLaQuestion = new HashSet<string>(Mot().Matches(question).Select(m => m.Value), StringComparer.Ordinal);
            var pleins = motsDits
                .Where(m => !MotsOutils.Contains(SansAccents(m)) && !motsDeLaQuestion.Contains(SansAccents(m)))
                .ToList();
            if (pleins.Count == 0) return null;
            if (pleins.Any(m => noms.Any(n => Proche(SansAccents(m), SansAccents(n))))) return null;

            var reponse = dit.TrimEnd('.', '!', '…', ' ');
            var motsPleins = string.Join(' ', pleins).ToLowerInvariant();
            var motsDuTexte = new HashSet<string>(Mot().Matches(texte).Select(m => SansAccents(m.Value)), StringComparer.Ordinal);
            string role;
            if (pleins.All(m => Couleurs.Contains(SansAccents(m))))
                role = $"« {motsPleins} » est une couleur : dis-lui que c'est une couleur dans le texte, pas un nom.";
            else if (pleins.All(m => motsDuTexte.Contains(SansAccents(m))))
                role = $"« {motsPleins} » est dans le texte, mais ne donne pas le nom : dis-lui ce que ce mot raconte dans le texte.";
            else
                role = "Ce n'est pas un mot du texte.";

            return $"[NOM DEMANDÉ — VÉRIFIÉ PAR L'APPLICATION : sa réponse « {reponse} » n'est aucun des noms du texte au tableau "
                + $"({string.Join(", ", noms)}), ni un morceau de l'un d'eux. Si le nom que tu attends est l'un d'eux, sa réponse "
                + "est FAUSSE : dis-le clairement dès ton premier mot (« Non, … »), sans « presque », sans « une partie du mot », "
                + $"sans « pas tout à fait complète ». {role} Puis fais-lui relire la phrase du texte qui donne le nom, sans lui "
                + "dire le nom.]";
        }

        /// <summary>
        /// Le mot de l'élève est-il ce nom, ou presque (faute, début, fin en plus) ? Là, « une partie du mot » peut être vrai :
        /// on se tait.
        /// </summary>
        private static bool Proche(string mot, string nom)
        {
            if (mot.Length == 0 || nom.Length == 0) return false;
            if (mot == nom) return true;
            if (mot.Length >= 2 && nom.StartsWith(mot, StringComparison.Ordinal)) return true;
            if (nom.Length >= 2 && mot.StartsWith(nom, StringComparison.Ordinal)) return true;
            if (mot.Length >= 3 && nom.Contains(mot, StringComparison.Ordinal)) return true;
            return Distance(mot, nom) <= (nom.Length <= 4 ? 1 : 2);
        }

        private static int Distance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (var j = 0; j <= b.Length; j++) d[0, j] = j;
            for (var i = 1; i <= a.Length; i++)
                for (var j = 1; j <= b.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }

        private static string SansAccents(string texte)
        {
            var decompose = texte.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decompose.Length);
            foreach (var c in decompose)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
