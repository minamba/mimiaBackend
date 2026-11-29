using System.Text.RegularExpressions;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Api.Services
{
    public static partial class RepetitionEnLangue
    {
        /// <summary>
        /// UNE QUESTION EN ANGLAIS, UNE RÉPONSE EN FRANÇAIS — signalement #81 (Adam, 24/11/2026, CE1 / Anglais / « Se
        /// présenter ») : « What's your name? » — « Je m'appelle Adam » → « Nice to meet you, Adam! How old are you? » ;
        /// « sept ans » → « Oui, seven! Well done » ; « bleu » → « Blue, lovely! ». Chaque réponse en français était félicitée
        /// et la question suivante arrivait : l'élève n'avait jamais à parler anglais. Le juge des répétitions
        /// (<see cref="Juger"/>) ne lit que « répète / redis » et « comment on dit… » : une QUESTION posée en anglais n'était
        /// pas lue. Le code ne connaît pas la bonne réponse (son âge, sa couleur), mais il sait, sans deviner, que la réponse
        /// est en français : un mot accentué ou un mot français courant, et AUCUN mot anglais (« I live in Paris » reste au
        /// professeur ; « Adam », « Paris », « 7 » seuls ne sont d'aucune langue). Générique : tout professeur de langue
        /// (anglais seulement, faute de lexique pour les autres langues), toute question posée dans la langue.
        /// Rend le fait du tour, ou null.
        /// </summary>
        public static string? FaitReponseEnFrancais(string? agentSlug, IReadOnlyList<string?> messagesDuProfesseur, string? messageEleve)
        {
            messageEleve = SansLaMarque(messageEleve);
            if (!Concerne(agentSlug) || string.IsNullOrWhiteSpace(messageEleve) || messagesDuProfesseur.Count == 0) return null;
            var balise = PromptsPedagogiques.LangueDe(agentSlug)!.ToUpperInvariant();
            if (balise != "EN") return null;

            var dernier = messagesDuProfesseur[^1];
            if (string.IsNullOrWhiteSpace(dernier)) return null;
            var texte = Tableau().Replace(dernier, " ");
            var sansBalises = SansBalises(texte);
            // Il a lui-même permis le français (« tu peux répondre en français »), ou il demande le sens : rien à dire.
            if (FrancaisPermis().IsMatch(sansBalises) || DemandeLeSens(sansBalises)) return null;

            // Sa DERNIÈRE question doit être posée en anglais (balises ôtées, leur contenu gardé).
            var lisible = Regex.Replace(Balise().Replace(texte, m => " " + m.Groups["mot"].Value + " "), @"\[[^\]]*\]", " ");
            var questions = Regex.Matches(lisible, @"[^.!?\n]*\?");
            if (questions.Count == 0) return null;
            var question = questions[^1].Value.Trim();
            if (!QuestionAnglaise().IsMatch(question)) return null;

            var dit = Regex.Replace(messageEleve, @"\[[^\]]*\]", " ").Trim();
            if (dit.Length == 0 || dit.Contains('?')) return null;
            var mots = Mots(dit);
            if (mots.Count is 0 or > 12) return null;
            if (mots.Any(MotAnglais.Contains)) return null;
            // Un accent SEUL ne suffit pas (contrôle d'Omar, 29/11) : « Zoé », « Léa », « Inès », « Orléans » sont un prénom ou
            // une ville, une bonne réponse à « What's your name? » / « Where do you live? ». Il faut un mot français connu.
            var francais = mots.Any(m => MotFrancais.Contains(m) || TraductionAnglaise(m) is not null);
            if (!francais) return null;

            // Les mots de sa réponse qu'on sait traduire (« sept » → seven, « bleu » → blue) : une aide, pas la réponse imposée.
            var aides = mots.Select(m => (Fr: m, En: TraductionAnglaise(m))).Where(t => t.En is not null)
                .Select(t => $"« {t.Fr} » = {t.En}").Distinct().Take(3).ToList();

            return $"[Vérifié par l'application : tu lui as posé ta question en {Langues[balise]} (« {Court(question)} »), et il a répondu "
                + $"« {Court(dit)} » : c'est en FRANÇAIS, pas en {Langues[balise]}. Ce n'est pas encore la réponse attendue : ne commence ni "
                + "par « Oui », ni par « Good », ni par « Well done », ni par « Nice to meet you », ne dis pas que c'est juste, et NE POSE "
                + "PAS ta question suivante à ce tour. Sans le gronder, dis-lui qu'il a bien compris ta question, puis donne-lui le modèle "
                + $"de SA réponse en {Langues[balise]}, dans ta balise (par exemple [EN]My name is …[/EN], [EN]I am seven.[/EN], [EN]Blue.[/EN]), "
                + $"et demande-lui de la redire en {Langues[balise]}. Tu passes à la question suivante seulement quand il l'a dite en "
                + $"{Langues[balise]}."
                + (aides.Count > 0 ? " En anglais : " + string.Join(", ", aides) + "." : string.Empty)
                + SansFelicitation() + "]";
        }

        /// <summary>Le mot anglais d'un mot français de la table (« sept » → seven), s'il est différent ; sinon null.</summary>
        private static string? TraductionAnglaise(string motFrancais)
        {
            if (motFrancais.Length < 2 || Remplissage(motFrancais)) return null;
            var anglais = MotsAnglaisDe(motFrancais).Select(a => string.Join(' ', a))
                .FirstOrDefault(a => !a.Equals(motFrancais, StringComparison.Ordinal));
            return anglais;
        }

        /// <summary>Une question en anglais : un mot interrogatif ou un auxiliaire en tête, suivi d'un mot anglais.</summary>
        [GeneratedRegex(@"^\W*(?:[A-Za-z]+\s*[,!]\s*)?(?:what(?:['’]s)?|how|where|who|when|which|why|do|does|did|are|is|can|have|has|would|will)\b\s+(?:you|your|it|is|are|old|many|much|do|does|the|a|this|that|he|she|they|i|colou?r|time|day)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex QuestionAnglaise();

        [GeneratedRegex(@"\b(?:répon(?:ds|dre|dez)|dis[- ]le|dis[- ]moi|peux\s+le\s+dire|réponse)\b[^.!?]{0,20}\ben\s+français\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex FrancaisPermis();

        /// <summary>Mots anglais courants d'une réponse (minuscules, sans accent, comme <see cref="Mots"/>).</summary>
        private static readonly HashSet<string> MotAnglais = new(StringComparer.Ordinal)
        {
            "i", "im", "am", "my", "name", "names", "is", "years", "year", "old", "live", "in", "like", "love", "favourite",
            "favorite", "colour", "color", "it", "yes", "no", "have", "got", "the", "and", "too", "you", "your", "he", "she", "we",
            "they", "are", "was", "from", "with", "dog", "cat", "pet", "brother", "sister", "blue", "red", "green", "yellow",
            "black", "white", "pink", "brown", "grey", "gray", "purple", "fine", "thank", "thanks", "hello", "hi", "good",
            "one", "two", "three", "four", "five", "seven", "eight", "nine", "ten", "eleven", "twelve",
            // Mots des deux langues (couleurs) : on ne peut pas dire que c'est du français.
            "orange", "rose",
        };

        /// <summary>Mots français courants d'une réponse de présentation (minuscules, sans accent).
        /// « six » et « an » sont aussi anglais (contrôle d'Omar, 29/11) : ils ne sont ni ici ni dans <see cref="MotAnglais"/>,
        /// pour que « six » ou « an elephant » ne déclenchent rien et que « J'ai six ans » / « un an » déclenchent toujours.</summary>
        private static readonly HashSet<string> MotFrancais = new(StringComparer.Ordinal)
        {
            "je", "j", "m", "appelle", "mappelle", "suis", "ai", "ans", "oui", "non", "mon", "ma", "mes", "habite", "aime",
            "adore", "prefere", "preferee", "couleur", "chien", "chat", "frere", "soeur", "et", "c", "est", "moi", "aussi", "pas",
            "il", "elle", "nom", "au", "aux", "chez", "un", "une", "deux", "trois", "quatre", "cinq", "sept", "huit",
            "neuf", "dix", "bleu", "bleue", "rouge", "vert", "verte", "jaune", "noir", "noire", "blanc", "blanche", "gris", "marron",
            "bien", "merci", "bonjour", "salut", "ca", "va",
        };
    }
}
