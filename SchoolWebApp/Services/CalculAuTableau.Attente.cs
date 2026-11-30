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
    ///
    /// v2 (CORRIGER d'Omar sur la v1, 25/11/2026) :
    /// <list type="bullet">
    /// <item>le fait est VRAI dans tous les contextes : une question d'attente vient aussi avant une explication, une histoire
    /// ou une lecture (« Je vais t'expliquer ce qu'est un nom commun. Prête ? »). Il ne dit plus « lance l'exercice », mais
    /// « fais ce que tu as annoncé » (un exercice : le poser en entier ; une explication : la continuer). Il reprend tout ce
    /// que disait <c>InvitationAContinuer.Rappel</c>, que le builder n'envoie plus quand ce fait part (else-if) ;</item>
    /// <item>le choix du support d'une évaluation est fait (<c>[SUPPORT_EVALUATION]</c>, dans N'IMPORTE LEQUEL des messages
    /// transmis) et le top départ n'est pas encore donné (ni <c>[DEBUT_EVALUATION]</c> ni <c>[/EVALUATION]</c> après lui) :
    /// pas de fait, le « Tu es prêt ? » qui suit appartient au circuit de l'évaluation (#68 : « C'est parti, bon courage » +
    /// <c>[DEBUT_EVALUATION]</c>) ;</item>
    /// <item>formes lues en plus (« tu en veux un autre ? », « on en fait encore un ? », « prêt·e ? », « au suivant ? »,
    /// « Prête, ma grande ? », « oui 👍 », « ouii », « wi »… ; pas « c'est bon », qui peut vouloir dire « ça suffit ») ; vraies
    /// questions fermées retirées (« tu es prête à dire que c'est juste ? », une question en « est-ce que » juste avant
    /// l'attente).</item>
    /// </list>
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

        /// <summary>
        /// v2 (sondes d'Omar) : les formes d'enfant lues EN PLUS, ici seulement (le Rappel d'<c>InvitationAContinuer</c> ne les
        /// lisait pas : rien ne change pour lui) : « ouii », « ouai », « wi », « oké », « on y va », « oui maîtresse ».
        /// v3 (Omar, K1/K2) : PAS « c'est bon », qui veut dire « non merci, ça suffit » après « On continue ? » ou « Tu en veux
        /// encore un ? ».
        /// </summary>
        private const string MotsDEnfant = "oui+|ouai|wi|oke|on y va|maitresse|maitre";

        [GeneratedRegex(
            @"^(?:" + MotsDAcquiescement + "|" + MotsDEnfant + @")(?:[\s,!.]+(?:" + MotsDAcquiescement + "|" + MotsDEnfant + @"))*[\s,!.…]*$",
            RegexOptions.IgnoreCase)]
        private static partial Regex AcquiescementSeul();

        /// <summary>
        /// KO retest #72 lot 13 : ce que l'élève a écrit s'il n'a écrit QU'UN acquiescement (« oui », « ouais », « ok »,
        /// « d'accord »…), sans les faits entre crochets ni les émoticônes ; null sinon. Sert à <see cref="OuiSansReponseGarde"/>,
        /// qui ne dépend plus du fait (le fait ne part pas quand le prof a posé une vraie question).
        /// </summary>
        public static string? AcquiescementDeLEleve(string? messageDeLEleve)
        {
            if (string.IsNullOrWhiteSpace(messageDeLEleve)) return null;
            var dit = Regex.Replace(Regex.Replace(messageDeLEleve, @"\[[^\]]*\]", " "), @"\s+", " ").Trim();
            var normalise = Normaliser(Pictogrammes().Replace(dit, " "));
            if (normalise.Length == 0 || normalise.Length > 40 || !AcquiescementSeul().IsMatch(normalise)) return null;
            return Regex.Replace(Pictogrammes().Replace(dit, " ").Replace("«", "").Replace("»", ""), @"\s+", " ").Trim();
        }

        /// <summary>Émoticônes et pictogrammes de la réponse de l'élève (« oui 👍 ») : retirés avant de lire ses mots.</summary>
        [GeneratedRegex(@"[\p{So}\p{Sk}\p{Cs}️‍]")]
        private static partial Regex Pictogrammes();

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
            + @"(?:(?:tu es|t es|es tu|tu te sens|vous etes|etes vous)\s+)?(?:(?:bien|fin)\s+)?prete?s?(?:\s+(?:a|pour)(?:\s+(?!ou\b|sinon\b|que\b|qu\b|si\b)[\p{L}0-9]+){1,6})?"
            + @"|on y va|on commence|on demarre|on se lance|on s y met|on continue|on enchaine|on reprend|on recommence|on essaie|on attaque|c est parti"
            + @"|au suivant|a la suivante|tu veux essayer"
            + @"|on peut (?:commencer|y aller|continuer)|tu veux (?:commencer|continuer|qu on (?:commence|continue|y aille))"
            + @"|on passe (?:au|a la) (?:suivant|suivante|suite|prochain|prochaine|mot suivant|question suivante|calcul suivant|exercice suivant)"
            + @"|(?:(?:tu veux|on|tu)\s+)?(?:qu on\s+)?(?:(?:continue|recommence) avec\s+|en\s+)?"
            + @"(?:(?:faire|fait|fais|essayer|essaie|essaies|essaye|essayes|reessayer|reessaye|reessaie|tenter|tente|veux)\s+)?(?:avec\s+)?(?:encore\s+)?(?:un|une)\s+autre"
            + AutreExercice
            + @"|(?:(?:tu veux|on|tu)\s+)?(?:en\s+)?(?:(?:faire|fait|fais|refaire|refait|refais|veux)\s+)?encore (?:un|une)" + AutreExercice
            + @")$")]
        private static partial Regex QuestionDAttente();

        /// <summary>L'écriture inclusive de « prêt » (« prêt·e », « prêt.e », « prêt(e) ») ramenée à « prêt » avant de couper les phrases.</summary>
        [GeneratedRegex(@"(pr[eéê]t)(?:[·.](?:es|e|s)(?![\p{L}])|\((?:es|e|s)\))", RegexOptions.IgnoreCase)]
        private static partial Regex PretInclusif();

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

        /// <summary>
        /// Le prénom en apostrophe à la fin de la question : « Prête, Adam ? », « On y va, Test Adam ? » ; v2 : ou un petit nom
        /// affectueux (« Prête, ma grande ? », « On y va, mon champion ? »).
        /// </summary>
        [GeneratedRegex(@",\s*(?:\p{Lu}[\p{L}\-]*(?:\s+\p{Lu}[\p{L}\-]*)*|(?:ma|mon)\s+(?:grande|grand|belle|puce|championne|champion|chérie|chéri|cherie|cheri))\s*$")]
        private static partial Regex PrenomEnApostrophe();

        /// <summary>
        /// Le fait du signalement #72, ou null : voir l'en-tête du fichier. <paramref name="messagesDuProfesseur"/> = les mêmes
        /// messages que pour le juge (le DERNIER est celui auquel l'élève répond).
        /// </summary>
        public static string? FaitApresUneAttente(IReadOnlyCollection<string?> messagesDuProfesseur, string? messageDeLEleve)
        {
            if (string.IsNullOrWhiteSpace(messageDeLEleve) || messagesDuProfesseur.Count == 0) return null;

            // Les faits entre crochets accrochés par l'application ne viennent pas de l'élève ; ses émoticônes non plus.
            var dit = Regex.Replace(Regex.Replace(messageDeLEleve, @"\[[^\]]*\]", " "), @"\s+", " ").Trim();
            var normalise = Normaliser(Pictogrammes().Replace(dit, " "));
            if (normalise.Length == 0 || normalise.Length > 40 || !AcquiescementSeul().IsMatch(normalise)) return null;

            var dernier = messagesDuProfesseur.Last();
            if (string.IsNullOrWhiteSpace(dernier) || BaliseAvecSesRegles().IsMatch(dernier)) return null;
            if (SupportChoisiSansDepart(messagesDuProfesseur)) return null;
            // Règle 17 : une évaluation, un contrôle ou une dictée NOMMÉS dans le texte dit du message. Elle reste sur TOUT le
            // message : resserrée à la question et la phrase d'avant, elle laissait partir le fait avant de vrais tops départs
            // d'évaluation du corpus réel (« … tu es prête à y aller maintenant ? » suivi de [DEBUT_EVALUATION], mesure v3 du
            // 25/11). Défaut connu, déclaré : un mot de contexte (« ton contrôle de vendredi ») éteint aussi le fait.
            if (ExerciceAvecSesRegles().IsMatch(Normaliser(Balises().Replace(dernier, " ")))) return null;

            var cite = Regex.Replace(Pictogrammes().Replace(dit, " ").Replace("«", "").Replace("»", ""), @"\s+", " ").Trim();

            // KO retest #72 (Adam, 30/11/2026) : « D'accord, on fait ça. Je te donne un mot, et tu me dis son contraire.
            // Grand. » → « oui » → « Oui, « petit » est le contraire de « grand » ! ». Le message ne pose AUCUNE question
            // (ni « ? », ni au tableau, ni question indirecte « dis-moi si… », ni choix « oui ou non / vrai ou faux ») :
            // un « oui » seul n'y répond à rien.
            if (SansAucuneQuestion(dernier))
            {
                // KO retest #72 lot 8 (Adam, 30/11/2026) : « Oui, « froid » est bien le contraire de « chaud » ! Jour. » →
                // « oui » → « Oui, « jour » et « nuit » vont bien ensemble ! » DEUX fois, malgré le fait ci-dessous : le
                // modèle reprend l'ouverture « Oui, … ! » de son propre message. Quand le message FINIT par le mot donné
                // (« Jour. », « Grand. »), le fait le nomme et impose la relance : une question qui finit par « ? ».
                if (DernierMotDonne(dernier) is { } mot)
                {
                    return $"[« {cite} » NE RÉPOND À AUCUNE QUESTION et ce n'est PAS une réponse pour « {mot} » : ton dernier "
                        + $"message donnait « {mot} » sans rien demander. L'élève n'a encore rien trouvé pour « {mot} ». Ta "
                        + "réponse NE COMMENCE PAS par « Oui » ; ne valide rien, ne dis pas « bravo », ne donne pas la "
                        + $"réponse, ne passe pas au mot suivant et ne redonne pas un mot déjà trouvé. Redemande-lui clairement "
                        + $"ce qu'il doit trouver pour « {mot} », par une question qui finit par « ? » (par exemple « Quel est "
                        + $"le contraire de « {mot.ToLowerInvariant()} » ? » si c'est le jeu des contraires), et attends.]";
                }

                return $"[« {cite} » NE RÉPOND À AUCUNE QUESTION : ton dernier message n'en posait pas. Ce n'est la réponse à "
                    + "rien, donc ne valide rien, ne dis ni « oui, … ! » ni « bravo », ne donne aucune réponse à sa place et ne "
                    + "fais pas comme s'il avait trouvé quelque chose. Si tu attendais une réponse (un mot, un calcul…), "
                    + "redemande-la clairement (« Quel est le contraire de … ? ») et attends ; si c'était une explication (ou "
                    + "une histoire, une lecture), continue-la.]";
            }

            if (DerniereQuestionDAttente(dernier) is not { } question) return null;

            return $"[« {cite} » RÉPOND SEULEMENT À TA QUESTION « {question} » : ce n'est la réponse à rien, donc ne valide rien, "
                + "ne dis ni « oui, … ! » ni « bravo », ne donne aucune réponse à sa place et ne fais pas comme s'il avait "
                + "trouvé quelque chose. Fais ce que tu as annoncé : si c'est un exercice, pose-le en entier (dis-lui clairement "
                + "ce qu'il doit trouver, même s'il est déjà écrit au tableau) et attends sa réponse ; si c'est une explication "
                + "(ou une histoire, une lecture), continue-la.]";
        }

        /// <summary>
        /// v2 (#68, sondes H d'Omar) : le choix du support d'une évaluation est fait (<c>[SUPPORT_EVALUATION]</c> dans l'un des
        /// messages transmis) et ni <c>[DEBUT_EVALUATION]</c> ni <c>[/EVALUATION]</c> ne vient après lui : on est entre le
        /// choix du support et le top départ (« Très bien, ton cahier ! … Tu es prêt ? »), le circuit de l'évaluation décide.
        /// </summary>
        private static bool SupportChoisiSansDepart(IEnumerable<string?> messagesDuProfesseur)
        {
            var fenetre = string.Join("\n", messagesDuProfesseur.Select(m => m ?? ""));
            var support = fenetre.LastIndexOf("[SUPPORT_EVALUATION", StringComparison.OrdinalIgnoreCase);
            return support >= 0
                && fenetre.IndexOf("[DEBUT_EVALUATION]", support, StringComparison.OrdinalIgnoreCase) < 0
                && fenetre.IndexOf("[/EVALUATION]", support, StringComparison.OrdinalIgnoreCase) < 0;
        }

        /// <summary>
        /// La dernière question DITE du message (hors balises et tableau), si c'est une question d'attente ; null sinon.
        /// La question va du dernier « . ! ? … : » ou saut de ligne qui la précède jusqu'au dernier « ? ». v2 : l'écriture
        /// inclusive de « prêt » est lue ; pas d'attente si la phrase dite juste avant (ou, pour « …, prête ? »,
        /// le début de la même phrase) est une question en « est-ce que » : « oui » peut y répondre (« Est-ce que « petit »
        /// est le contraire de « grand », prête ? »).
        /// </summary>
        private static string? DerniereQuestionDAttente(string message)
        {
            var texte = PretInclusif().Replace(Balises().Replace(message, "\n"), "$1")
                .Replace('\u00A0', ' ').Replace('\u202F', ' ').Replace("*", "");
            var fin = texte.LastIndexOf('?');
            if (fin < 0) return null;

            var debut = texte.LastIndexOfAny(['.', '!', '?', '…', ':', '\n'], Math.Max(0, fin - 1)) + 1;
            if (debut > fin) return null;
            var question = Regex.Replace(texte[debut..(fin + 1)], @"\s+", " ").Trim();
            if (question.Length > 120) return null;

            // La phrase dite juste avant la question (les blancs et les sauts de ligne laissés par le tableau sautés).
            var avant = texte[..debut].TrimEnd();
            var debutAvant = avant.Length == 0 ? 0 : avant.LastIndexOfAny(['.', '!', '?', '…', ':', '\n'], Math.Max(0, avant.Length - 2)) + 1;
            var phraseDAvant = Regex.Replace(avant[debutAvant..], @"\s+", " ").Trim();
            if (phraseDAvant.EndsWith('?') && EstCeQue(phraseDAvant)) return null;

            var sansPrenom = Regex.Replace(PrenomEnApostrophe().Replace(question.TrimEnd('?').TrimEnd(), ""), @"\((?:e|s|es)\)", "");
            if (QuestionDAttente().IsMatch(Normaliser(sansPrenom))) return question;

            // Sinon, l'attente après la dernière virgule : « Je te donne un nouveau triangle avec d'autres nombres, prêt ? ».
            var virgule = sansPrenom.LastIndexOf(',');
            return virgule >= 0 && !EstCeQue(sansPrenom[..virgule]) && QuestionDAttente().IsMatch(Normaliser(sansPrenom[(virgule + 1)..]))
                ? question
                : null;
        }

        /// <summary>
        /// KO retest #72 : le message (texte dit ET tableau) ne pose aucune question à laquelle « oui » pourrait répondre :
        /// aucun « ? » nulle part, aucune question indirecte (« dis-moi si… », « est-ce que… » sans « ? »), aucun choix
        /// (« oui ou non », « vrai ou faux », « par oui »), aucune proposition conditionnelle (« si tu es d'accord… »).
        /// </summary>
        private static bool SansAucuneQuestion(string message)
        {
            // KO retest #72 lot 10 (Adam, 30/11/2026) : « Oui, « froid »… ! [ARDOISE] grand → petit / chaud → froid /
            // joyeux → ? [/ARDOISE] Un autre contraire : joyeux. » → « oui » → validé. Le « ? » d'une CASE À TROUVER au
            // tableau (« joyeux → ? ») n'est pas une question à laquelle « oui » répond : il éteignait le fait.
            var sansCases = Balises().Replace(message, b => CaseATrouver().Replace(b.Value, ""));
            return !sansCases.Contains('?') && !sansCases.Contains('？')
                && !QuestionSansPointDInterrogation().IsMatch(Normaliser(message));
        }

        /// <summary>Le « ? » d'une case à trouver au tableau, en fin de ligne après « → / -> / = / : » (« joyeux → ? »).</summary>
        [GeneratedRegex(@"(?m)(?<=(?:→|->|=>|=|:)[ \t]*)[?？]+(?=[ \t]*\r?$)")]
        private static partial Regex CaseATrouver();

        /// <summary>
        /// KO retest #72 lot 10 : le mot donné et le message de l'élève lus dans le fait nommé (« … NE RÉPOND À AUCUNE
        /// QUESTION et ce n'est PAS une réponse pour « joyeux » … »), ou null. Sert au garde de la réponse
        /// (<see cref="OuiSansReponseGarde"/>), branché là où part le prompt, sans toucher au builder.
        /// </summary>
        public static (string Cite, string Mot)? MotDonneDuFait(string? consignes)
        {
            if (string.IsNullOrEmpty(consignes)) return null;
            var m = FaitDuMotDonne().Match(consignes);
            return m.Success ? (m.Groups["cite"].Value, m.Groups["mot"].Value) : null;
        }

        [GeneratedRegex(@"\[« (?<cite>[^»\]]*) » NE RÉPOND À AUCUNE QUESTION et ce n'est PAS une réponse pour « (?<mot>[^»\]]+) »")]
        private static partial Regex FaitDuMotDonne();

        [GeneratedRegex(@"(?<![a-z])(?:(?:dis|dites|demande|indique|ecris|explique|montre)\s+(?:moi\s+|nous\s+)?si|est ce qu|oui ou|ou non|ou pas|vrai ou faux|par oui|par non|si tu)(?![a-z])")]
        private static partial Regex QuestionSansPointDInterrogation();

        /// <summary>
        /// KO retest #72 lot 8 : le mot donné à la fin du message dit (hors balises et tableau) — « Jour. », « Grand. » —, ou
        /// null : dernière phrase de 1 à 3 mots, fermée par un point (ou rien), qui n'est pas un mot de liaison (« C'est
        /// parti. », « Voilà. », « D'accord. »). Une phrase qui finit par « ! » est une exclamation, pas un mot donné.
        /// </summary>
        private static string? DernierMotDonne(string message)
        {
            var texte = Balises().Replace(message, "\n").Replace(' ', ' ').Replace(' ', ' ').Replace("*", "").TrimEnd();
            if (texte.Length == 0 || texte.EndsWith('!') || texte.EndsWith('…')) return null;
            var debut = texte.TrimEnd('.').LastIndexOfAny(['.', '!', '?', '…', ':', '\n']) + 1;
            var phrase = Regex.Replace(texte[debut..].Trim().TrimEnd('.').Trim(), @"\s+", " ").Trim('«', '»', '"', ' ');
            var mots = Regex.Matches(phrase, @"\p{L}+|\d+").Count;
            if (mots is 0 or > 3 || phrase.Contains(',')) return null;
            return MotDeLiaison().IsMatch(Normaliser(phrase)) ? null : phrase;
        }

        [GeneratedRegex(@"^(?:c est parti|voila|voici|d accord|ok|okay|allez|bon|bien|tres bien|super|parfait|bravo|on y va|a toi|vas y|go|merci|continue|on continue|ecoute|regarde|(?:ecoute|ecoutez|regarde|regardez) bien|attention|suivant|je t ecoute|a toi de jouer)$")]
        private static partial Regex MotDeLiaison();

        /// <summary>Une question fermée en « est-ce que / est-ce qu' » (normalisée : « est ce qu… »).</summary>
        private static bool EstCeQue(string phrase) => Normaliser(phrase).StartsWith("est ce qu", StringComparison.Ordinal);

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
