using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// SA QUESTION À LUI, PUIS TA QUESTION EN ATTENTE — audit espagnol 2 (Mins, 30/11/2026), D6 et D14 :
    /// - D6 (5e) : « comment dit-on « vert » en espagnol ? » — « Attends, pourquoi on dit « el agua » alors que agua c'est
    ///   féminin ? » → explication juste, puis une NOUVELLE question (« águila ? ») : « vert » abandonné ;
    /// - D14 (Seconde) : « Cuéntame qué hiciste ayer, en dos frases. » — « Antes, una pregunta: ¿cuál es la diferencia entre
    ///   por y para? » → leçon juste, puis un exercice por/para : le prétérit abandonné.
    ///
    /// Aucun fait ne disait « réponds, puis reviens à ta question » : la règle des questions porte sur leur forme. Le CODE
    /// le dit donc au tour même, en citant la question en attente (la dernière phrase du professeur qui demande quelque
    /// chose), pour que le professeur la repose telle quelle.
    ///
    /// PORTÉE : GÉNÉRIQUE, tous les professeurs (règle de Min's du 21/11/2026) : n'importe quel élève peut poser une
    /// question à côté de l'exercice, en maths comme en langue.
    ///
    /// PRUDENT PAR CONSTRUCTION (un fait à tort ferait reposer une question à laquelle il vient de répondre) :
    /// - sa question doit être une VRAIE question à lui : un mot interrogatif français (pourquoi, comment, c'est quoi + nom,
    ///   la différence…) dans un message d'au moins quatre mots, ou un annonceur (« attends », « j'ai une question »,
    ///   « una pregunta », « antes, »…), et un « ? » ;
    /// - pas une demande d'aide sur la question en attente (« je trouve pas, c'est quoi ? », « c'est quoi la réponse ? ») ;
    /// - pas une réponse suivie d'une question (« Verde. Et pourquoi… ? » : <see cref="ReponseCourte.ReponseAvantQuestion"/>) ;
    /// - pas quand la question du professeur appelle elle-même une question (« pose-moi une question », « transforme en
    ///   question », « tu as des questions ? ») ou un choix d'activité (« que veux-tu faire ? ») : là, sa question EST la réponse.
    /// </summary>
    public static partial class QuestionEnAttente
    {
        private const int MotsMax = 60;
        private const int MotsMinSansAnnonceur = 4;
        private const int CitationMax = 220;

        // Un mot interrogatif français qui ouvre une vraie question (pas « est-ce que c'est 56 ? », pas « c'est quoi ? » seul).
        [GeneratedRegex(
            @"(?<!\p{L})(?:pourquoi|comment|qu['’]est[- ]ce\s+qu|c['’]est\s+quoi\s+(?:la|le|les|un|une|l['’]|ce|cette|ces)\s*\p{L}"
            + @"|quelle?s?\s+(?:est|sont)\s+(?:la|le|les)|(?:la|quelle)\s+diff[ée]rence|veut\s+dire\s+quoi|que\s+veut\s+dire|[àa]\s+quoi\s+(?:ça|sert|servent))(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Interrogatif();

        // Il annonce lui-même une question à côté (« attends », « au fait », « j'ai une question », « una pregunta », « antes, »).
        [GeneratedRegex(
            @"^\W*(?:attends?|au\s+fait|antes|espera|wait)(?!\p{L})"
            + @"|(?<!\p{L})(?:j['’]ai\s+une\s+(?:petite\s+)?question|(?:une\s+)?petite\s+question|tengo\s+una\s+(?:pregunta|duda)|i\s+have\s+a\s+question)(?!\p{L})"
            + @"|^\W*(?:antes\s*,?\s*)?(?:una\s+(?:pregunta|duda)|une\s+question)\s*:",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Annonceur();

        // Une demande d'aide ou de verdict sur la question en attente : c'est elle qui compte, pas un aparté.
        [GeneratedRegex(
            @"(?<!\p{L})(?:(?:je|j['’])\s*(?:ne\s+|n['’])?(?:trouve|sais|vois)\s+pas|j['’]?\s*sais\s+pas|chais\s+pas|aucune\s+id[ée]e"
            + @"|la\s+(?:bonne\s+)?r[ée]ponse|un\s+indice|aide[- ]moi|m['’]\s*aider|donne[- ]moi|dis[- ]moi\s+(?:la|le|ce)"
            + @"|c['’]est\s+(?:ça|juste|bon|correct)|pourquoi\s+pas"
            // Il demande au professeur de lui poser une question, ou une autre activité (« je voudrais parler de… »,
            // « on fait les nombres ? ») : ce n'est pas un aparté, c'est un changement (ChangementDExercice le suit).
            + @"|pose[sz]?[- ](?:moi|nous)|(?:tu\s+)?me\s+pose[sz]?|hazme|(?:me|nous)\s+demander|autre\s+question"
            + @"|(?:je\s+(?:veux|voudrais|aimerais|pr[ée]f[èe]re)|j['’]aimerais)(?!\s+(?:bien\s+)?(?:savoir|comprendre))|on\s+(?:fait|peut\s+faire|pourrait\s+faire|va\s+faire|passe)|j['’]ai\s+(?:bon|juste|faux)|c['’]est\s+quoi\s+d[ée]j[àa]|no\s+s[ée])(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex DemandeDAide();

        // La question du professeur appelle une question, ou un choix d'activité : la question de l'élève y répond.
        [GeneratedRegex(
            @"(?<!\p{L})(?:questions?|preguntas?|interrogati\w*|pr[ée]gunta\w*|demande[- ](?:moi|lui)|ask\s+me|transforme\w*"
            + @"|que\s+veux-tu|qu['’]est[- ]ce\s+que\s+tu\s+(?:veux|voudrais|aimerais|pr[ée]f[èe]res)|tu\s+veux\s+(?:qu['’]on|faire|travailler)"
            + @"|on\s+fait\s+quoi|qu[ée]\s+quieres|what\s+do\s+you\s+want)(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex AppelleUneQuestion();

        // Une consigne qui demande quelque chose sans « ? » (« Cuéntame qué hiciste ayer », « Écris la phrase »).
        [GeneratedRegex(
            @"(?<!\p{L})(?:cu[ée]ntame|dime|escribe|traduce|completa|conjuga|responde|contesta|raconte|dis-moi|[ée]cris|traduis|compl[èe]te"
            + @"|conjugue|trouve|calcule|r[ée]ponds|donne-moi|essaie|r[ée]p[èe]te|lis|explique|tell\s+me|write|translate|answer)(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Consigne();

        // v2 (Omar, 🔴) : TOUT bloc balisé est retiré (tableau, fiche, et surtout le texte caché : [DICTEE], [A_ECOUTER],
        // compréhension orale…), sauf les balises de langue et de nom ([ES]verde[/ES], [NOM]…[/NOM]) dont le texte s'affiche.
        [GeneratedRegex(@"\[(?<tag>(?!NOM\])[A-Z][A-Z_]{2,})\].*?\[/\k<tag>\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
        private static partial Regex Blocs();

        // v2 (Omar, 🔴) : une dictée se joue dans le message du professeur : bloc caché [DICTEE], ou phrase dictée dans le
        // texte (« Écris la phrase que je te dicte : … », « Dictado : escribe lo que oyes »). Le simple mot « dictée » (« tu
        // veux une dictée de mots ? », « on laisse la dictée de côté ») ne suffit pas ; la correction en cours est vue par
        // DicteeOuverte dans le builder.
        [GeneratedRegex(@"\[DICTEE\]|(?<!\p{L})(?:je\s+te\s+dicte|dicte[- ]moi|dictons|dictado\s*:|te\s+dicto|dicto)(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Dictee();

        // Ce qui referme une dictée ouverte par [DICTEE] (copie corrigée, abandon, fin de séance, tableau effacé).
        [GeneratedRegex(@"\[DICTEE_CORRIGEE\]|\[FIN_SEANCE\]|\[TABLEAU_EFFACE\]", RegexOptions.IgnoreCase)]
        private static partial Regex FinDeDictee();

        // v2 (Omar, 🟠) : SA QUESTION EST UNE PROPOSITION DE RÉPONSE. Une phrase interrogative sans mot interrogatif qui
        // finit par « c'est / est-ce que c'est / ça fait / c'est pas plutôt + valeur courte » (« Attends, c'est 56 ? »,
        // « Le sujet c'est le chat ? », « Au fait, c'est verde ? »).
        [GeneratedRegex(
            @"(?<!\p{L})(?:est[- ]ce\s+que\s+)?(?:c['’]est|ça\s+fait|ça\s+donne|ce\s+serait)\s+(?:pas\s+)?(?:plut[ôo]t\s+)?(?:[^\s?]+\s+){0,3}[^\s?]+\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Proposition();

        // … ou un choix entre deux formes (« c'est verde et pas verda », « avec un b ou un v »), ou l'écriture d'un mot
        // (« comment on écrit verde », « ça s'écrit… », « ça prend un s ») : il cherche à répondre, ce n'est pas un aparté.
        [GeneratedRegex(
            @"(?<!\p{L})(?:c['’]est\s+[^\s?]+\s+et\s+pas|avec\s+(?:un|une|deux)\s+\S+\s+ou|on\s+[ée]crit|s['’][ée]crit|[ée]crit[- ]on|ça\s+prend|il\s+y\s+a\s+(?:un|une|deux)\s+\p{L}\s)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ChoixOuOrthographe();

        [GeneratedRegex(@"\d+")]
        private static partial Regex Nombre();

        [GeneratedRegex(@"\[[^\]]*\]")]
        private static partial Regex Crochets();

        [GeneratedRegex(@"\p{L}+|\d+")]
        private static partial Regex Mot();

        // Les phrases : jusqu'à « . », « ! », « ? » ou un retour à la ligne (le « ¿ » / « ¡ » reste dans la phrase).
        [GeneratedRegex(@"[^.!?\n]+[.!?]*")]
        private static partial Regex Phrase();

        [GeneratedRegex(@"\s+")]
        private static partial Regex Espaces();

        /// <summary>
        /// La question du professeur qui attend encore sa réponse, si l'élève pose à ce tour une question à lui. Null sinon.
        /// </summary>
        public static string? Concerne(string? messageEleve, string? dernierDuProfesseur)
        {
            if (string.IsNullOrWhiteSpace(messageEleve) || string.IsNullOrWhiteSpace(dernierDuProfesseur)) return null;
            var dit = Crochets().Replace(messageEleve, " ").Trim();
            if (!dit.Contains('?')) return null;

            var mots = Mot().Matches(dit).Count;
            if (mots is 0 or > MotsMax) return null;

            var annonce = Annonceur().IsMatch(dit);
            if (!annonce && !(mots >= MotsMinSansAnnonceur && Interrogatif().IsMatch(dit))) return null;
            if (DemandeDAide().IsMatch(dit)) return null;
            // v2 (Omar, 🔴) : jamais pendant une dictée (son texte est caché, la question citée pourrait le dévoiler).
            if (Dictee().IsMatch(dernierDuProfesseur)) return null;
            // v2 (Omar, 🟠) : sa question propose une réponse, même après « attends » / « au fait ».
            if (ProposeUneReponse(dit, dernierDuProfesseur)) return null;

            // Une réponse puis une question : il a répondu. Sauf si sa « réponse » n'est que l'annonce (« Antes, una pregunta: »).
            if (ReponseCourte.ReponseAvantQuestion(messageEleve, dernierDuProfesseur) is { } reponse
                && !Annonceur().IsMatch(reponse))
                return null;

            var attente = Attente(dernierDuProfesseur);
            if (attente is null || AppelleUneQuestion().IsMatch(attente)) return null;
            return attente;
        }

        /// <summary>
        /// v2 (Omar, 🟠) : sa question EST une réponse proposée à la question en attente — une phrase sans mot interrogatif
        /// qui finit par « c'est X ? » (annonceur retiré), un choix entre deux formes, l'écriture d'un mot, ou un nombre
        /// absent de la question du professeur (« Est-ce que c'est 56 ? », « c'est 12 ? comment on sait… »).
        /// </summary>
        public static bool ProposeUneReponse(string dit, string dernierDuProfesseur)
        {
            if (ChoixOuOrthographe().IsMatch(dit)) return true;
            foreach (var morceau in dit.Split('?'))
            {
                var phrase = Annonceur().Replace(morceau, " ").Trim(' ', ',', '.', ':', '…', ';');
                if (phrase.Length > 0 && !Interrogatif().IsMatch(phrase) && Proposition().IsMatch(phrase)) return true;
            }
            var chiffresDuProf = Nombre().Matches(dernierDuProfesseur).Select(m => m.Value).ToHashSet();
            return Nombre().Matches(dit).Any(m => !chiffresDuProf.Contains(m.Value));
        }

        /// <summary>
        /// v2 (Omar, 🔴) : une dictée est ouverte — le dernier [DICTEE] du professeur n'a pas encore été refermé (copie
        /// corrigée, abandon, fin de séance, tableau effacé), ou sa correction est en cours. Aucun fait pendant ce temps.
        /// </summary>
        public static bool DicteeOuverte(IEnumerable<string?> messagesProfesseur)
        {
            var messages = messagesProfesseur.ToList();
            if (LecteurDictee.CorrectionOuverte(messages)) return true;
            for (var i = messages.Count - 1; i >= 0; i--)
            {
                var m = messages[i];
                if (string.IsNullOrEmpty(m)) continue;
                var ouvre = m.LastIndexOf("[DICTEE]", StringComparison.OrdinalIgnoreCase);
                var ferme = Math.Max(FinDeDictee().Matches(m).LastOrDefault()?.Index ?? -1,
                    m.LastIndexOf(LecteurDictee.Abandon, StringComparison.Ordinal));
                if (ferme > ouvre) return false;
                if (ouvre >= 0) return true;
            }
            return false;
        }

        /// <summary>
        /// La dernière phrase du professeur (hors tableau, balises de langue retirées mais leur texte gardé), si elle pose une
        /// question (« ? ») ou donne une consigne d'exercice (« Cuéntame qué hiciste ayer, en dos frases. »). Null sinon.
        /// </summary>
        public static string? Attente(string? dernierDuProfesseur)
        {
            if (string.IsNullOrWhiteSpace(dernierDuProfesseur)) return null;
            var texte = Crochets().Replace(Blocs().Replace(dernierDuProfesseur, "\n"), " ");
            var phrases = Phrase().Matches(texte).Select(m => Espaces().Replace(m.Value, " ").Trim())
                .Where(p => Mot().IsMatch(p)).ToList();
            if (phrases.Count == 0) return null;

            var derniere = phrases[^1];
            if (!derniere.Contains('?') && !Consigne().IsMatch(derniere)) return null;
            // « Ahora dime tú: ¿…? ¿Y por qué? » : une question qui en complète une autre emporte la précédente.
            if (derniere.Contains('?') && phrases.Count > 1 && phrases[^2].Contains('?') && Mot().Matches(derniere).Count <= 4)
                derniere = phrases[^2] + " " + derniere;
            return derniere.Length > CitationMax ? derniere[^CitationMax..].TrimStart() : derniere;
        }

        /// <summary>Le fait du tour, qui cite la question en attente.</summary>
        public static string Fait(string attente) =>
            "[Fait pour ce tour, pour toi seul : il te pose une QUESTION à lui, alors que ta question « " + attente + " » attend "
            + "encore sa réponse. Réponds-lui d'abord, juste et court (2 à 3 phrases, un exemple au tableau si ça aide), sans "
            + "lancer d'autre exercice ni poser d'autre question, et sans la renvoyer à plus tard (pas de « on y reviendra une "
            + "autre fois »). Puis REPOSE ta question « " + attente + " » pour reprendre où "
            + "vous en étiez. Si sa question revient à te demander la réponse de la tienne, ne la donne pas (ta règle absolue "
            + "tient toujours) : un indice, puis ta question.]";
    }
}
