using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// « OUI » À « PRÊTE ? » N'EST PAS UNE RÉPONSE — Mins, le 25/11/2026, signalement #72 (Adam, CE1, Français, mots
    /// contraires). Adrien écrit « Je te donne un mot, et tu me dis son contraire. Prête ? » et met « grand » au tableau sans
    /// le dire. L'élève répond « oui » (elle est prête). Adrien écrit « Oui, « petit » ! Vraiment bien, tu as trouvé tout de
    /// suite. » : il a pris le « oui » pour la réponse, a donné lui-même le contraire et a félicité. Le rapport de séance a
    /// ensuite noté « a trouvé facilement le contraire de « grand » », et l'accueil du lendemain « Tu avais trouvé « petit » ».
    ///
    /// Aucun fait ne partait : <see cref="InvitationAContinuer"/> écarte exprès le « oui » seul (à une question fermée,
    /// c'est une vraie réponse), et le juge ne voit ni nombre ni calcul. Or ici la question fermée était une question
    /// D'ATTENTE (« Prête ? », « On y va ? », « On continue ? », « Tu veux essayer un autre mot ? ») : y dire oui ne répond
    /// à aucun exercice. Même famille que #70, #71, #76, #78 (réponse non donnée, félicitée).
    ///
    /// La règle, étroite : le message de l'élève n'est QU'UN acquiescement court (« oui », « ok », « d'accord », « prête »,
    /// « vas-y »…), ET la DERNIÈRE question du DERNIER message du professeur est une question d'attente, ET ce message ne
    /// porte (balise) ni ne nomme (texte dit) une évaluation, un contrôle, une dictée, une écoute ou une lecture (elles ont
    /// leurs propres règles ; mesure du corpus réel du 25/11 : « tu te sens prête pour l'évaluation… ? »). Alors le professeur reçoit un
    /// fait : ce n'est pas une réponse, ne valide rien, lance l'exercice en disant ce qu'il faut trouver (même si c'est au
    /// tableau), puis attends. Le fait ne lit pas le tableau et ne contient aucune réponse.
    ///
    /// Branché sans toucher au builder : une réponse sans nombre passe par <see cref="FaitSansReponse"/> (comme le oui / non
    /// de #78), qui garde ses exclusions (contrôle noté, lecture des nombres). Portée : générique (tous les professeurs,
    /// toutes les matières), comme le reste du juge.
    /// </summary>
    public static partial class CalculAuTableau
    {
        /// <summary>
        /// Les mots d'un tour de parole qui ne dit rien d'autre que « oui, je suis là » : la MÊME liste que
        /// <c>InvitationAContinuer.Mots</c>, recopiée ici parce que les harnais du juge ne compilent que
        /// <c>CalculAuTableau*.cs</c> (à garder identiques).
        /// </summary>
        private const string MotsDAcquiescement =
            "vas y|vasy|va y|allez y|allez|allons y|go|c est parti|cest parti|continue|"
            + "on continue|continuons|envoie|balance|lance|dis moi|dis|je t ecoute|"
            + "je suis prete?|prete?|j attends|je t attends|a toi|"
            + "oui|ouais|ok|okay|d accord|daccord|super|parfait|tres bien|bien sur|alors|"
            + "ben|bah|euh|stp|s il te plait|merci|maintenant|donc";

        [GeneratedRegex(
            @"^(?:" + MotsDAcquiescement + @")(?:[\s,!.]+(?:" + MotsDAcquiescement + @"))*[\s,!.…]*$",
            RegexOptions.IgnoreCase)]
        private static partial Regex AcquiescementSeul();

        /// <summary>
        /// La question d'attente, une fois normalisée (minuscules, sans accents, apostrophes, tirets et virgules en espaces) :
        /// <list type="bullet">
        /// <item>« prêt(e) ? », « tu es prête ? », « es-tu prêt ? », « alors, prête ? », « prête à commencer ? », « tu es prêt
        /// pour le premier mot ? » (« à / pour » + six mots au plus) ;</item>
        /// <item>« on y va ? », « on commence ? », « c'est parti ? », « on continue ? », « on passe au mot suivant ? », « tu
        /// veux continuer ? » ;</item>
        /// <item>« encore un ? », « on en fait un autre ? », « tu veux essayer un autre mot ? », « tu veux qu'on réessaye avec un
        /// autre nombre ? », « on continue avec une autre phrase ? » (le nom, s'il y en a un, est un nom d'exercice : « une
        /// autre explication ? » n'est pas une attente), suivi au plus d'un adjectif (« un autre verbe irrégulier ») et d'un
        /// complément à préposition de cinq mots (« avec deux syllabes », « de la table de 6 », « comme ça »).</item>
        /// </list>
        /// Le prénom en apostrophe (« Prête, Adam ? ») est retiré avant. Rien d'autre dans la phrase : « On continue encore un
        /// peu : après 80, qu'est-ce qui vient ? » n'est pas une attente ; sinon, ce qui suit la DERNIÈRE virgule (« Je te donne
        /// un nouveau triangle avec d'autres nombres, prêt ? »). Un choix (« ou on arrête ? », « ou tu préfères… ») n'est jamais
        /// une attente : « ou » et « sinon » ne sont admis dans aucun complément.
        /// </summary>
        [GeneratedRegex(
            @"^(?:(?:alors|bon|ok|allez|et|donc|bien|super|parfait|tres bien|bravo|hop|maintenant)\s+)*"
            + @"(?:"
            + @"(?:(?:tu es|t es|es tu|tu te sens|vous etes|etes vous)\s+)?(?:(?:bien|fin)\s+)?prete?s?(?:\s+(?:a|pour)(?:\s+(?!ou\b|sinon\b)[\p{L}0-9]+){1,6})?"
            + @"|on y va|on commence|on demarre|on se lance|on s y met|on continue|on enchaine|on reprend|on essaie|on attaque|c est parti"
            + @"|on peut (?:commencer|y aller|continuer)|tu veux (?:commencer|continuer|qu on (?:commence|continue|y aille))"
            + @"|on passe (?:au|a la) (?:suivant|suivante|suite|prochain|prochaine|mot suivant|question suivante|calcul suivant|exercice suivant)"
            + @"|(?:(?:tu veux|on|tu)\s+)?(?:qu on\s+)?(?:continue avec\s+|en\s+)?"
            + @"(?:(?:faire|fait|fais|essayer|essaie|essaies|essaye|essayes|reessayer|reessaye|reessaie|tenter|tente)\s+)?(?:avec\s+)?(?:encore\s+)?(?:un|une)\s+autre"
            + AutreExercice
            + @"|encore (?:un|une)" + AutreExercice
            + @")$")]
        private static partial Regex QuestionDAttente();

        /// <summary>« un autre » + nom d'exercice + un adjectif au plus + un complément à préposition (cinq mots, sans « ou »).</summary>
        private const string AutreExercice =
            @"(?:\s+(?:mot|calcul|exercice|question|phrase|nombre|verbe|operation|probleme|defi|serie|essai|contraire|lettre|carte)"
            + @"(?:\s+(?!ou\b|et\b|que\b|qu\b|sinon\b)\p{L}+)?"
            + @"(?:\s+(?:avec|de|du|des|d|comme|sur|en|a|au|aux)(?:\s+(?!ou\b|sinon\b)[\p{L}0-9]+){1,5})?)?";

        /// <summary>Balises dont l'exercice a ses propres règles pour le « prêt » : évaluation, dictée, écoute, lecture.</summary>
        [GeneratedRegex(@"\[/?[A-Z_]*(?:EVALUATION|DICTEE|ECOUTE|LECTURE)[A-Z_]*")]
        private static partial Regex BaliseAvecSesRegles();

        /// <summary>
        /// Les mêmes, NOMMÉES dans le texte dit (normalisé) : « tu te sens prête pour l'évaluation… ? » (mesure du corpus réel,
        /// 25/11) ; le choix du support et le top départ d'une évaluation ont leurs propres règles (#68).
        /// </summary>
        [GeneratedRegex(@"(?<![a-z])(?:evaluation|controle|interro|interrogation|examen|dictee|brevet)s?(?![a-z])")]
        private static partial Regex ExerciceAvecSesRegles();

        /// <summary>Un bloc [BALISE]…[/BALISE] (tableau compris : ce qui y est écrit n'est pas dit), puis toute balise seule.</summary>
        [GeneratedRegex(@"\[(?<b>[A-Z][A-Z_]*)[^\]]*\][\s\S]*?\[/\k<b>\]|\[[^\]]*\]")]
        private static partial Regex Balises();

        /// <summary>Le prénom en apostrophe à la fin de la question : « Prête, Adam ? », « On y va, Test Adam ? ».</summary>
        [GeneratedRegex(@",\s*\p{Lu}[\p{L}\-]*(?:\s+\p{Lu}[\p{L}\-]*)*\s*$")]
        private static partial Regex PrenomEnApostrophe();

        /// <summary>
        /// Le fait du signalement #72, ou null : voir l'en-tête du fichier. <paramref name="messagesDuProfesseur"/> = les mêmes
        /// messages que pour le juge (le DERNIER est celui auquel l'élève répond).
        /// </summary>
        public static string? FaitApresUneAttente(IReadOnlyCollection<string?> messagesDuProfesseur, string? messageDeLEleve)
        {
            if (string.IsNullOrWhiteSpace(messageDeLEleve) || messagesDuProfesseur.Count == 0) return null;

            // Les faits entre crochets accrochés par l'application ne viennent pas de l'élève.
            var dit = Regex.Replace(Regex.Replace(messageDeLEleve, @"\[[^\]]*\]", " "), @"\s+", " ").Trim();
            var normalise = Normaliser(dit);
            if (normalise.Length == 0 || normalise.Length > 40 || !AcquiescementSeul().IsMatch(normalise)) return null;

            var dernier = messagesDuProfesseur.Last();
            if (string.IsNullOrWhiteSpace(dernier) || BaliseAvecSesRegles().IsMatch(dernier)) return null;
            if (ExerciceAvecSesRegles().IsMatch(Normaliser(Balises().Replace(dernier, " ")))) return null;
            if (DerniereQuestionDAttente(dernier) is not { } question) return null;

            var cite = dit.Replace("«", "").Replace("»", "").Trim();
            return $"[« {cite} » N'EST PAS UNE RÉPONSE À L'EXERCICE : ta dernière question était « {question} », et l'élève "
                + "ne fait qu'y répondre. Il n'a donné AUCUNE réponse : ne valide rien, ne dis ni « oui, … ! » ni « bravo », "
                + "ne donne pas la réponse à sa place et ne fais pas comme s'il l'avait trouvée. Lance maintenant l'exercice : "
                + "dis-lui clairement ce qu'il doit trouver (le mot, le calcul ou la question, même s'il est déjà écrit au "
                + "tableau), puis attends sa réponse.]";
        }

        /// <summary>
        /// La dernière question DITE du message (hors balises et tableau), si c'est une question d'attente ; null sinon.
        /// La question va du dernier « . ! ? … : » ou saut de ligne qui la précède jusqu'au dernier « ? ».
        /// </summary>
        private static string? DerniereQuestionDAttente(string message)
        {
            var texte = Balises().Replace(message, "\n").Replace('\u00A0', ' ').Replace('\u202F', ' ').Replace("*", "");
            var fin = texte.LastIndexOf('?');
            if (fin < 0) return null;

            var debut = texte.LastIndexOfAny(['.', '!', '?', '…', ':', '\n'], Math.Max(0, fin - 1)) + 1;
            if (debut > fin) return null;
            var question = Regex.Replace(texte[debut..(fin + 1)], @"\s+", " ").Trim();
            if (question.Length > 120) return null;

            var sansPrenom = Regex.Replace(PrenomEnApostrophe().Replace(question.TrimEnd('?').TrimEnd(), ""), @"\((?:e|s|es)\)", "");
            if (QuestionDAttente().IsMatch(Normaliser(sansPrenom))) return question;

            // Sinon, l'attente après la dernière virgule : « Je te donne un nouveau triangle avec d'autres nombres, prêt ? ».
            var virgule = sansPrenom.LastIndexOf(',');
            return virgule >= 0 && QuestionDAttente().IsMatch(Normaliser(sansPrenom[(virgule + 1)..])) ? question : null;
        }

        /// <summary>Minuscules, sans accents ; apostrophes, tirets, virgules et ponctuation finale en espaces.</summary>
        private static string Normaliser(string texte)
        {
            var sansAccents = new string(texte.Normalize(NormalizationForm.FormD)
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                .ToArray());
            var espaces = Regex.Replace(sansAccents.ToLowerInvariant(), @"['’\-–—,;]", " ");
            return Regex.Replace(espaces, @"\s+", " ").Trim();
        }
    }
}
