using System.Text.RegularExpressions;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// IL DEMANDE UNE RÉPÉTITION ORALE : ON LA LANCE DANS CE MESSAGE — audit espagnol 2 (Mins, 30/11/2026), D7, 5e :
    /// « On peut faire de la répétition orale ? Tu me dis une petite phrase en espagnol et je la répète. » — « ¡Qué buena
    /// idea, Adam! On va faire ça : […] On commence dans un instant. » Aucune phrase à répéter, aucune cible : l'élève
    /// attend, et le micro n'a rien à juger.
    ///
    /// Le minuteur (« termine par une question ou un exercice ») ne suffisait pas, et aucune consigne d'exercice n'était
    /// chargée (DetecteurExercicesLangue ne connaissait pas « répétition orale »). Le CODE dit donc au professeur, au tour
    /// même, de lancer l'exercice, avec le format que <see cref="Voix.PrononciationEnLangue.CibleADire"/> sait lire
    /// (« Répète après moi : [ES]…[/ES] ») pour que le micro juge la phrase dite.
    ///
    /// PORTÉE : GÉNÉRIQUE LANGUES ÉTRANGÈRES (tous les professeurs de langue, via <see cref="RepetitionEnLangue.Concerne"/>),
    /// pas un professeur en particulier. Le français et les autres matières ne sont pas concernés.
    ///
    /// PRUDENT : il faut le NOM de l'exercice (« répétition », « prononciation », « m'entraîner à l'oral ») ou « une phrase /
    /// un mot à répéter », « … et je la répète ». « Tu peux répéter ? » (il demande au professeur de redire) ne compte pas.
    /// </summary>
    public static partial class DemandeDeRepetition
    {
        /// <summary>Au-delà, ce n'est plus une demande : une phrase à lui ou un texte.</summary>
        private const int MotsMax = 40;

        // « répétition (orale) », « de la prononciation », « m'entraîner à l'oral / à parler », « travailler l'accent ».
        [GeneratedRegex(
            @"(?<!\p{L})r[ée]p[ée]titions?(?!\p{L})"
            + @"|(?<!\p{L})(?:exercices?|travailler|bosser|am[ée]liorer|entra[îi]ner|pratiquer|faire)(?!\p{L})[^.?!\n]{0,25}(?<!\p{L})(?:prononciation|prononcer|accent|l['’]\s*oral)(?!\p{L})"
            + @"|(?<!\p{L})(?:une?|des|quelques)\s+(?:petite?s?\s+)?(?:mots?|phrases?)\s+(?:à|a)\s+r[ée]p[ée]ter(?!\p{L})"
            + @"|(?<!\p{L})je\s+(?:la|le|les|l['’])\s*r[ée]p[èe]te(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Exercice();

        // Une demande : « ? », un verbe qui demande, ou un impératif adressé au professeur.
        [GeneratedRegex(
            @"\?|(?<!\p{L})(?:je\s+(?:veux|voudrais|aimerais)|j['’]aimerais|on\s+(?:peut|pourrait|fait|va)|tu\s+(?:peux|veux|me)|peux[- ]tu"
            + @"|donne[- ]moi|dis[- ]moi|propose[- ]moi|fais[- ]moi|faisons|on\s+fait)(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Demande();

        // UN REFUS N'EST PAS UNE DEMANDE (audit 2, D7 v2, 🟠 d'Omar) : « Je veux pas faire de répétition, on peut faire du
        // vocabulaire ? », « Pas de répétition aujourd'hui, on fait une dictée ? », « Arrête la répétition orale… ». Négation
        // ou refus DEVANT le nom de l'exercice, dans la même proposition (voir FinDeProposition).
        [GeneratedRegex(
            @"(?<!\p{L})(?:pas|plus|jamais|sans|non|aucune?|marre|assez|stop|stopp?(?:e|es|ez|er)|arr[êe]t(?:e|es|ez|er|ons)"
            + @"|d[ée]j[àa]\s+(?:fait|faite|eu)|fini[rst]?|d[ée]teste)(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Refus();

        // Une proposition s'arrête à la ponctuation, à « mais », à « plutôt » : « je veux plus de vocabulaire, on fait de la
        // répétition orale ? » reste une demande (la négation est dans l'autre proposition).
        [GeneratedRegex(
            @"[.?!;,:\n«»""]|(?<!\p{L})(?:mais|plut[ôo]t)(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex FinDeProposition();

        /// <summary>
        /// Le texte nomme-t-il l'exercice (<paramref name="nom"/>) SANS refus ni négation devant, dans la même proposition ?
        /// Sert aussi à <see cref="DetecteurExercicesLangue"/> : un refus ne charge pas le bloc expression orale.
        /// </summary>
        public static bool NommeSansRefus(Regex nom, string? texte)
        {
            if (string.IsNullOrEmpty(texte)) return false;
            foreach (Match m in nom.Matches(texte))
            {
                var avant = texte[..m.Index];
                var coupures = FinDeProposition().Matches(avant);
                var debut = coupures.Count == 0 ? 0 : coupures[^1].Index + coupures[^1].Length;
                if (!Refus().IsMatch(avant[debut..])) return true;
            }
            return false;
        }

        [GeneratedRegex(@"\[[^\]]*\]")]
        private static partial Regex Crochets();

        [GeneratedRegex(@"\p{L}+")]
        private static partial Regex Mot();

        /// <summary>L'élève demande-t-il, dans ce message, un exercice de répétition orale (professeur de langue) ?</summary>
        public static bool Concerne(string? agentSlug, string? messageEleve)
        {
            if (!RepetitionEnLangue.Concerne(agentSlug) || string.IsNullOrWhiteSpace(messageEleve)) return false;
            var dit = Crochets().Replace(messageEleve, " ");
            if (Mot().Matches(dit).Count > MotsMax) return false;
            return NommeSansRefus(Exercice(), dit) && Demande().IsMatch(dit);
        }

        /// <summary>Le fait du tour, avec la balise de la langue du professeur (« ES », « EN »…).</summary>
        public static string Fait(string? agentSlug)
        {
            var balise = (PromptsPedagogiques.LangueDe(agentSlug) ?? "es").ToUpperInvariant();
            return "[Fait pour ce tour, pour toi seul : il te demande un exercice de RÉPÉTITION ORALE. Tu le lances DANS CE "
                + "message, tout de suite : pas de « on commence dans un instant », pas d'annonce sans exercice. Au plus une "
                + "phrase pour dire ce que vous faites, puis la PREMIÈRE phrase à répéter, courte (2 à 6 mots) et de son niveau, "
                + "écrite exactement ainsi, en français, à la fin de ton message : « Répète après moi : [" + balise + "]…[/" + balise + "] ». "
                + "Rien après elle. Une phrase à la fois : quand il l'a dite, tu la juges, puis tu donnes la suivante de la même façon.]";
        }
    }
}
