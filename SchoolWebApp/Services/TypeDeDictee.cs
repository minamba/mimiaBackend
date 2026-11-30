using SchoolWebApp.Domain.Models;
using DomainMessage = SchoolWebApp.Domain.Models.Message;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// DES MOTS OU DES PHRASES — voulu par Camara le 01/11/2026.
    ///
    /// Remonté par un parent : son fils, en CP, révisait l'écriture des nombres
    /// de un à cinq ; le professeur a pris ces mots dans des phrases, qu'un
    /// enfant de CP ne sait pas encore écrire. La dictée de mots existe du CP
    /// au collège ; au lycée, une dictée est faite de phrases.
    ///
    /// Avant toute NOUVELLE dictée, le professeur pose la question avec la
    /// balise <c>[TYPE_DICTEE]</c>, l'écran affiche deux boutons, et le choix
    /// lui revient comme un FAIT accroché au message de l'élève
    /// (<c>src/lib/storage/typeDictee.js</c> — les débuts des deux faits
    /// doivent rester identiques des deux côtés).
    ///
    /// LA CONSIGNE EST DANS LE BLOC DES DICTÉES ; CE RAPPEL LA PORTE À CHAQUE
    /// TOUR. C'est la leçon de toujours (« une règle de prompt ne vaut pas un
    /// fait ») : la règle, lue une fois dans un bloc de onze mille jetons, ne
    /// pèse rien au moment où l'élève dit « on fait une dictée ».
    /// </summary>
    public static partial class TypeDeDictee
    {
        public const string Balise = "[TYPE_DICTEE]";

        /// <summary>Les débuts des deux faits écrits par l'écran.</summary>
        public const string FaitMots = "[DICTÉE DE MOTS";
        public const string FaitPhrases = "[DICTÉE DE PHRASES";

        /// <summary>
        /// UNE DICTÉE DE MOTS COMPTE DES MOTS, PAS DES LIGNES — signalement #58 d'Adam, le 21/11/2026 : au CP, le
        /// minuteur annonce « une dictée demandée maintenant fait 1 lignes » (une phrase de cinq à huit mots, voir
        /// <c>PromptsPedagogiques.LignesDeDictee</c>), et la dictée de mots se fait « un mot par ligne » : le
        /// professeur a dicté UN mot, « chat », puis « Voilà, c'était le dernier mot ». Le nombre de mots est donc
        /// donné à part, au tour même, et il l'emporte sur le nombre de lignes.
        ///
        /// Du CP au collège, à la mesure de la classe : cinq mots au CP-CE1 (un peu moins qu'une phrase de
        /// cinq à huit mots, chaque mot se dicte seul), huit du CE2 au CM2, dix au collège.
        /// </summary>
        public static int MotsDeDictee(Eleve eleve) =>
            eleve.NiveauCycle switch
            {
                "Primaire" => eleve.Age <= 7 ? 5 : 8,
                "College" => 10,
                _ => 8,
            };

        private static string ChoisieMots(Eleve eleve, int? demande) =>
            "\n\n[DICTÉE DE MOTS CHOISIE : ton message est la dictée — la question « sur ton "
            + "cahier ou au clavier ? » puis le bloc —, faite UNIQUEMENT de mots seuls, un par "
            + "ligne, chacun suivi d'un point. Aucune phrase. "
            + (demande is { } n
                ? "Elle compte EXACTEMENT " + n + " MOTS DIFFÉRENTS : c'est le nombre qu'il a "
                    + "demandé lui-même, ni un de plus, ni un de moins. "
                : "Elle compte " + MotsDeDictee(eleve) + " MOTS DIFFÉRENTS, pas un de moins : une "
                    + "dictée de mots ne suit PAS le nombre de lignes du minuteur, qui compte des "
                    + "phrases. Seule exception : s'il a demandé lui-même un nombre de mots, c'est le sien. ")
            + "Le bloc [DICTEE] part DANS CE MESSAGE, juste après ta question, pas au suivant.]";

        /// <summary>
        /// LE NOMBRE DE MOTS QU'IL A DEMANDÉ LUI-MÊME — retour d'Omar sur #58 : « dicte-moi 3 mots » doit donner
        /// 3 mots, pas les 5 du CP. La phrase « s'il a demandé lui-même un nombre de mots, c'est le sien » laissait
        /// le modèle retrouver le nombre dans l'historique ; le code le lit et le donne au tour même.
        ///
        /// Lu dans ses messages depuis la dernière dictée du professeur (et dans celui du tour), faits de l'écran
        /// retirés. De 2 à 20 : « tu me dis UN mot et je l'écris » (la phrase d'Adam) décrit le jeu, pas la
        /// longueur. Le dernier nombre dit l'emporte (« 3 mots… non, 4 mots »).
        /// </summary>
        public static int? NombreDeMotsDemande(IEnumerable<DomainMessage> historique, string? messageEleve)
        {
            var depuis = new List<string>();
            foreach (var message in historique)
            {
                var contenu = message.Contenu ?? string.Empty;
                if (message.Role == "assistant" && contenu.Contains("[DICTEE", StringComparison.Ordinal)) depuis.Clear();
                else if (message.Role == "user") depuis.Add(contenu);
            }

            if (!string.IsNullOrEmpty(messageEleve)) depuis.Add(messageEleve);

            int? lu = null;
            foreach (var texte in depuis)
            {
                foreach (System.Text.RegularExpressions.Match m in NombreDeMots().Matches(FaitsEntreCrochets().Replace(texte, " ")))
                {
                    var n = LireNombre(m.Groups["n"].Value);
                    if (n is >= 2 and <= 20) lu = n;
                }
            }

            return lu;
        }

        private static int? LireNombre(string mot) =>
            int.TryParse(mot, out var n)
                ? n
                : mot.ToLowerInvariant() switch
                {
                    "deux" => 2, "trois" => 3, "quatre" => 4, "cinq" => 5, "six" => 6, "sept" => 7, "huit" => 8,
                    "neuf" => 9, "dix" => 10, "onze" => 11, "douze" => 12, "treize" => 13, "quatorze" => 14,
                    "quinze" => 15, "seize" => 16, "vingt" => 20,
                    _ => null,
                };

        private const string ChoisiePhrases =
            "\n\n[DICTÉE DE PHRASES CHOISIE : ton message est la dictée — la question « sur "
            + "ton cahier ou au clavier ? » puis le bloc —, en phrases courtes à la mesure de "
            + "sa classe.]";

        /// <summary>Au lycée, pas de choix : une dictée est faite de phrases.</summary>
        public static bool AuChoix(Eleve eleve) =>
            !string.Equals(eleve.NiveauCycle, "Lycee", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Le rappel du tour, ou une chaîne vide (lycée, ou aucune dictée en vue).
        /// </summary>
        /// <param name="dicteeEnVue">Les consignes de la dictée sont chargées ce tour-ci.</param>
        public static string Rappel(
            Eleve eleve, bool dicteeEnVue, IEnumerable<DomainMessage> historique, string messageEleve)
        {
            if (!dicteeEnVue) return string.Empty;

            // Il remet la dictée à plus tard (« On verra la dictée après. Écris-moi une phrase… ») : aucune
            // consigne de dictée ce tour-ci, mais un fait qui dit de ne pas en lancer (#108). Le choix cliqué sur la
            // carte (fait de l'écran) l'emporte : c'est une réponse à la question, pas un refus.
            if (RemetLaDictee(messageEleve)
                && !messageEleve.Contains(FaitMots, StringComparison.Ordinal)
                && !messageEleve.Contains(FaitPhrases, StringComparison.Ordinal))
                return PasDeDicteeMaintenant;

            if (!AuChoix(eleve)) return string.Empty;

            // Le choix fait DEPUIS la dernière dictée du professeur : s'il existe,
            // le prochain message est la dictée ; sinon, c'est la question.
            string? choixEnAttente = null;
            string? typeDuBloc = null;

            foreach (var message in historique)
            {
                var contenu = message.Contenu ?? string.Empty;

                if (message.Role == "assistant" && contenu.Contains("[DICTEE", StringComparison.Ordinal))
                {
                    typeDuBloc = choixEnAttente;
                    choixEnAttente = null;
                }
                else if (message.Role == "user" && LireChoix(contenu) is { } lu)
                {
                    choixEnAttente = lu;
                }
            }

            // Le message de ce tour vient après tout l'historique.
            if (LireChoix(messageEleve) is { } duTour) choixEnAttente = duTour;

            if (choixEnAttente is not null)
            {
                return choixEnAttente == "MOTS"
                    ? ChoisieMots(eleve, NombreDeMotsDemande(historique, messageEleve))
                    : ChoisiePhrases;
            }

            var enCours = typeDuBloc switch
            {
                "MOTS" => " La dictée en cours est une dictée de MOTS.",
                "PHRASES" => " La dictée en cours est une dictée de PHRASES.",
                _ => string.Empty,
            };

            return "\n\n[DICTÉE — MOTS OU PHRASES : toute NOUVELLE dictée commence par la question « Tu "
                + "veux une dictée de mots ou une dictée de phrases ? » avec " + Balise + ", dans un "
                + "message SANS bloc de dictée et sans aucun mot de la dictée. Elle part au message "
                + "suivant, selon son choix." + enCours
                // #108 cas 2 : « Après, les mots contraires » est devenu « une dictée de mots contraires ». Une
                // nouvelle dictée ne part que s'il en demande une ; un autre exercice demandé n'en est pas une.
                + " Seulement s'il DEMANDE une dictée : un autre exercice demandé (recopier une phrase du tableau, "
                + "mots contraires à l'oral, questions…) n'est PAS une dictée, fais-le tel quel.]";
        }

        private static string? LireChoix(string? contenu)
        {
            if (string.IsNullOrEmpty(contenu)) return null;
            if (contenu.Contains(FaitMots, StringComparison.Ordinal)) return "MOTS";
            if (contenu.Contains(FaitPhrases, StringComparison.Ordinal)) return "PHRASES";

            // DÉJÀ DIT EN TOUTES LETTRES — 01/11/2026. « Je voudrais faire une
            // dictée de mots » : la question est réglée avant d'être posée. Le
            // professeur la reposait quand même, et la carte s'affichait devant
            // un enfant qui venait de répondre. Seule la forme complète compte
            // — « dictée de mots », « dictée de phrases » — pour ne rien lire
            // dans un « mot » dit en passant.
            // « Dicte-moi 3 mots », « une dictée de 5 mots » : un nombre de mots demandé, c'est une dictée de mots
            // (retour d'Omar sur #58). Hors des faits entre crochets, et seulement s'il parle de dicter.
            // SES MOTS À LUI, PAS LES FAITS DU CODE — signalement #108 (Adam, CE1, 30/11/2026) : « On verra la dictée
            // après. Écris-moi une petite phrase au tableau » recevait la liste de ses dictées archivées (titres comme
            // « Dictée de mots »), et ce titre se lisait comme son choix → « DICTÉE DE MOTS CHOISIE : ton message est la
            // dictée » → dictée lancée. Les faits entre crochets sont retirés, y compris ceux qui contiennent d'autres
            // crochets ([DICTEE_AU_TABLEAU] dans la liste). Les faits de l'écran (FaitMots / FaitPhrases) sont lus plus haut.
            var sansFaits = SansFaits(contenu);
            var mots = DicteeDeMots().IsMatch(sansFaits)
                || (DemandeDeDicter().IsMatch(sansFaits) && NombreDeMots().IsMatch(sansFaits));
            var phrases = DicteeDePhrases().IsMatch(sansFaits);
            if (mots != phrases) return mots ? "MOTS" : "PHRASES";

            return null;
        }

        [System.Text.RegularExpressions.GeneratedRegex(
            @"dict[ée]e\s+de\s+mots?\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
        private static partial System.Text.RegularExpressions.Regex DicteeDeMots();

        [System.Text.RegularExpressions.GeneratedRegex(
            @"dict[ée]e\s+de\s+phrases?\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
        private static partial System.Text.RegularExpressions.Regex DicteeDePhrases();

        /// <summary>« dicte-moi », « une dictée », « tu me dictes ».</summary>
        [System.Text.RegularExpressions.GeneratedRegex(
            @"\bdict(?:e|es|ez|er|[ée]e|[ée]es)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
        private static partial System.Text.RegularExpressions.Regex DemandeDeDicter();

        /// <summary>« 3 mots », « trois petits mots », « 4 nouveaux mots ».</summary>
        [System.Text.RegularExpressions.GeneratedRegex(
            @"(?<![\w-])(?<n>\d{1,2}|deux|trois|quatre|cinq|six|sept|huit|neuf|dix|onze|douze|treize|quatorze|quinze|seize|vingt)\s+(?:(?:petits|nouveaux|autres|vrais)\s+)?mots\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
        private static partial System.Text.RegularExpressions.Regex NombreDeMots();

        /// <summary>
        /// Le texte sans aucun fait entre crochets, crochets imbriqués compris : « [Ses dictées archivées … écris
        /// [DICTEE_AU_TABLEAU]n°[/DICTEE_AU_TABLEAU] : … « Dictée de mots » …] » disparaît en entier (la regex simple
        /// s'arrêtait au premier « ] » et laissait les titres). Un crochet fermant orphelin est gardé tel quel.
        /// </summary>
        internal static string SansFaits(string? contenu)
        {
            if (string.IsNullOrEmpty(contenu)) return string.Empty;
            var sb = new System.Text.StringBuilder(contenu.Length);
            var profondeur = 0;
            foreach (var c in contenu)
            {
                if (c == '[') { profondeur++; continue; }
                if (c == ']' && profondeur > 0)
                {
                    if (--profondeur == 0) sb.Append(' ');
                    continue;
                }
                if (profondeur == 0) sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// « On verra la dictée après », « la dictée plus tard », « pas de dictée », « pas une dictée » : il remet la
        /// dictée à plus tard ou n'en veut pas (signalement #108). Lu sur SES mots seulement (faits retirés).
        /// « Pas une dictée de phrases, une dictée de mots » nomme un type : ce n'est pas un refus.
        /// </summary>
        [System.Text.RegularExpressions.GeneratedRegex(
            @"\b(?:pas|plus)\s+(?:de|d'|une|la|cette)\s*dict[ée]e(?!s?\s+de\s+(?:mots?|phrases?)\b)"
            + @"|dict[ée]e\s+(?:apr[èe]s|plus\s+tard|tout\s+[àa]\s+l'heure|demain|une\s+autre\s+fois)"
            + @"|\bon\s+verra\s+(?:la|pour\s+la)\s+dict[ée]e",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
        private static partial System.Text.RegularExpressions.Regex DicteeRemise();

        /// <summary>Il remet la dictée à plus tard ou la refuse, dans ses propres mots de ce tour.</summary>
        internal static bool RemetLaDictee(string? messageEleve) =>
            DicteeRemise().IsMatch(SansFaits(messageEleve));

        private const string PasDeDicteeMaintenant =
            "\n\n[PAS DE DICTÉE MAINTENANT : dans ce message, il remet la dictée à plus tard ou n'en veut pas. Ne "
            + "lance AUCUNE dictée (ni bloc [DICTEE], ni question « cahier ou clavier », ni " + Balise + ") : fais "
            + "l'exercice qu'il demande.]";

        /// <summary>Les faits écrits par l'écran ou le code (« [DICTÉE DE MOTS : … un. deux. trois. …] »).</summary>
        [System.Text.RegularExpressions.GeneratedRegex(@"\[[^\]]*\]")]
        private static partial System.Text.RegularExpressions.Regex FaitsEntreCrochets();
    }
}
