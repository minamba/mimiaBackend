using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// « JE SUIS PRÊT » N'EST PAS LA RÉPONSE À LA QUESTION 1 — retest #68 d'Adam (24/11/2026, KO 1, ligne de test 294,
    /// Terminale, Physique-Chimie). Après le clic « L'ordinateur », le professeur envoie en UN message la question 1,
    /// « Dis-moi quand tu es prêt, ou réponds directement. » et [DEBUT_EVALUATION]. L'élève répond « Je suis prêt. » :
    /// le professeur enchaîne « D'accord, c'est noté. Question 2. … » — le « prêt » est noté comme réponse à la question 1.
    ///
    /// CAUSE : dès que [DEBUT_EVALUATION] est dans l'historique, le contrôle est ouvert (<see cref="LecteurEvaluation.EstOuvert"/>)
    /// et le builder joint à CHAQUE message de l'élève le rappel <see cref="Prompts.PromptsPedagogiques.MarqueurEvaluationEnCours"/> :
    /// « Tu accuses réception À L'IDENTIQUE — « d'accord », « c'est noté » — et tu poses la question suivante ». Aucune
    /// exception pour un message qui n'est pas une réponse : le modèle applique la consigne à la lettre.
    ///
    /// GARANTIE DU CODE (pas une consigne de plus) : dans l'état étroit où
    /// - le dernier [DEBUT_EVALUATION] du fil a été posé dans un message qui contient la QUESTION 1 (« Question 1 »,
    ///   « 1. », « première question »…) et pas la question 2 (contrôle à l'ordinateur, une question à la fois ; au cahier,
    ///   le sujet entier part au tableau et rien n'est à répondre ici : jamais),
    /// - depuis ce message, l'élève n'a encore rien répondu d'autre qu'une mise en route, et le professeur n'a rien dit
    ///   d'autre que la réponse de ce code,
    /// - le message de l'élève n'est QU'UNE mise en route (« je suis prêt(e) », « ok », « vas-y », « c'est parti »,
    ///   « on commence », « ready », « listo »… ; jamais « oui » seul, qui peut répondre à un vrai/faux),
    /// - et la question 1 ne contient elle-même aucun de ces mots (« Traduis : je suis prêt » attend justement « prêt »),
    /// le CODE répond, sans appeler le modèle : il redonne la question 1 et attend la vraie réponse. Rien n'est noté :
    /// le message ne contient ni « c'est noté » ni question suivante, et la vraie réponse sera la première jugée.
    ///
    /// CORRIGER Ismail (04/12) : le code n'intervient qu'UNE fois par évaluation (le message suivant va toujours au
    /// modèle) ; en cours de langue ou sur une question 1 de traduction / conjugaison / texte à compléter, un mot SEUL
    /// (« go », « vamos », « listo », « vas-y », « on y va », « commencer »…) peut être la réponse : seules les formes
    /// explicites (« je suis prêt », « I'm ready », « estoy listo », « c'est parti », « on commence ») restent au code.
    ///
    /// PORTÉE GÉNÉRIQUE : le contrôle est commun à tous les professeurs (consignes et rappel communs).
    /// COÛT : ce tour-là ne fait plus d'appel au modèle (0 jeton au lieu d'un tour complet).
    /// </summary>
    public static partial class MiseEnRouteEvaluation
    {
        /// <summary>Début fixe de la réponse du code : c'est aussi ce qui la reconnaît dans l'historique.</summary>
        public const string Ouverture = "D'accord, c'est parti !";

        /// <summary>Au-delà, la question 1 n'est pas recopiée (elle reste juste au-dessus).</summary>
        public const int LongueurMaxRecopiee = 350;

        /// <summary>
        /// La réponse du code si ce tour est une simple mise en route avant toute réponse à la question 1, sinon null.
        /// </summary>
        /// <param name="historique">Le fil AVANT le message de l'élève, du plus ancien au plus récent (« user » = élève).</param>
        /// <param name="messageEleve">Le message du tour tel que l'agent le reçoit (faits du code « [ … ] » compris).</param>
        /// <param name="matiereCode">Code de la matière de la séance (« ANGLAIS », « ESPAGNOL »…) : en cours de langue, seules
        /// les formes explicites (« je suis prêt », « I'm ready », « estoy listo »…) sont prises par le code.</param>
        public static string? Reponse(IEnumerable<(string? Role, string? Contenu)> historique, string? messageEleve, string? matiereCode = null)
        {
            var dit = DitParLEleve(messageEleve);
            if (!EstMiseEnRoute(dit)) return null;

            var fil = historique.Where(m => !string.IsNullOrWhiteSpace(m.Contenu)).ToList();

            // Le dernier message du professeur qui ouvre le contrôle, sans fermeture ni abandon après lui.
            var debut = -1;
            for (var i = fil.Count - 1; i >= 0; i--)
            {
                var (role, contenu) = fil[i];
                if (role == "user") continue;
                if (contenu!.Contains(LecteurEvaluation.Abandon, StringComparison.Ordinal)
                    || contenu.Contains("[/EVALUATION]", StringComparison.OrdinalIgnoreCase)) return null;
                if (contenu.Contains(LecteurEvaluation.Debut, StringComparison.Ordinal)) { debut = i; break; }
            }
            if (debut < 0) return null;

            // Depuis : aucun message du professeur (le code n'intervient qu'UNE fois par évaluation : après sa réponse, le
            // message suivant va toujours au modèle — CORRIGER Ismail, « vamos » répété) et rien d'autre de l'élève que
            // des mises en route.
            for (var i = debut + 1; i < fil.Count; i++)
            {
                var (role, contenu) = fil[i];
                if (role != "user" || !EstMiseEnRoute(DitParLEleve(contenu))) return null;
            }

            if (AuCahier(fil, debut)) return null;

            // La question 1, contenu des blocs d'écran compris ([ARDOISE] : le sujet au tableau).
            var question = QuestionUn(Balise().Replace(fil[debut].Contenu!, " "));
            if (question is null) return null;

            // La question elle-même contient un mot de mise en route : « prêt » peut être la réponse attendue.
            if (MotDeMiseEnRoute().IsMatch(Normaliser(question))) return null;

            // Cours de langue, ou question 1 de traduction / conjugaison / texte à compléter : un mot SEUL (« go »,
            // « vamos », « listo », « vas-y », « on y va », « commencer »…) peut être LA réponse. Seules les formes
            // explicites restent au code ; le reste va au modèle.
            if ((EstCoursDeLangue(matiereCode) || EstQuestionDeLangue(question)) && !EstMiseEnRouteExplicite(dit)) return null;

            // Recopiée seulement depuis le texte dit (hors blocs d'écran), et si elle reste courte.
            var dite = QuestionUn(Balise().Replace(Bloc().Replace(fil[debut].Contenu!, " "), " "));
            return dite is not null && dite.Length <= LongueurMaxRecopiee
                ? $"{Ouverture} Voici la question 1, j'attends ta réponse :\n\n{dite}"
                : $"{Ouverture} J'attends ta réponse à la question 1, juste au-dessus.";
        }

        /// <summary>
        /// Le message de l'élève n'est-il qu'une mise en route ? Des mots de mise en route et de politesse seulement, dont
        /// au moins un vrai mot de départ (« prêt », « ok », « vas-y »…). « oui » seul, « pas prêt », « je suis prêt, c'est
        /// 0,4 mol/L », « prêt ? c'est quoi la question » : non.
        /// </summary>
        public static bool EstMiseEnRoute(string? dit)
        {
            var n = Normaliser(dit);
            if (n.Length == 0 || n.Length > 80) return false;
            return MessageDeMiseEnRoute().IsMatch(n) && MotDeMiseEnRoute().IsMatch(n);
        }

        /// <summary>
        /// Mise en route EXPLICITE : formes qui ne peuvent pas être la réponse à une question de langue (« je suis prêt(e) »,
        /// « I'm ready », « estoy listo/a », « c'est parti », « on commence »), avec la politesse seulement. « go », « vamos »,
        /// « listo », « ok », « vas-y », « on y va », « commencer » seuls : non.
        /// </summary>
        public static bool EstMiseEnRouteExplicite(string? dit)
        {
            var n = Normaliser(dit);
            if (n.Length == 0 || n.Length > 80) return false;
            return MessageExplicite().IsMatch(n) && FormeExplicite().IsMatch(n);
        }

        /// <summary>
        /// Cours de langue (étrangère, ancienne ou français) : la réponse attendue peut être un simple mot de départ.
        /// Codes réels de la table Matiere (04/12/2026) : ANGLAIS, ESPAGNOL, FRANCAIS, AMC (LLCER anglais monde
        /// contemporain), toute spécialité LLCER_… (langues étrangères) ou LLCA_… (latin, grec), et toutes les matières
        /// des langues vivantes à interrupteur (<see cref="SchoolWebApp.Domain.Models.LanguesVivantes"/> : ALLEMAND,
        /// LLCER_ALLEMAND, ITALIEN, LLCER_ITALIEN, CHINOIS, ARABE, JAPONAIS…), pour qu'une langue allumée plus tard
        /// soit couverte sans retoucher cette liste.
        /// </summary>
        public static bool EstCoursDeLangue(string? matiereCode)
        {
            var code = matiereCode?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(code)) return false;
            return code is "ANGLAIS" or "ESPAGNOL" or "FRANCAIS" or "AMC"
                || code.StartsWith("LLCER_", StringComparison.Ordinal)
                || code.StartsWith("LLCA_", StringComparison.Ordinal)
                || SchoolWebApp.Domain.Models.LanguesVivantes.Toutes.Any(l => l.Matieres.Contains(code, StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>
        /// La question 1 est-elle une traduction, une conjugaison, un texte à compléter ou une question sur un mot (« ___ »,
        /// traduis, comment dit-on, conjugue, impératif, infinitif, complète, contraire, quel verbe, en anglais/espagnol…) ?
        /// </summary>
        public static bool EstQuestionDeLangue(string? question) =>
            question is not null && (Regex.IsMatch(question, @"_{2,}|…|\.{3}") || QuestionDeLangue().IsMatch(Normaliser(question)));

        /// <summary>Le message de l'élève sans les faits du code joints par le builder (paragraphes « [ … »).</summary>
        public static string DitParLEleve(string? message)
        {
            var texte = message ?? "";
            var fait = Regex.Match(texte, @"\r?\n\s*\[");
            return (fait.Success ? texte[..fait.Index] : texte).Trim();
        }

        /// <summary>
        /// Le texte de la question 1 dans le message du top départ (balises retirées, phrases d'invitation « dis-moi quand
        /// tu es prêt », « bon courage »… retirées), ou null s'il ne pose pas la question 1 ou s'il pose aussi la 2.
        /// </summary>
        public static string? QuestionUn(string texte)
        {
            var m = MarqueQuestionUn().Match(texte);
            if (!m.Success) return null;
            var suite = texte[m.Index..];
            if (MarqueQuestionDeux().IsMatch(suite)) return null;

            var gardees = Phrases().Split(suite)
                .Select(p => Regex.Replace(p, @"[ \t]+", " ").Trim())
                .Where(p => p.Length > 0 && !Invitation().IsMatch(Normaliser(p)))
                .ToList();
            var question = string.Join(" ", gardees).Trim();

            // Il doit rester une vraie question après le numéro (« Question 1. » seul ne pose rien).
            return Normaliser(MarqueQuestionUn().Replace(question, "", 1)).Count(char.IsLetterOrDigit) >= 8 ? question : null;
        }

        /// <summary>
        /// Le support choisi juste avant le top départ est-il le cahier ? (le fait de l'écran au clic, ou l'élève qui le
        /// dit). Au cahier, le sujet entier est au tableau : la mise en route ne se rattache à aucune question 1.
        /// </summary>
        private static bool AuCahier(List<(string? Role, string? Contenu)> fil, int debut)
        {
            for (var i = debut - 1; i >= 0 && i >= debut - 2 * LecteurEvaluation.ToursSansTopDepart; i--)
            {
                var (role, contenu) = fil[i];
                if (role != "user") continue;
                if (contenu!.Contains("[ÉVALUATION AU CAHIER", StringComparison.Ordinal)) return true;
                if (contenu.Contains("[ÉVALUATION À L'ORDINATEUR", StringComparison.Ordinal)
                    || contenu.Contains("[ÉVALUATION À L’ORDINATEUR", StringComparison.Ordinal)) return false;
                if (LecteurEvaluation.SupportDit(contenu) && Regex.IsMatch(Normaliser(contenu), @"\b(cahier|feuille|papier)\b"))
                    return true;
            }
            return false;
        }

        /// <summary>Minuscules, sans accents, apostrophes droites, ponctuation et émojis remplacés par des espaces.</summary>
        public static string Normaliser(string? texte)
        {
            var d = (texte ?? "").Replace('’', '\'').Replace('‘', '\'').ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var s = new StringBuilder(d.Length);
            foreach (var c in d)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat == UnicodeCategory.NonSpacingMark) continue;
                s.Append(char.IsLetterOrDigit(c) || c == '\'' || c == '-' ? c : ' ');
            }
            return Regex.Replace(s.ToString(), @"\s+", " ").Trim();
        }

        // Les vrais mots de départ (au moins un dans le message, aucun dans la question 1).
        private const string Depart =
            @"(?:je\s+)?(?:suis|me\s+sens)?\s*(?:fin\s+)?prete?s?|chui\s+prete?|(?:i'?m\s+|i\s+am\s+)?ready|(?:estoy\s+)?list[oa]s?"
            + @"|vas?-?\s?y|allez-?\s?y|allons-?\s?y|on\s+y\s+va|on\s+peut\s+y\s+aller|c'?est\s+parti|let'?s\s+go|go|vamos"
            + @"|(?:on\s+(?:peut\s+)?|tu\s+peux\s+)?commencer?|on\s+commence|(?:tu\s+peux\s+)?lancer?(?:\s+le\s+chrono)?"
            + @"|ok|okay|okey|d'accord|daccord|dac|quand\s+tu\s+veux|je\s+t'ecoute";

        // Les mots qui peuvent l'accompagner (politesse, interjections), jamais seuls.
        private const string Politesse =
            @"oui|ouais|yes|si|bon|alors|allez|super|top|cool|parfait|merci|c'?est\s+bon|tres\s+bien|bien|moi\s+aussi|moi|aussi"
            + @"|c'?est\s+(?:bon\s+)?pour\s+moi|maintenant|la|deja|vraiment|carrement|trop|grave|madame|monsieur|prof";

        [GeneratedRegex(@"^(?:(?:" + Depart + "|" + Politesse + @")(?:\s+|$))+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
        private static partial Regex MessageDeMiseEnRoute();

        [GeneratedRegex(@"(?<![\w'-])(?:" + Depart + @")(?![\w'-])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
        private static partial Regex MotDeMiseEnRoute();

        // Les seules formes prises par le code en cours de langue ou sur une question de langue.
        private const string Explicite =
            @"(?:je\s+)?suis\s+(?:fin\s+)?prete?s?|chui\s+prete?|i'?m\s+ready|i\s+am\s+ready|estoy\s+list[oa]s?"
            + @"|c'?est\s+parti|on\s+commence|on\s+peut\s+commencer";

        [GeneratedRegex(@"^(?:(?:" + Explicite + "|" + Politesse + @")(?:\s+|$))+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
        private static partial Regex MessageExplicite();

        [GeneratedRegex(@"(?<![\w'-])(?:" + Explicite + @")(?![\w'-])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
        private static partial Regex FormeExplicite();

        // Question de langue, lue sur le texte normalisé (minuscules, sans accents).
        [GeneratedRegex(@"\b(?:tradui\w*|traduction|translat\w*|comment\s+(?:dit-on|dit\s+on|on\s+dit|se\s+dit)|how\s+do\s+(?:you|we)\s+say"
            + @"|como\s+se\s+dice|conjug\w*|imperatif\w*|imperative|infinitif\w*|infinitive|infinitivo|participe|subjonctif|complete\w*|fill\s+in"
            + @"|contraire|synonyme|antonyme|opposite|verbe|verb|verbo|forme\s+de\s+base|base\s+form|past\s+simple|preterit\w*"
            + @"|quel\s+mot|which\s+word|what\s+word|que\s+palabra"
            + @"|en\s+(?:anglais|espagnol|allemand|italien|francais|chinois|arabe|portugais|latin|ingles|espanol|aleman|frances)"
            + @"|in\s+(?:english|spanish|german|italian|french)|al\s+(?:ingles|espanol|frances))\b",
            RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
        private static partial Regex QuestionDeLangue();

        // Phrases d'invitation du top départ, retirées de la question 1 (lues sur le texte normalisé).
        [GeneratedRegex(@"\bprete?s?\b|\bdis-moi\s+quand\b|\bquand\s+tu\s+veux\b|\breponds?\s+directement\b|\bbon\s+courage\b|\bc'?est\s+parti\b|\bchrono\b|\bje\s+ne\s+(?:t'aide|vais\s+plus)|\bplus\s+d'indice|\bon\s+commence\b|\bon\s+y\s+va\b",RegexOptions.CultureInvariant)]
        private static partial Regex Invitation();

        [GeneratedRegex(@"\b(?:question|exercice)\s*(?:n°\s*|n[o°]\.?\s*|numéro\s*)?(?:1|un|une)\b|\bQ\s?1\b|\bpremière\s+question\b|(?m)^\s*1\s*[.)]\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex MarqueQuestionUn();

        [GeneratedRegex(@"\b(?:question|exercice)\s*(?:n°\s*|n[o°]\.?\s*|numéro\s*)?(?:2|deux)\b|\bQ\s?2\b|\bdeuxième\s+question\b|(?m)^\s*2\s*[.)]\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex MarqueQuestionDeux();

        // Au moins 3 lettres : « [A]0 = 0,80 mol/L » (concentration) n'est pas une balise.
        [GeneratedRegex(@"\[/?[A-ZÉÈÀÂÎÔÛÇ_]{3,}(?:\s[^\]]*)?\]", RegexOptions.CultureInvariant)]
        private static partial Regex Balise();

        // Un bloc d'écran entier ([ARDOISE]…[/ARDOISE], [FIGURE]…) : jamais recopié à plat dans la réponse.
        [GeneratedRegex(@"\[(?<b>[A-ZÉÈÀÂÎÔÛÇ_]{3,})(?:\s[^\]]*)?\].*?\[/\k<b>\]", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
        private static partial Regex Bloc();

        [GeneratedRegex(@"(?<=[.!?…])\s+|\r?\n+", RegexOptions.CultureInvariant)]
        private static partial Regex Phrases();
    }
}
