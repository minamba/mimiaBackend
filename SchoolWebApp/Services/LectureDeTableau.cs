using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LIRE UN TABLEAU DE DONNÉES, JUGÉ PAR LE CODE — Minsu, le 29/11/2026, signalement #86 (Adam, CE1, « lire un
    /// tableau ») : Nora a écrit au tableau « Fruits préférés de la classe / Pomme : 5 élèves / Banane : 3 élèves /
    /// Fraise : 7 élèves » et demandé « Quel est le fruit préféré par le plus d'élèves ? ». L'élève a répondu « La pomme,
    /// c'est le plus. » et Nora a validé (« Oui, la pomme, c'est juste »). La réponse n'a pas de nombre : aucun juge ne
    /// partait (même famille que #76 « 802 > 820 » et #78). Portée GÉNÉRIQUE : tous les professeurs qui posent un tableau.
    ///
    /// Ce qui est lu, et seulement ça :
    /// <list type="bullet">
    /// <item>la DERNIÈRE question (« ? ») du DERNIER message du professeur, avec un mot interrogatif (quel, lequel, qui…)
    /// et « le/la plus » ou « le/la moins » — ni « combien », ni « en tout », ni un rang (« le deuxième ») ;</item>
    /// <item>un tableau d'au moins deux lignes « Nom : nombre » (ou « | Nom | nombre | ») au tableau de ce message ou
    /// d'un des messages juste avant ;</item>
    /// <item>une réponse qui nomme UNE SEULE ligne du tableau, sans négation.</item>
    /// </list>
    /// Si la question cite au moins deux lignes (« entre la pomme et la banane, laquelle… »), on ne compare qu'elles ; si
    /// elle n'en cite qu'une (« est-ce que la pomme est la plus aimée ? »), c'est une question fermée : pas de verdict.
    /// Égalité en tête : pas de verdict. Tout le reste : null, et le professeur juge seul comme avant.
    /// </summary>
    public static partial class LectureDeTableau
    {
        private const int LongueurMaxReponse = 90;

        [GeneratedRegex(@"\[ARDOISE\](?<c>.*?)\[/ARDOISE\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
        private static partial Regex Ardoise();

        /// <summary>« Pomme : 5 élèves », « - Banane = 3 », « **Fraise** → 7 » ; pas « Léa : 5 + 3 » (un calcul).</summary>
        [GeneratedRegex(@"^[\s\-•*·_]*(?<l>\p{L}[\p{L}'’ \-]{0,40}?)[*_]*\s*(?::|=|→|->|–|—)\s*(?<n>\d{1,6})(?![\d]|[,.]\d|\s*[+\-−–×x*/:÷=]\s*\d)")]
        private static partial Regex LigneDeuxPoints();

        // #86 (Ismail, 29/11) : un nombre suivi d'un groupe de milliers (« 1 000 », espace normale, insécable ou fine)
        // ou d'une décimale (« 3,50 », « 3.5 ») : on ne sait pas le lire.
        [GeneratedRegex(@"^\d{1,6}(?:[ \t   ]\d{3}(?!\d)|[,.]\d)")]
        private static partial Regex NombreIllisible();

        [GeneratedRegex(@"^[\s\-•*·_]*(?<l>\p{L}[\p{L}'’ \-]{0,40}?)[*_]*\s*(?::|=|→|->|–|—)\s*\d{1,6}(?:[ \t   ]\d{3}(?!\d)|[,.]\d)")]
        private static partial Regex LigneDeuxPointsIllisible();

        [GeneratedRegex(@"\b(?:quel|quelle|quels|quelles|lequel|laquelle|qui)\b")]
        private static partial Regex Interrogatif();

        // Le mot qui suit « le/la plus|moins » : « de / d' », rien (« qui en a le plus ? ») ou un adjectif de la liste blanche.
        [GeneratedRegex(@"\b(?:le|la|l')\s*(?<sens>plus|moins)\b(?:\s*(?<suite>d'|\p{L}+))?")]
        private static partial Regex Superlatif();

        [GeneratedRegex(@"\b(?:combien|en tout|au total|ensemble|deuxieme|second|seconde|troisieme|2e|3e|apres|avant)\b")]
        private static partial Regex HorsSujet();

        /// <summary>
        /// Signalement #86 v2 (Ismail) : seuls ces adjectifs ont un sens sûr par rapport au nombre du tableau. Alignés : le plus X
        /// = le plus grand nombre. Inverses : le plus X = le plus petit nombre (« le plus léger » = le moins de kilos). Tout autre
        /// mot (rapide, lent, vite, vieux, chaud…) : pas de verdict, car le sens dépend de ce que mesure le tableau (temps ou vitesse).
        /// </summary>
        [GeneratedRegex(@"^(?:aimee?s?|choisie?s?|preferee?s?|vendue?s?|votee?s?|grande?s?|haute?s?|gros|grosses?|lourde?s?|longs?|longues?|chers?|cheres?|nombreux|nombreuses?|elevee?s?)$")]
        private static partial Regex AdjectifAligne();

        [GeneratedRegex(@"^(?:petite?s?|faibles?|bas|basses?|legers?|legeres?|courte?s?|jeunes?|froide?s?)$")]
        private static partial Regex AdjectifInverse();

        [GeneratedRegex(@"\b(?:pas|non|ni|jamais)\b|\bn'")]
        private static partial Regex Negation();

        private static readonly HashSet<string> PasUneLigne = new(StringComparer.Ordinal)
        {
            "total", "en tout", "somme", "nombre", "question", "reponse", "resultat", "calcul",
        };

        private static readonly HashSet<string> Articles = new(StringComparer.Ordinal)
        {
            "le", "la", "les", "l", "un", "une", "des", "du", "de",
        };

        private sealed record Ligne(string Nom, string[] Mots, int Valeur);

        /// <summary>Le verdict, ou null dès que la question, le tableau ou la réponse ne se lisent pas sans doute.</summary>
        public static CalculAuTableau.Verdict? Juger(IEnumerable<string?> messagesDuProfesseur, string? messageDeLEleve)
        {
            if (string.IsNullOrWhiteSpace(messageDeLEleve)) return null;
            var reponse = Regex.Replace(messageDeLEleve, @"\[[^\]]*\]", " ").Trim();
            if (reponse.Length == 0 || reponse.Length > LongueurMaxReponse) return null;

            var messages = messagesDuProfesseur.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m!).ToList();
            if (messages.Count == 0) return null;

            var question = DerniereQuestion(messages[^1]);
            if (question is null) return null;
            var q = Normaliser(question);
            if (!Interrogatif().IsMatch(q) || HorsSujet().IsMatch(q)) return null;
            var sup = Superlatif().Match(q);
            if (!sup.Success) return null;
            var suite = sup.Groups["suite"].Value;
            bool inverse;
            if (suite.Length == 0 || suite is "d'" or "de" || AdjectifAligne().IsMatch(suite)) inverse = false;
            else if (AdjectifInverse().IsMatch(suite)) inverse = true;
            else return null;
            var auPlus = (sup.Groups["sens"].Value == "plus") != inverse;

            var lignes = DernierTableau(messages);
            if (lignes is null) return null;

            // Les lignes que la question cite : au moins deux = on ne compare qu'elles ; une seule = question fermée.
            var motsQuestion = Mots(q);
            var citees = lignes.Where(l => Contient(motsQuestion, l.Mots)).ToList();
            if (citees.Count == 1) return null;
            var candidates = citees.Count >= 2 ? citees : lignes;

            var cible = auPlus ? candidates.Max(l => l.Valeur) : candidates.Min(l => l.Valeur);
            var enTete = candidates.Where(l => l.Valeur == cible).ToList();
            if (enTete.Count != 1) return null;
            var attendue = enTete[0];

            var r = Normaliser(reponse);
            if (Negation().IsMatch(r)) return null;
            var motsReponse = Mots(r);
            var nommees = lignes.Where(l => Contient(motsReponse, l.Mots)).ToList();
            if (nommees.Count != 1) return null;
            var donnee = nommees[0];

            var valeurs = string.Join(", ", candidates.Take(candidates.Count - 1).Select(l => l.Valeur.ToString(CultureInfo.InvariantCulture)))
                + " et " + candidates[^1].Valeur.ToString(CultureInfo.InvariantCulture);
            var sens = auPlus ? "le plus grand" : "le plus petit";

            return new CalculAuTableau.Verdict(
                question.Trim(),
                $"{attendue.Nom} ({attendue.Valeur.ToString(CultureInfo.InvariantCulture)} d'après le tableau)",
                $"{donnee.Nom} ({donnee.Valeur.ToString(CultureInfo.InvariantCulture)} d'après le tableau)",
                donnee == attendue ? CalculAuTableau.Jugement.Juste : CalculAuTableau.Jugement.Faux)
            {
                Indice = donnee == attendue
                    ? null
                    : $"Fais-lui relire et comparer les nombres du tableau ({valeurs}) : lequel est {sens} ? Ne lui dis pas quelle ligne c'est.",
            };
        }

        /// <summary>La phrase qui finit au dernier « ? » du message, rien s'il n'y en a pas.</summary>
        private static string? DerniereQuestion(string message)
        {
            var texte = Regex.Replace(message, @"\[/?[A-Z_]+\]", "\n");
            var fin = texte.LastIndexOf('?');
            if (fin < 0) return null;

            // Une autre question après (« … le plus d'élèves ? Tu veux un indice ? ») : déjà couvert, on prend la dernière.
            var debut = texte.LastIndexOfAny(['.', '!', '?', '\n', ':'], Math.Max(0, fin - 1));
            // « : » ouvre souvent la question (« Question : quel fruit… ? ») ; sans mot interrogatif après, on remonte encore.
            var phrase = texte[(debut + 1)..(fin + 1)];
            if (debut > 0 && texte[debut] == ':' && !Interrogatif().IsMatch(Normaliser(phrase)))
            {
                var debut2 = texte.LastIndexOfAny(['.', '!', '?', '\n'], debut - 1);
                phrase = texte[(debut2 + 1)..(fin + 1)];
            }
            return phrase;
        }

        /// <summary>Le tableau le plus récent (message du professeur le plus récent qui en porte un), null sinon.</summary>
        private static List<Ligne>? DernierTableau(IReadOnlyList<string> messages)
        {
            for (var i = messages.Count - 1; i >= 0; i--)
            {
                if (i < messages.Count - 1 && messages[i + 1].Contains("[TABLEAU_EFFACE]", StringComparison.OrdinalIgnoreCase)) return null;

                var ardoises = Ardoise().Matches(messages[i]).Select(m => m.Groups["c"].Value).ToList();
                var source = ardoises.Count > 0 ? string.Join("\n", ardoises) : messages[i];
                var lignes = Lignes(source);
                if (lignes is null) return null;
                if (lignes.Count >= 2) return lignes;
            }
            return null;
        }

        /// <summary>Les lignes « Nom : nombre » ; null si deux lignes portent le même nom (on ne sait pas lire).</summary>
        private static List<Ligne>? Lignes(string texte)
        {
            var lignes = new List<Ligne>();
            foreach (var brut in Regex.Split(texte, @"\r?\n|\s/\s|;"))
            {
                string? nom = null;
                int valeur = 0;
                var illisible = false;

                var segment = brut.Trim();
                // #86 KO au retest (29/11) : « Chat         | 4 kg », colonnes sans barre en début de ligne, se lit aussi.
                if (segment.Contains('|'))
                {
                    var cellules = segment.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    if (cellules.Length == 2 && Regex.IsMatch(cellules[0], @"^\p{L}[\p{L}'’ \-]{0,40}$"))
                    {
                        if (NombreIllisible().IsMatch(cellules[1]))
                        {
                            nom = cellules[0];
                            illisible = true;
                        }
                        else if (Regex.Match(cellules[1], @"^(?<n>\d{1,6})(?![\d]|[,.]\d)") is { Success: true } mc)
                        {
                            nom = cellules[0];
                            valeur = int.Parse(mc.Groups["n"].Value, CultureInfo.InvariantCulture);
                        }
                    }
                }
                if (nom is null && LigneDeuxPointsIllisible().Match(segment) is { Success: true } mi)
                {
                    nom = mi.Groups["l"].Value.Trim();
                    illisible = true;
                }
                else if (nom is null && LigneDeuxPoints().Match(segment) is { Success: true } m)
                {
                    nom = m.Groups["l"].Value.Trim();
                    valeur = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
                }

                if (nom is null) continue;
                var mots = Mots(Normaliser(nom)).SkipWhile(Articles.Contains).ToArray();
                if (mots.Length == 0 || PasUneLigne.Contains(string.Join(" ", mots))) continue;
                // #86 (Ismail, 29/11) : « 1 000 kg », « 3,50 € » : on ne lit pas ces nombres → tout le tableau est illisible, pas de verdict.
                if (illisible) return null;
                if (lignes.Any(l => l.Mots.SequenceEqual(mots))) return null;
                lignes.Add(new Ligne(nom, mots, valeur));
            }
            return lignes;
        }

        private static bool Contient(string[] mots, string[] sequence)
        {
            for (var i = 0; i + sequence.Length <= mots.Length; i++)
            {
                if (mots.AsSpan(i, sequence.Length).SequenceEqual(sequence)) return true;
            }
            return false;
        }

        /// <summary>Les mots, au singulier grossier (« fraises » → « fraise », « choux » → « chou »).</summary>
        private static string[] Mots(string normalise) =>
            Regex.Matches(normalise, @"\p{L}+")
                .Select(m => m.Value.Length > 3 && (m.Value.EndsWith('s') || m.Value.EndsWith('x')) ? m.Value[..^1] : m.Value)
                .ToArray();

        /// <summary>Minuscules, sans accents, apostrophe droite.</summary>
        private static string Normaliser(string texte)
        {
            var d = texte.ToLowerInvariant().Replace('’', '\'').Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (var c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
