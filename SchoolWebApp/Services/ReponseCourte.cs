using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// UNE RÉPONSE COURTE SE JUGE À NEUF — signalement du 14/11/2026 (Yann) : « Le lierre, qui reste en place plusieurs
    /// années, c'est une plante annuelle ou vivace ? » — « Une plante vivace. » — « Pas tout à fait ! […] C'est donc une
    /// plante vivace, tu as raison. »
    ///
    /// LE MÊME DÉFAUT QUE LES NOMBRES (<see cref="ReponseChiffree"/>, 09/11/2026) : le professeur plaque l'ouverture de ses
    /// tours précédents avant d'avoir comparé, puis se corrige en cours de phrase. Le rappel des nombres ne partait que
    /// sur un chiffre ; « une plante vivace » n'en a pas. Celui-ci part sur toute RÉPONSE COURTE à une QUESTION du
    /// professeur, juste à côté du message : la dernière chose lue avant d'écrire.
    ///
    /// Court, non mis en cache : une fraction de centime par réponse. Sans les mots « dictée », « écoute »,
    /// « conversation » (voir DetecteurExercicesLangue).
    /// </summary>
    public static partial class ReponseCourte
    {
        public const string Rappel =
            "[SA RÉPONSE EST COURTE : juge-la à neuf. AVANT ton premier mot, compare-la à la réponse que TU attends à TA "
            + "question. Si elle est juste, ta réponse COMMENCE par « Oui » — jamais « pas tout à fait », « presque », "
            + "« non » ou « tu es sûr ? » devant une réponse juste. Si elle est fausse, dis-le clairement : « presque », "
            + "« une partie du mot » ou « pas tout à fait complète » seulement si sa réponse contient VRAIMENT un morceau de "
            + "la réponse attendue (un de ses mots, le début du mot) — un autre mot du texte ou de la question n'en est pas "
            + "un. Ne reprends pas l'ouverture de tes messages précédents.]";

        private const int MotsMax = 12;

        [GeneratedRegex(@"\p{L}+|\d+")]
        private static partial Regex Mot();

        /// <summary>Le professeur a-t-il posé une question (un « ? » hors du tableau) ?</summary>
        [GeneratedRegex(@"\[ARDOISE\].*?\[/ARDOISE\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
        private static partial Regex Tableau();

        /// <summary>Ouverture négative puis aveu dans le même message : le défaut, relevé pour le mesurer.</summary>
        [GeneratedRegex(@"^\W*(?:pas\s+tout\s+à\s+fait|pas\s+tout\s+a\s+fait|presque|pas\s+encore|non)\b", RegexOptions.IgnoreCase)]
        private static partial Regex OuvertureNegative();

        [GeneratedRegex(@"\btu\s+as\s+(?:bien\s+)?raison\b|\bc.est\s+(?:bien\s+)?(?:ça|juste|correct|exact)\b|\bbonne\s+réponse\b", RegexOptions.IgnoreCase)]
        private static partial Regex Aveu();

        /// <summary>
        /// Une réponse courte (1 à 12 mots, sans « ? ») au dernier message du professeur, qui posait une question. Les
        /// faits entre crochets que l'application accroche au message sont écartés.
        /// </summary>
        public static bool Concerne(string? messageEleve, string? dernierDuProfesseur)
        {
            if (string.IsNullOrWhiteSpace(messageEleve) || string.IsNullOrWhiteSpace(dernierDuProfesseur)) return false;
            var dit = Regex.Replace(messageEleve, @"\[[^\]]*\]", " ").Trim();
            if (dit.Length == 0 || dit.Contains('?')) return false;

            var mots = Mot().Matches(dit).Count;
            if (mots is 0 or > MotsMax) return false;

            return Tableau().Replace(dernierDuProfesseur, " ").Contains('?');
        }

        /// <summary>
        /// SA RÉPONSE, PUIS UNE QUESTION — signalement #87 (Adam, CE1, compréhension d'une histoire, 25/11/2026). « Où
        /// est-ce qu'il retrouve sa carotte ? » — « Dans sa maison » (refusé, juste) — puis « Sous une feuille. Et à la fin,
        /// il est content ou triste le lapin ? » — « Non, pas tout à fait : le lapin n'a pas perdu de feuille… ». Le « ? »
        /// de la question ajoutée coupait le rappel (<see cref="Concerne"/>) : le professeur a jugé sur sa réponse d'avant.
        /// Le jumeau sans nombre de <see cref="ReponseChiffree.SiDemande"/> (#85). Cas retenu : une PREMIÈRE PHRASE courte
        /// (1 à 12 mots) fermée par « . », « ! » ou un retour à la ligne, sans « ? », suivie d'une question.
        /// Renvoie cette première phrase (la réponse à juger), ou null.
        ///
        /// #100 (Adam, Espagnol, 29/11/2026), fusionné ici (une seule logique, un seul rappel) : « Tengo doce años. Je n'ai
        /// pas le ñ […]. Comment je fais ? », « Es la novela picaresca ¿y el Lazarillo? » (le « ¿ » ouvre la question) et
        /// « La última. Entonces hablé. Otra frase: … » (une SUITE sans « ? », trop longue pour <see cref="Concerne"/>).
        /// Message de <see cref="MotsMaxMessage"/> mots au plus ; un nombre reste à <see cref="ReponseChiffree"/> (#85).
        /// </summary>
        public static string? ReponseAvantQuestion(string? messageEleve, string? dernierDuProfesseur, bool coursDeLangue = false)
        {
            if (string.IsNullOrWhiteSpace(messageEleve) || string.IsNullOrWhiteSpace(dernierDuProfesseur)) return null;
            var dit = Regex.Replace(messageEleve, @"\[[^\]]*\]", " ").Trim();
            if (ReponseChiffree.Contient(dit)) return null;
            var motsMessage = Mot().Matches(dit).Count;
            if (motsMessage > MotsMaxMessage) return null;

            var fin = PremiereFin().Match(dit);
            if (!fin.Success || fin.Value[0] == '?') return null;
            var reponse = dit[..fin.Index].Trim();
            var reste = dit[(fin.Index + fin.Length)..];
            var question = fin.Value[0] == '¿' || reste.Contains('?') || reste.Contains('¿');
            // Une suite sans question : seulement quand l'ancien rappel (Concerne, ≤ 12 mots) ne part pas.
            if (!question && (motsMessage <= MotsMax || !Mot().IsMatch(reste))) return null;

            var mots = Mot().Matches(reponse).Count;
            if (mots is 0 or > MotsMax) return null;
            if (NonReponse().IsMatch(reponse) || DebutDeQuestion().IsMatch(reponse)) return null;

            var dernierHorsTableau = Tableau().Replace(dernierDuProfesseur, " ");
            if (!dernierHorsTableau.Contains('?')) return null;

            // #100 KO (retest du lot 5, 30/11/2026) : « Tu peux me les réécrire correctement ? » — « Me llamo Adam. Hablo
            // un poco español. Je n'ai pas le ñ […]. Comment je fais ? ». Le rappel ne citait que « Me llamo Adam » : le
            // professeur, sans « español » sous les yeux, a redemandé le ñ qui y était. Quand il a demandé de RÉÉCRIRE,
            // la réponse peut tenir en plusieurs phrases : on y joint les suivantes tant que le tout reste court.
            // #100 KO lot 8 (30/11/2026) : même message, mais après l'ACCUEIL (« Tu veux qu'on continue sur ça ? ») : pas de
            // demande de réécrire, donc seul « Me llamo Adam » était cité. En cours de langue, ses phrases dans la langue
            // forment un tout à juger : on les joint, jusqu'à la première phrase en français (« Je n'ai pas le ñ… »).
            if (DemandeDeReecrire().IsMatch(dernierHorsTableau))
                reponse = Prolonger(dit, fin, reponse, mots);
            else if (coursDeLangue)
                reponse = Prolonger(dit, fin, reponse, mots, arretAuFrancais: true);
            return reponse;
        }

        /// <summary>#100 KO lot 8 : une phrase en français (deux mots-outils français au moins) clôt les phrases dans la langue.</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:je|j['’]|tu|n['’]|pas|mon|ma|mes|sur|avec|pour|c['’]est|est|des|du|ai|suis|comment|quoi|clavier)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex MotOutilFrancais();

        private static bool EnFrancais(string phrase) => MotOutilFrancais().Matches(phrase).Count >= 2;

        /// <summary>#100 KO : joint à la réponse les phrases suivantes (ni question, ni non-réponse), <see cref="MotsMax"/> mots en tout.</summary>
        private static string Prolonger(string dit, Match fin, string reponse, int mots, bool arretAuFrancais = false)
        {
            var debut = fin.Index + fin.Length;
            while (fin.Value[0] is '.' or '!' or '\n')
            {
                var suivante = PremiereFin().Match(dit, debut);
                if (!suivante.Success || suivante.Value[0] is '?' or '¿') break;
                var phrase = dit[debut..suivante.Index].Trim();
                var n = Mot().Matches(phrase).Count;
                if (n == 0 || mots + n > MotsMax || NonReponse().IsMatch(phrase) || DebutDeQuestion().IsMatch(phrase)
                    || (arretAuFrancais && EnFrancais(phrase))) break;
                reponse = dit[..suivante.Index].Trim();
                mots += n;
                fin = suivante;
                debut = suivante.Index + suivante.Length;
            }
            return reponse;
        }

        /// <summary>#100 KO : le professeur demande de réécrire, retaper, recopier ou corriger (« Tu peux me les réécrire ? »).</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:r[ée]+cri\w*|[ée]cri(?:s|re|vez|t)\b|retap\w*|recopi\w*|corrig\w*|escrib\w*)", RegexOptions.IgnoreCase)]
        private static partial Regex DemandeDeReecrire();

        private const int MotsMaxMessage = 60;

        /// <summary>#100 : une 1re phrase qui commence comme une question (« Comment je fais », « Est-ce que »…).</summary>
        [GeneratedRegex(@"^\W*(?:est-ce\s+que|c.est\s+quoi|pourquoi|comment|peux-tu|aide|aidez|tu\s+peux)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex DebutDeQuestion();

        /// <summary>
        /// #87 v2 (Ismail) : une 1re phrase qui n'est PAS une réponse — salutation, accord, hésitation, aveu ou demande
        /// d'aide (« Bonjour. Tu peux m'aider ? », « J'ai pas compris. C'est quoi ? »). Pas de verdict à demander.
        /// </summary>
        [GeneratedRegex(@"^\W*(?:"
            + @"bonjour|bonsoir|salut|coucou|hello|merci|d.accord|ok(?:ay)?|oui\s+d.accord|attends?|euh+|hum+|bon|alors|ah|oh"
            // #100 : hola, gracias, vale, oui/non/sí/no seuls (acceptés par Ismail), bah, ben, no sé.
            + @"|hola|gracias|vale|oui|non|s[ií]|no|bah|ben|no\s+s[ée]|je\s+(?:ne\s+)?connais\s+(?:pas|rien)"
            + @"|(?:moi\s+)?(?:je\s+(?:ne\s+)?sais\s+pas|j.?sais\s+pas|chais\s+pas|sais\s+pas)"
            + @"|(?:moi\s+)?(?:j.ai\s+pas|je\s+n.ai\s+pas|j.ai\s+rien|je\s+n.ai\s+rien)\s+compris"
            + @"|je\s+(?:ne\s+)?comprends?\s+(?:pas|rien)|comprends?\s+pas"
            + @"|aide[- ]moi|tu\s+(?:peux|pourrais|veux\s+bien)\s+m.aider|aidez[- ]moi|j.ai\s+besoin\s+d.aide"
            + @"|je\s+(?:ne\s+)?(?:suis\s+pas\s+sûr|trouve\s+pas|vois\s+pas)|c.est\s+(?:dur|difficile|trop\s+dur)"
            + @")\W*(?:(?:professeur|prof|maître(?:sse)?|madame|monsieur)\W*)?$", RegexOptions.IgnoreCase)]
        private static partial Regex NonReponse();

        /// <summary>La fin de la première phrase : « . » (pas « … » ni un nombre décimal), « ! », « ? », un « ¿ » (#100) ou un retour à la ligne.</summary>
        [GeneratedRegex(@"(?<!\.)\.(?!\.|\d)|!|\?|¿|\n")]
        private static partial Regex PremiereFin();

        /// <summary>Le rappel quand la réponse courte est suivie d'une question (<see cref="ReponseAvantQuestion"/>).
        /// « Juge-la telle qu'elle est écrite » : réponse TAPÉE seulement. Venue du micro (dit au micro ou verdict de voix
        /// reçu), elle se juge au SON : un mot juste mal transcrit n'est jamais compté faux (Min's, CORRIGER d'Omar #100).</summary>
        public static string RappelAvecQuestion(string reponse, bool venuDuMicro = false, string? langue = null) =>
            "[UNE PHRASE COURTE, PUIS UNE QUESTION OU AUTRE CHOSE : « " + reponse + " ». SI cette phrase répond à la "
            + "question de TON DERNIER message, donne D'ABORD ton verdict, jugé à neuf sur elle (pas sur un tour précédent) : "
            + "si elle est juste, COMMENCE par « Oui » — jamais « pas tout à fait », « presque » ou « non » devant une "
            + "réponse juste. "
            // #100 KO lot 8 : après l'accueil, sa phrase en espagnol ne « répond » à rien, et Lucía l'ignorait.
            + (langue is null ? string.Empty
                : "Cours de " + langue + " : même si elle ne répond pas à ta question, si elle est en " + langue
                  + ", juge-la D'ABORD, en une phrase qui la cite (juste : « … : c'est juste ! » ; sinon nomme la faute). ")
            + (venuDuMicro ? string.Empty
                : "Elle est TAPÉE : juge-la TELLE QU'ELLE EST ÉCRITE ICI (lettres, accents, ñ compris) ; si elle est juste, "
                  + "ne la redemande pas. ")
            + "Si ce n'est pas une réponse (salut, il n'a pas compris, il demande de l'aide), ne juge rien. "
            + "Puis réponds au reste.]";

        /// <summary>Le professeur commence par « Pas tout à fait » puis dit « tu as raison » : à relever dans les logs.</summary>
        public static bool SeContredit(string? reponseDuProfesseur)
        {
            if (string.IsNullOrWhiteSpace(reponseDuProfesseur)) return false;
            var debut = reponseDuProfesseur.TrimStart();
            return OuvertureNegative().IsMatch(debut) && Aveu().IsMatch(debut);
        }
    }
}
