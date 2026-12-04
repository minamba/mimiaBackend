using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services.Voix
{
    /// <summary>
    /// LA PRONONCIATION EN LANGUE ÉTRANGÈRE, JUGÉE AU SON — Min's, le 30/11/2026 (03 h 27) : « Quand le professeur demande à
    /// l'enfant de dire un mot en espagnol, ne pas le retranscrire à l'écrit, mais afficher un message « Bonne prononciation »
    /// ou « Mauvaise prononciation » avec le bruit du jeu […]. La transcription est tellement aléatoire qu'à l'écrit, même si
    /// l'enfant le dit bien, il peut être retranscrit n'importe comment. Donc il faut le faire au son, sans transcription. »
    ///
    /// LE MÊME JUGE QUE LES MOTS DU CP (<see cref="RegleVerificationSon.ConsigneMot"/>) : le modèle audio transcrit à L'AVEUGLE
    /// en alphabet phonétique ce qu'il entend (sans connaître le mot attendu ni avoir le droit de corriger), deux modèles texte
    /// donnent les prononciations de référence (en cache un jour), et le CODE compare. Seule différence : une courte phrase
    /// (« Tengo doce años ») est permise, d'où une petite tolérance (<see cref="Tolerance"/>) au lieu de l'égalité stricte.
    ///
    /// QUAND : le professeur d'ESPAGNOL vient de donner l'ordre explicite de RÉPÉTER ou de PRONONCER un mot ou une courte
    /// phrase balisée (« Répète : [ES]el coche[/ES] »). Les autres langues attendent l'essai réel de Min's (contrôle d'Omar,
    /// 30/11). L'anglais du PRIMAIRE garde son propre système (liste fermée de mots vérifiés).
    /// Hors de ces moments, le micro fonctionne comme avant (dit au micro, jugé par le professeur : tâche 0310b).
    ///
    /// PORTÉE : GÉNÉRIQUE (cerveau commun des langues étrangères), pas un professeur en particulier.
    /// </summary>
    public static partial class PrononciationEnLangue
    {
        /// <summary>Le réglage d'Admin › Modes. Absent de la base : allumé.</summary>
        public const string Reglage = "VERIFICATION_PRONONCIATION_LANGUES";

        public const bool ActifParDefaut = true;

        private const int OctetsParSeconde = 24000 * 2;

        /// <summary>Une courte phrase : au-delà de 8 secondes, le son n'est de toute façon pas gardé.</summary>
        private const int OctetsMax = OctetsParSeconde * 8;

        private const int OctetsMin = OctetsParSeconde / 4;

        /// <summary>Ce que le micro a écrit : au-delà, l'élève a dit autre chose qu'une courte phrase.</summary>
        private const int TexteMax = 60;

        private const int MotsMax = 6;
        private const int LettresMax = 40;

        /// <summary>La fin du message du professeur : c'est là qu'est la demande.</summary>
        private const int ParoleMax = 300;

        /// <summary>
        /// ESPAGNOL SEULEMENT dans ce lot (contrôle d'Omar, 30/11) : l'anglais hors primaire, l'allemand et l'italien
        /// attendent un essai réel de Min's sur l'espagnol et son « oui ».
        /// </summary>
        private static readonly Dictionary<string, (string Nom, string Francais)> Langues = new(StringComparer.OrdinalIgnoreCase)
        {
            ["es"] = ("Spanish", "espagnol"),
        };

        /// <summary>
        /// La langue jugée au son pour ce cours : le code de la langue du professeur (<c>PromptsPedagogiques.LangueDe</c>),
        /// s'il fait partie des langues mesurables. Null : pas concerné.
        /// </summary>
        public static string? LangueDuCours(string? codeLangueDuProfesseur) =>
            codeLangueDuProfesseur is not null && Langues.ContainsKey(codeLangueDuProfesseur) ? codeLangueDuProfesseur.ToLowerInvariant() : null;

        /// <summary>Ce tour peut-il être une courte phrase dite, à sa durée et à ce qu'en a écrit le micro ?</summary>
        public static bool TourCourt(int octets, string? texte) =>
            octets >= OctetsMin && octets <= OctetsMax && (texte?.Trim().Length ?? 0) <= TexteMax;

        /// <summary>
        /// UN ORDRE EXPLICITE DE RÉPÉTER OU DE PRONONCER (contrôle d'Omar, 30/11 : « essaie », « à toi », « dire », « say »…
        /// déclenchaient sur des exercices ordinaires). « Dis » ne compte que suivi de « : » ou directement de la balise.
        /// </summary>
        /// <remarks>
        /// #114 (Adam, 30/11) : « Réessaie en m'écoutant bien : [ES]carro[/ES] » est une demande de redire (« réessaie »
        /// seul, jamais « essaie »). Un ordre conjugué à une autre personne n'est pas un ordre (« tu prononces bien
        /// [ES]el perro[/ES] », « je te dis : [ES]hola[/ES] » : 🟡 #1 d'Omar sur la v2).
        /// #114 v2 (Omar) : « réessaie » SEUL (sans « en m'écoutant / après moi ») est capturé à part (<c>reessai</c>) : il
        /// ne compte que si le message d'avant était déjà une demande de prononciation (voir <see cref="CibleADire"/>).
        /// « Peux-tu répéter ? » : le « -tu » collé par un trait d'union n'est pas une autre personne (🟡 #1 d'Omar).
        /// </remarks>
        private const string Ordre =
            @"(?<!(?<!-)\b(?:tu|je|te|il|elle)\s+)"
            + @"(?:r[ée]p[èée]te(?:s|z|r)?|repete|redis|redire|prononce(?:s|z|r)?|dis(?=\s*(?::|\[ES\]))|(?<reessai>r[ée]essa(?:ie|ye)r?)"
            + @"|rep[ií]te(?:lo|la)?|repetid|pron[uú]ncia(?:lo|la)?|repeat|pronounce)";

        /// <summary>Ce qui peut séparer l'ordre de la balise : « -le », « après moi », « bien », « ce mot », « : »… Audit
        /// espagnol 2, D7 (banc du 30/11, 3e) : « Repite después de mí: [ES]Mi hermano tiene quince años.[/ES] » n'était pas lu.</summary>
        private const string Liaison =
            @"(?:\s*-?\s*(?:le|la|les|lo|bien|apr[èe]s\s+moi|conmigo|despu[ée]s\s+de\s+m[ií]|after\s+me|ce\s+mot|cette\s+phrase|le\s+mot|la\s+phrase|encore|une\s+fois|maintenant"
            + @"|en\s+m['’]\s*[ée]coutant|en\s+[ée]coutant))*[\s:!.,]*";

        /// <summary>
        /// #114 KO lot 14 (3e) : les liaisons espagnoles (« [ES]Repite esta palabra:[/ES] [ES]perro[/ES] », « [ES]Repítela tú.[/ES]
        /// [ES]perro[/ES] »), mêlées librement à <see cref="Liaison"/>. Constante à part pour ne pas toucher aux lignes de
        /// <see cref="Liaison"/> que modifie aussi l'audit espagnol 2 (D7) : les deux branches se fusionnent sans conflit.
        /// Chaque tour de boucle consomme un mot espagnol (jamais de tour vide).
        /// </summary>
        private const string LiaisonAvecEspagnol =
            Liaison + @"(?:\s*-?\s*(?:esta\s+palabra|la\s+palabra|esta\s+frase|otra\s+vez|despacio|t[uú]|en\s+voz\s+alta)" + Liaison + ")*";

        /// <summary>« Répète : [ES]el coche[/ES] » : la balise de l'espagnol JUSTE APRÈS l'ordre (« Repite:[/ES] [ES]perro[/ES] » aussi).</summary>
        [GeneratedRegex(@"\b" + Ordre + LiaisonAvecEspagnol + @"(?:\[/ES\][\s:]*)?\[ES\](?<texte>.*?)\[/ES\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
        private static partial Regex OrdrePuisBalise();

        /// <summary>
        /// « [ES]el coche[/ES]. Répète ! » : la balise collée juste avant l'ordre, qui finit la phrase. #114 : aussi
        /// « [ES]pero[/ES] Tu peux répéter ? » / « Peux-tu le redire ? » / « À toi de le répéter ! ».
        /// </summary>
        [GeneratedRegex(@"\[ES\](?<texte>[^\[]*?)\[/ES\][\s.,:!]*(?:(?:tu\s+peux|peux-tu|[àa]\s+toi\s+de)\s+(?:le\s+|la\s+|me\s+le\s+)?)?\b" + Ordre
            + @"(?:\s*-?\s*(?:le|la|lo|apr[èe]s\s+moi|conmigo|after\s+me))*\s*(?:[!.?]|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
        private static partial Regex BalisePuisOrdre();

        /// <summary>
        /// #114 KO lot 14 (Adam, 3e) : Lucía met chaque phrase dans SA balise — « [ES]…Escucha esta palabra.[/ES] ↵
        /// [ES]perro[/ES] ↵ [ES]Ahora repítela tú, despacio.[/ES] ». Le mot seul dans sa balise, puis une phrase (dans une
        /// autre balise ou en français) qui COMMENCE par l'ordre de redire (amorce « ahora / vale / maintenant… » permise) et
        /// ne contient rien d'autre que des mots de liaison en liste blanche (tú, despacio, otra vez, conmigo, -le,
        /// doucement…). « Repítela y tradúcela », « ahora úsala en una frase » ne passent pas.
        /// </summary>
        [GeneratedRegex(@"\[ES\](?<texte>\s*[^\[\s\p{P}]+(?:\s+[^\[\s\p{P}]+)?\s*)\[/ES\][\s.,:!]*(?:\[ES\])?\s*¡?\s*(?:(?:ahora|vale|venga|vamos|bien|bueno|y|maintenant|allez|alors|et\s+maintenant)\s*[,!]?\s*¡?\s*)?\b" + Ordre
            + @"(?:\s*,?\s*-?\s*(?:t[uú]|le|la|lo|despacio|lentamente|conmigo|otra\s+vez|una\s+vez\s+m[aá]s|en\s+voz\s+alta|bien|despu[ée]s\s+de\s+m[ií]"
            + @"|doucement|lentement|apr[èe]s\s+moi|encore|une\s+fois|[àa]\s+voix\s+haute|[àa]\s+ton\s+tour))*(?:\s*,\s*(?:marcando|haciendo|fij[aá]ndote|pronunciando|vibrando|como\s+si)\b(?![^\[\n]*?(?:trad[uú]c|escr[ií]b|frase|plural|singular|\b[uú]s[aá]|conjug|respon|contest|pregunt|franc|y\s+luego|despu[eé]s))[^\[\n]{0,80}?)?\s*[!.…]*\s*(?:\[/ES\]|\n|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
        private static partial Regex BalisePuisOrdreSepare();

        /// <summary>
        /// #114 KO lot 12 (Adam, 5e) : « Écoute bien, le r est roulé fort : [ES]perro[/ES] ↵↵ À toi ! » — le mot, puis « À toi »
        /// (« à ton tour », « ¡Te toca! », « ¡Ahora tú! ») qui FINIT le message, seul ou avec une courte suite (« À toi, répète
        /// "carro" ! », « À toi, c'est ton dernier essai ! »). Ne vaut demande que si le professeur vient de faire ÉCOUTER le mot
        /// ou si la suite est un ordre de redire (voir <see cref="EcouteAvant"/>, <see cref="SuiteDeRedire"/>).
        /// </summary>
        [GeneratedRegex(@"\[ES\](?<texte>[^\[]*?)\[/ES\][\s.,:!]*(?:\[ES\]\s*)?(?:(?:allez|alors|vas-y|bon|et\s+maintenant|maintenant|venga|vamos)\s*[,!]?\s*)?(?:[àa]\s+toi|[àa]\s+ton\s+tour|¡?\s*te\s+toca|¡?\s*ahora\s+t[uú])(?:\s*[,:]\s*(?<suite>[^?\n.!¿\[]{1,60}))?\s*[!.]*\s*(?:\[/ES\]\s*)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
        private static partial Regex BalisePuisATon();

        /// <summary>« Écoute bien », « je te le fais réécouter », « répète après moi », « le r roulé » : le professeur fait entendre un son.</summary>
        [GeneratedRegex(@"[ée]cout|\bescucha|apr[èe]s\s+moi|\bpronon|\broul[ée]|\ble\s+son\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex EcouteAvant();

        /// <summary>La suite de « À toi, … » qui demande de redire le mot (« répète », « essaie », « dernier essai »).</summary>
        [GeneratedRegex(@"r[ée]p[èée]te|redis|pronon|essai|essa(?:ie|ye)|vas-y|\bdis-le\b|repite|pronuncia", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex SuiteDeRedire();

        /// <summary>La suite de « À toi, … » qui demande autre chose que de redire (écrire, traduire, inventer, répondre).</summary>
        [GeneratedRegex(@"[ée]cri|\btape|tradu|conjug|phrase|r[ée]pond|choisi|trouve|compl[èe]te|invente|en\s+fran[çc]ais|veut\s+dire|\bavec\b|pluriel|f[ée]minin|masculin|contraire|\bmets|mettre|devine", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex SuiteAutreQueRedire();

        /// <summary>#114 v2 (Ismail) : la phrase qui introduit le mot est une consigne de production ou de compréhension
        /// (« dis-moi ce que tu as compris », « je commence : », « voici un exemple »), pas une écoute à redire.</summary>
        [GeneratedRegex(@"\bcompr(?:is|ends?)\b|\bdis-moi\b|\braconte|\bpr[ée]sente|\bje\s+commence|\bexemple|\bvoici\s+un", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ConsigneDeProduction();

        /// <summary>
        /// #114 : l'ordre et le mot dans LA MÊME balise, l'ordre suivi de « : » (« [ES]Vale, vamos a practicar. Repite:
        /// perro.[/ES] »). Le mot va du « : » à la fin de la balise.
        /// </summary>
        [GeneratedRegex(@"\[ES\][^\[]*?\b(?:rep[ií]te(?:lo|la)?|repetid|pronuncia(?:lo|la)?|(?<=(?:\[ES\]|[.!¡]|\b(?:ahora|vale|bien|bueno|venga|vamos))[\s,]*)di)(?:\s+(?:conmigo|despu[ée]s\s+de\s+m[ií]))?\s*:\s*(?<texte>[^\[:]+?)\s*\[/ES\]",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
        private static partial Regex OrdreDansLaBalise();

        /// <summary>« Répète : [ES]ser[/ES] ou [ES]estar[/ES] ? » : un choix, pas un mot à redire.</summary>
        [GeneratedRegex(@"^\s*(?:,\s*)?(?:ou|o|or)\s+\[ES\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex UnChoix();

        /// <summary>#114 v2 (Omar) : « [ES]Di: sí o no.[/ES] », « verdadero o falso » : un choix écrit DANS la cible.</summary>
        [GeneratedRegex(@"\S\s+(?:o|ou|or|u)\s+\S", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ChoixDansLaCible();

        /// <summary>#114 v2 (Omar) : « [ES]Repite: el pretérito de ir.[/ES] » : une consigne d'exercice, pas un mot à dire (dans la balise seulement).</summary>
        [GeneratedRegex(@"\b(?:contrario|pret[ée]rito|presente|futuro|palabra|significa|frase|conjug\w*|plural|singular|femenino|masculino)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Consigne();

        /// <summary>« Réessaie » qui suit une écoute (« en m'écoutant », « après moi ») : toujours une demande de redire.</summary>
        [GeneratedRegex(@"[ée]coutant|apr[èe]s\s+moi|conmigo|after\s+me", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ApresUneEcoute();

        /// <summary>#114 v2 (Omar) : « Non, ce n'est pas [ES]soy[/ES]. Réessaie ! » : la correction d'un exercice, pas une prononciation.</summary>
        [GeneratedRegex(@"\b(?:ce\s+n.est\s+pas|tu\s+as\s+(?:[ée]crit|dit|mis|conjugu[ée])|attention\s+[àa]|pas\s+le\s+bon)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Correction();

        /// <summary>Une question ou un trou à remplir n'est pas un mot à répéter.</summary>
        [GeneratedRegex(@"[¿?]|_{2,}|…|\.\.\.")]
        private static partial Regex QuestionOuTrou();

        /// <summary>« Répète en espagnol : … » : cherché dans la PHRASE de la demande seulement (« Attention, en espagnol le rr se roule » APRÈS la demande ne bloque pas : essai 1 de #114).</summary>
        [GeneratedRegex(@"\ben\s+(?:espagnol|anglais|allemand|italien)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex EnLangueEtrangere();

        /// <summary>
        /// « Dis-le en français », « comment on dit… », « ça veut dire quoi ? », « traduis » : une traduction ou un sens, pas une
        /// prononciation. #114 v2 (Omar) : cherché du début de la phrase de la demande jusqu'à la FIN du message (« Répète :
        /// [ES]el perro[/ES]. Et maintenant, dis-le en français ! »).
        /// </summary>
        [GeneratedRegex(@"\ben\s+(?:français|francais)\b|\bcomment\s+(?:on\s+dit|dit[- ]on|tu\s+dis|se\s+dit)\b|\bveut\s+dire\s*(?:quoi)?\s*\?|\bsignifie\b[^.!]*\?|\btradu\w*|\bqu.as-tu\s+entendu\b|\bqu.est-ce\s+que\s+tu\s+(?:as\s+)?entend",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex PasUnePrononciation();

        [GeneratedRegex(@"\[/?[A-Z_]+\]")]
        private static partial Regex Balise();

        [GeneratedRegex(@"[^\p{L}' ’-]")]
        private static partial Regex HorsLettres();

        [GeneratedRegex(@"\s+")]
        private static partial Regex Espaces();

        /// <summary>
        /// Le mot ou la courte phrase à dire, lu dans le dernier message du professeur, SANS AUCUN APPEL. Null : pas une
        /// demande de prononciation (aucun ordre, une traduction, une question de sens, rien à dire de précis, trop long).
        ///
        /// SEULEMENT un ordre explicite de répéter ou de prononcer, avec la balise de l'espagnol juste après lui (« Répète :
        /// [ES]el coche[/ES] ») ou collée juste avant lui en fin de phrase (« [ES]el coche[/ES]. Répète ! »). Ni guillemets, ni
        /// tableau, ni balise ailleurs dans le message. Une question (« ¿…? ») ou un trou (« ___ ») n'est jamais une cible.
        /// </summary>
        /// <param name="paroleAvant">
        /// Le message du professeur d'AVANT (#114 v2, Omar) : « réessaie » seul ne compte que s'il était déjà une demande de
        /// prononciation ; sinon c'est la correction d'un exercice (« Non, ce n'est pas [ES]soy[/ES]. Réessaie ! »).
        /// </param>
        public static string? CibleADire(string? parole, string langue, string? paroleAvant = null)
        {
            if (string.IsNullOrWhiteSpace(parole) || LangueDuCours(langue) is null) return null;

            var fin = parole[Math.Max(0, parole.Length - ParoleMax)..];

            var dansLaBalise = false;
            // #114 3e v3 : quand le mot seul AVANT l'ordre (forme séparée) et la balise APRÈS l'ordre partagent le même
            // ordre, le mot d'avant prime (« [ES]perro[/ES] [ES]Repítela tú.[/ES] [ES]Te escucho.[/ES] » → perro) ;
            // sinon la demande la plus tardive l'emporte.
            var avantOrdre = BalisePuisOrdreSepare().Matches(fin).LastOrDefault();
            var apresOrdre = OrdrePuisBalise().Matches(fin).LastOrDefault();
            var demande = avantOrdre is not null && (apresOrdre is null || avantOrdre.Index + avantOrdre.Length > apresOrdre.Index)
                ? avantOrdre
                : apresOrdre ?? BalisePuisOrdre().Matches(fin).LastOrDefault() ?? avantOrdre;
            if (demande is null)
            {
                demande = OrdreDansLaBalise().Matches(fin).LastOrDefault();
                dansLaBalise = demande is not null;
            }
            demande ??= ATonTour(fin);
            demande ??= ParStructure(fin);
            if (demande is null || UnChoix().IsMatch(fin[(demande.Index + demande.Length)..])) return null;

            // #114 : « en espagnol » se cherche dans la PHRASE de la demande, pas dans tout le message (« répète-le après
            // moi : [ES]perro[/ES] ↵ Attention, en espagnol le rr se roule » était refusé).
            if (EnLangueEtrangere().IsMatch(Balise().Replace(PhraseDe(fin, demande.Index, demande.Length), " "))) return null;

            // #114 v2 (Omar) : les autres motifs (« veut dire », « en français », « traduis »…) de la phrase jusqu'à la fin.
            var debutPhrase = demande.Index > 0 ? fin.LastIndexOfAny(FinsDePhrase, demande.Index - 1) + 1 : 0;
            if (PasUnePrononciation().IsMatch(Balise().Replace(fin[debutPhrase..], " "))) return null;

            var texte = demande.Groups["texte"];
            var cible = texte.Value;
            if (QuestionOuTrou().IsMatch(cible) || cible.Contains('(') || ChoixDansLaCible().IsMatch(Balise().Replace(cible, " "))) return null;
            if (dansLaBalise && Consigne().IsMatch(cible)) return null;

            // #114 v2 (Omar) : « réessaie » seul suit forcément une demande de prononciation, jamais une correction.
            if (demande.Groups["reessai"].Success && !ApresUneEcoute().IsMatch(demande.Value.Remove(texte.Index - demande.Index, texte.Length))
                && (CibleADire(paroleAvant, langue) is null || Correction().IsMatch(fin[debutPhrase..demande.Index])))
                return null;

            return Propre(cible);
        }

        /// <summary>
        /// #114 KO lot 12 : « [ES]perro[/ES] ↵↵ À toi ! » en fin de message. #114 v2 (Ismail) :
        /// - « À toi, … » avec une suite : retenu SEULEMENT si la suite est un ordre de redire (liste blanche : répète, redis,
        ///   essaie, prononce, « dernier essai »…) — « À toi, présente-toi / mets-le au pluriel / épelle-le » ne le sont pas ;
        /// - « À toi » seul : retenu seulement si la PHRASE qui introduit le mot (depuis la dernière fin de phrase) fait
        ///   écouter, sans consigne de production (« dis-moi ce que tu as compris », « je commence : », « voici un exemple »).
        ///   Pas une fenêtre de N caractères : elle attrapait « Bonne prononciation ! » du tour d'avant.
        /// </summary>
        private static Match? ATonTour(string fin)
        {
            var m = BalisePuisATon().Match(fin);
            if (!m.Success) return null;

            if (m.Groups["suite"].Success)
            {
                var suite = m.Groups["suite"].Value;
                return SuiteDeRedire().IsMatch(suite) && !SuiteAutreQueRedire().IsMatch(suite) ? m : null;
            }

            // #114 v3 (Ismail) : « À toi » seul après une PHRASE entière (« Écoute ma réponse : [ES]Tengo doce años[/ES]. À toi ! »)
            // = modèle à imiter, pas une répétition. Seul un mot ou deux (« perro », « el perro ») vaut demande de redire.
            if (m.Groups["texte"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length > 2) return null;

            var phrase = PhraseQuiIntroduit(fin, m.Index);
            return EcouteAvant().IsMatch(phrase) && !ConsigneDeProduction().IsMatch(phrase) ? m : null;
        }

        /// <summary>
        /// #114 KO lot 15 (4e réouverture, 5e) — CAUSE PROFONDE : les formes ci-dessus reconnaissent des FORMULES (une liste
        /// fermée de mots entre l'ordre et la balise : « after me » oui, « after moi » non ; un ordre après le modèle qui
        /// FINIT la phrase : « Repite. » oui, « Repite, por favor. » non). Ici, la STRUCTURE : un modèle [ES]…[/ES] (mot ou
        /// courte phrase) et, dans la phrase qui l'introduit OU dans la phrase qui le suit, un VERBE DE RÉPÉTITION (FR / ES /
        /// EN, conjugué ou non) qui ouvre cette phrase, suivi d'au plus <see cref="LienMots"/> mots quelconques, sans
        /// consigne de transformation ou de production (<see cref="AutreChoseQueRedire"/> : traduire, écrire, conjuguer,
        /// mettre au pluriel, utiliser dans une phrase, répondre…). Les balises autour de l'ordre ne comptent pas.
        /// </summary>
        private static Match? ParStructure(string fin)
        {
            var blocs = BlocEspagnol().Matches(fin);
            for (var i = blocs.Count - 1; i >= 0 && i >= blocs.Count - 4; i -= 1)
            {
                var bloc = blocs[i];
                var modele = bloc.Groups["texte"].Value;
                // Le bloc qui porte l'ordre (« [ES]Repite, por favor.[/ES] ») n'est pas le modèle.
                if (Propre(modele) is null || OrdreQuiOuvre().IsMatch(Balise().Replace(modele, " ").Trim())) continue;
                // #114 5e v2 (Ismail, point 4) : un élément d'une LISTE (« [ES]rojo[/ES], [ES]verde[/ES] », « [ES]lunes[/ES]
                // [ES]martes[/ES] ») n'est pas un modèle unique à redire.
                if ((i > 0 && DansUneListe(fin, blocs[i - 1], bloc)) || (i < blocs.Count - 1 && DansUneListe(fin, bloc, blocs[i + 1]))) continue;

                // Avant : la phrase qui introduit le modèle, de la dernière fin de phrase jusqu'à la balise.
                var debut = bloc.Index > 0 ? fin.LastIndexOfAny(FinsDePhrase, bloc.Index - 1) + 1 : 0;
                if (OrdreValable(fin[debut..bloc.Index], avant: true)) return bloc;

                // Après : la phrase suivante (balises et blancs sautés), jusqu'à sa ponctuation finale comprise.
                var suite = fin[(bloc.Index + bloc.Length)..];
                var saut = SautApresModele().Match(suite).Length;
                var finPhrase = suite.IndexOfAny(FinsDePhrase, saut);
                var phrase = suite[saut..(finPhrase < 0 ? suite.Length : finPhrase + 1)];
                // Un ordre APRÈS ne désigne le bloc d'avant que si ce bloc est ANNONCÉ comme un modèle (« Vamos a escuchar
                // otra frase. », « Écoute : », « Voici la phrase : ») : sinon c'est la parole du professeur (« [ES]Muy bien.[/ES]
                // [ES]Repítelo.[/ES] », « [ES]Gracias, Adam.[/ES] Répète-le » : grille d'Ismail, lot 14).
                // #114 5e v2 (Ismail, points 2-3) : l'annonce n'est ni un compliment du tour d'avant (« Très bonne prononciation !
                // [ES]¡Perfecto![/ES] Répète-le. ») ni la phrase de l'élève (« Écoute ta phrase : … Répète-la en corrigeant. »).
                var intro = PhraseQuiIntroduit(fin, bloc.Index);
                if (OrdreValable(phrase, avant: false) && AnnonceApres().IsMatch(intro) && !ComplimentOuSaPhrase().IsMatch(intro)) return bloc;
            }
            return null;
        }

        /// <summary>Deux blocs voisins reliés par une virgule, « y / et », ou un simple espace sans ponctuation finale = une liste.</summary>
        private static bool DansUneListe(string fin, Match gauche, Match droite)
        {
            var entre = fin[(gauche.Index + gauche.Length)..droite.Index];
            if (OrdreQuiOuvre().IsMatch(Balise().Replace(gauche.Groups["texte"].Value, " ").Trim())
                || OrdreQuiOuvre().IsMatch(Balise().Replace(droite.Groups["texte"].Value, " ").Trim())) return false;
            if (SeparateurDeListe().IsMatch(entre)) return true;
            return entre.Length > 0 && entre.All(c => c is ' ' or '\t')
                && !FinDePhrase().IsMatch(gauche.Groups["texte"].Value) && !FinDePhrase().IsMatch(droite.Groups["texte"].Value);
        }

        [GeneratedRegex(@"^[ \t]*(?:,|;|\b(?:y|et|e|o|ou|and)\b)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex SeparateurDeListe();

        [GeneratedRegex(@"[.!?…]\s*$")]
        private static partial Regex FinDePhrase();

        /// <summary>Annonce d'un modèle pour un ordre APRÈS : comme <see cref="ModeleAnnonce"/>, sans « prononciation / roulé / le son » (compliments).</summary>
        [GeneratedRegex(@"[ée]cout|\bescuch|apr[èe]s\s+moi|\b(?:frase|palabra|phrase|mot|voici|r[ée]p[ée]tition|repetici[oó]n)\b|\baqu[ií]\s+(?:tienes|va)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex AnnonceApres();

        [GeneratedRegex(@"\b(?:bonne|bon\s+travail|bravo|super|parfait|tr[èe]s\s+bien|muy\s+bien|genial|excelente|perfect[oa]?|tu\s+as\s+dit|ta\s+phrase|ta\s+r[ée]ponse|has\s+dicho|tu\s+frase|tu\s+respuesta)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ComplimentOuSaPhrase();

        /// <summary>L'ordre ouvre la phrase, puis au plus <see cref="LienMots"/> mots sans transformation ni question.</summary>
        private static bool OrdreValable(string morceau, bool avant)
        {
            var texte = Balise().Replace(morceau, " ").Trim();
            var m = OrdreQuiOuvre().Match(texte);
            if (!m.Success) return false;

            var lien = texte[(m.Index + m.Length)..];
            // Avant le modèle, la phrase s'arrête à la balise : le lien finit par « : » ou rien. Après, par « ! . … » ou rien.
            if (lien.Contains('?') || lien.Contains('¿')) return false;
            // « Repite la palabra correcta: soy o estoy » (Ismail N9) : un choix entre deux mots n'est pas un modèle.
            if (AutreChoseQueRedire().IsMatch(texte) || ChoixDansLaCible().IsMatch(lien)) return false;
            // #114 5e v2 (Ismail, point 4) : « Répète-les » = plusieurs modèles (liste), pas une cible unique.
            if (PronomPluriel().IsMatch(m.Value)) return false;
            // #114 5e v2 (Ismail, point 1) : le lien est un SAC DE MOTS NEUTRES (liste fermée, ordre libre, ≤ 5) ; tout
            // autre mot (« avec ton prénom », « à la forme nosotros », « en corrigeant », « les jours ») = autre chose.
            var mots = Mot().Matches(ExpressionNeutre().Replace(lien, " ")).Select(x => x.Value).ToList();
            return mots.Count <= LienMots && mots.All(MotNeutre) && (avant || !lien.Contains(':'));
        }

        /// <summary>Le lien entre l'ordre et le modèle : « after moi », « bien fort », « por favor », « en voz alta »…</summary>
        private const int LienMots = 5;

        /// <summary>Un prénom (majuscule) ou un mot de la liste fermée <see cref="MotsNeutres"/>.</summary>
        private static bool MotNeutre(string mot) => char.IsUpper(mot[0]) || MotsNeutres.Contains(mot);

        /// <summary>
        /// Politesse, manière, « toi / tú / ahora », mots qui désignent le modèle, indices de prononciation. Liste FERMÉE :
        /// un mot absent rend la consigne « autre chose que redire » (null), jamais l'inverse.
        /// </summary>
        private static readonly HashSet<string> MotsNeutres = new(StringComparer.OrdinalIgnoreCase)
        {
            // manière
            "bien", "fort", "très", "doucement", "lentement", "tranquillement", "calmement", "clairement", "exactement",
            "encore", "aussi", "juste", "vite", "despacio", "despacito", "lento", "lentamente", "claro", "claramente",
            "alto", "fuerte", "exactamente", "más", "mas", "slowly", "again", "aloud", "loud", "out", "clearly",
            // toi / maintenant
            "toi", "tú", "tu", "ahora", "maintenant", "now", "conmigo", "with", "me",
            // le modèle
            "la", "le", "l", "lo", "cette", "ce", "cet", "esta", "este", "esa", "ese", "phrase", "frase", "palabra", "mot",
            "là", "it", "this", "word", "sentence",
            // indices de prononciation (« en roulant le r », « marcando la erre »)
            "en", "r", "rr", "erre", "jota", "son", "sonido", "roulant", "marcando", "accent", "acento", "tonique", "tónico",
            "please",
        };

        /// <summary>Expressions neutres de plusieurs mots, retirées avant de compter le lien.</summary>
        [GeneratedRegex(@"mot\s+pour\s+mot|palabra\s+por\s+palabra|s['’]il\s+te\s+pla[iî]t|s['’]il\s+vous\s+pla[iî]t|por\s+favor|en\s+voz\s+alta|[àa]\s+voix\s+haute|encore\s+une\s+fois|une\s+(?:autre\s+)?fois|una\s+vez|otra\s+vez|de\s+nouveau|de\s+nuevo|apr[èe]s\s+moi|after\s+(?:moi|me)|despu[ée]s\s+de\s+m[ií]|comme\s+moi|como\s+yo",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ExpressionNeutre();

        [GeneratedRegex(@"-\s*les\b|(?:lo|la)s\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex PronomPluriel();

        /// <summary>Le modèle est annoncé : écoute (<see cref="EcouteAvant"/>) ou « la phrase / le mot / voici / la répétition ».</summary>
        [GeneratedRegex(@"[ée]cout|\bescuch|apr[èe]s\s+moi|\bpronon|\broul[ée]|\ble\s+son\b|\b(?:frase|palabra|phrase|mot|voici|r[ée]p[ée]tition|repetici[oó]n)\b|\baqu[ií]\s+(?:tienes|va)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ModeleAnnonce();

        [GeneratedRegex(@"\[ES\](?<texte>[^\[]*?)\[/ES\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
        private static partial Regex BlocEspagnol();

        /// <summary>Blancs, ponctuation et balises entre le modèle et la phrase qui le suit.</summary>
        [GeneratedRegex(@"^(?:[\s.,:;!…]|\[/?ES\])*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex SautApresModele();

        /// <summary>
        /// Un verbe de répétition qui OUVRE la phrase (amorce courte permise : « Allez, », « Vale, », « D'accord Adam, »,
        /// « ¡ »). Il ne peut donc pas être conjugué à une autre personne (« tu répètes », « je te dis »).
        /// </summary>
        [GeneratedRegex(@"^\s*¡?\s*(?:[^,.!?:;\n\[]{1,25},\s*¡?\s*)?(?:r[ée]p[èée]t(?:e|es|ez|er|ons)|redis|redites|redire|prononce(?:s|z|r)?|rep[ií]t(?:e|a|an|amos)(?:lo|la|mela|melo)?|repetid|repetir|pron[uú]nci(?:a|ad)(?:lo|la)?|repeat|pronounce|say\s+after)(?!\p{L})(?:\s*-\s*(?:le|la|les|moi|nous|lo|la|it)(?!\p{L}))*",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex OrdreQuiOuvre();

        /// <summary>Une consigne qui demande AUTRE CHOSE que redire le modèle tel quel.</summary>
        [GeneratedRegex(@"trad[uú]|[ée]cri|escrib|consigne|correct|bonne\s+(?:forme|r[ée]ponse)|instruc|enunciado|haciendo|faisant|una\s+frase|une\s+phrase|conjug|plur|singul|f[ée]minin|femenin|mascul|contrair|contrari|phrase\s+avec|dans\s+une\s+phrase|en\s+una\s+frase|utilis|\b[uú]s[aá]|respon|r[ée]pond|contest|pregunt|question|invent|compl[ée]t|transform|rempla|chang|cambi|n[ée]gati|pass[ée]\b|pasado|futur|pret[ée]rit|imparfait|imperfect|en\s+fran[çc]ais|en\s+franc[ée]s|signif|veut\s+dire|\bsens\b|y\s+luego|et\s+ensuite|\bpuis\b|devine|adivin|\bmets\b|mettre|\bpon(?:la|lo)?\b|sans\s+regarder|de\s+m[ée]moire",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex AutreChoseQueRedire();

        [GeneratedRegex(@"\p{L}+")]
        private static partial Regex Mot();

        /// <summary>
        /// La cible du DERNIER message du professeur, avec celui d'avant pour juger un « réessaie » seul (#114 v2).
        /// <paramref name="parolesDuProfesseur"/> : ses messages dans l'ordre du fil, clôtures déjà retirées.
        /// </summary>
        public static string? CibleDuFil(IReadOnlyList<string?> parolesDuProfesseur, string langue) =>
            parolesDuProfesseur.Count == 0 ? null
                : CibleADire(parolesDuProfesseur[^1], langue, parolesDuProfesseur.Count > 1 ? parolesDuProfesseur[^2] : null);

        /// <summary>
        /// La phrase (ou les phrases) qui contient la demande : du dernier « . ! ? » ou saut de ligne avant elle jusqu'au
        /// prochain après elle, ponctuation finale comprise (« … : ça veut dire quoi ? »).
        /// </summary>
        private static string PhraseDe(string texte, int debut, int longueur)
        {
            var avant = debut > 0 ? texte.LastIndexOfAny(FinsDePhrase, debut - 1) + 1 : 0;
            var finDemande = debut + longueur;
            var apres = finDemande < texte.Length ? texte.IndexOfAny(FinsDePhrase, finDemande) : -1;
            return texte[avant..(apres < 0 ? texte.Length : apres + 1)];
        }

        /// <summary>
        /// La phrase qui introduit la balise commençant à <paramref name="index"/>, sans balises. #114 KO lot 14 : quand le
        /// mot est seul dans sa balise après « [ES]Escucha esta palabra.[/ES] ↵ », le morceau juste avant ne contient
        /// aucune lettre : on remonte alors à la phrase précédente (une seule phrase NON VIDE, jamais une fenêtre de N car.).
        /// </summary>
        private static string PhraseQuiIntroduit(string texte, int index)
        {
            var debut = index;
            string phrase;
            do
            {
                debut = debut > 0 ? texte.LastIndexOfAny(FinsDePhrase, debut - 1) : -1;
                phrase = Balise().Replace(texte[(debut + 1)..index], " ");
            }
            while (!phrase.Any(char.IsLetter) && debut > 0);
            return phrase;
        }

        private static readonly char[] FinsDePhrase = ['.', '!', '?', '\n'];

        /// <summary>Le texte à dire, sans ponctuation ni balise ; null s'il est vide ou trop long pour une « courte phrase ».</summary>
        public static string? Propre(string? cible)
        {
            if (string.IsNullOrWhiteSpace(cible)) return null;

            var texte = Espaces().Replace(HorsLettres().Replace(Balise().Replace(cible, " "), " "), " ").Trim(' ', '-', '\'', '’');
            if (texte.Length == 0) return null;

            var mots = texte.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var lettres = texte.Count(char.IsLetter);
            return mots.Length <= MotsMax && lettres is > 0 and <= LettresMax ? texte : null;
        }

        /// <summary>L'oreille, à l'aveugle : elle ne sait pas ce qui était demandé, et n'a pas le droit de corriger.</summary>
        public static string ConsigneEcoute(string langue)
        {
            var nom = Langues[langue].Nom;
            return $"You hear a French pupil (aged 6 to 17) learning {nom}, saying a short {nom} word or phrase aloud. Learners often get sounds wrong, so the result may not be correct {nom}: "
                + "transcribe EXACTLY the sounds you hear in IPA, sound by sound, without correcting them towards any known word or phrase. If nothing intelligible is said, give an empty string. "
                + "Reply with strict JSON on one line: {\"ipa\":\"<ipa>\"}";
        }

        /// <summary>Les prononciations de référence, variantes régionales comprises (Espagne et Amérique latine…).</summary>
        public static string ConsigneReference(string langue)
        {
            var nom = Langues[langue].Nom;
            return $"Give every standard pronunciation of this {nom} word or short phrase in IPA, as said in connected speech, including common regional variants (no stress marks, no syllable dots). "
                + "Reply with strict JSON on one line: {\"ipa\":[\"<variant 1>\",\"<variant 2>\"]}";
        }

        /// <summary>
        /// LA TOLÉRANCE : zéro son d'écart pour un mot court, un pour un mot ou une phrase moyenne, deux pour une phrase plus
        /// longue. Le juge refuse déjà trop (voix d'enfants, micro) : une phrase entière à l'identique serait presque
        /// toujours refusée.
        /// </summary>
        /// Resserrée le 30/11 (contrôle d'Omar) : « tango doce anos » (2 écarts sur 13) ne passe plus pour « Tengo doce años ».
        public static int Tolerance(int longueurReference) => longueurReference <= 5 ? 0 : longueurReference <= 15 ? 1 : 2;

        /// <summary>Lit la transcription de l'oreille et la compare aux références normalisées.</summary>
        public static VerdictSon Juger(string? reponse, string cible, IReadOnlySet<string> references, string langue)
        {
            var ipa = Normaliser(LireChaine(reponse, "ipa"), langue);
            var juste = ipa.Length > 0 && references.Any(r => Distance(r, ipa) <= Tolerance(r.Length));
            return new VerdictSon(cible, juste || ipa.Length == 0 ? string.Empty : $"/{ipa}/", juste);
        }

        /// <summary>Les références lues dans la réponse d'un modèle texte ; vide si illisible.</summary>
        public static IReadOnlySet<string> LireReferences(string? reponse, string langue)
        {
            var sortie = new HashSet<string>(StringComparer.Ordinal);
            var racine = Json(reponse);
            if (racine is null || !racine.Value.TryGetProperty("ipa", out var ipa)) return sortie;

            var valeurs = ipa.ValueKind switch
            {
                JsonValueKind.Array => ipa.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString() ?? string.Empty),
                JsonValueKind.String => [ipa.GetString() ?? string.Empty],
                _ => [],
            };

            foreach (var v in valeurs)
            {
                var propre = Normaliser(v, langue);
                if (propre.Length > 0) sortie.Add(propre);
            }

            return sortie;
        }

        /// <summary>
        /// CE QU'UN APPRENANT PEUT FAIRE VARIER SANS MAL PRONONCER est confondu : accent tonique, longueur, ouverture des
        /// voyelles, les « r », les allophones de l'espagnol (b/β, d/ð, g/ɣ), le seseo (θ/s) et le yeísmo (ʎ/ʝ/j), les
        /// consonnes doubles de l'italien, ich/ach en allemand. Pour l'anglais : la même normalisation que le primaire.
        /// </summary>
        public static string Normaliser(string? ipa, string langue)
        {
            if (string.IsNullOrWhiteSpace(ipa)) return string.Empty;
            if (string.Equals(langue, "en", StringComparison.OrdinalIgnoreCase)) return RegleVerificationSon.NormaliserIpaAnglaise(ipa);

            var texte = ipa.Normalize(NormalizationForm.FormC).ToLowerInvariant()
                .Replace("tʃ", "C").Replace("ʧ", "C").Replace("dʒ", "J").Replace("ʤ", "J").Replace("ts", "Z").Replace("ʦ", "Z").Replace("dz", "D")
                .Replace("ç", "x") // avant la décomposition, qui en ferait un « c »
                .Replace("ɾɾ", "r").Replace("rr", "r"); // un « rr » écrit en double reste le r roulé

            var sortie = new StringBuilder(texte.Length);
            foreach (var c in texte.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpaceSeparator
                    or UnicodeCategory.OtherPunctuation or UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation
                    or UnicodeCategory.ClosePunctuation or UnicodeCategory.ModifierLetter or UnicodeCategory.ModifierSymbol) continue;

                char? forme = c switch
                {
                    'β' => 'b',
                    'ð' => 'd',
                    'ɣ' or 'ɡ' => 'g',
                    // LE R ROULÉ RESTE DISTINCT (contrôle d'Omar, 30/11) : « perro » n'est pas « pero », « carro » n'est pas
                    // « caro ». C'est LA difficulté classique de l'espagnol. Devant une consonne ou en fin de mot, la
                    // différence n'a pas de sens en espagnol : elle est confondue plus bas.
                    'r' => 'R',
                    'ɾ' or 'ʁ' or 'ʀ' or 'ɹ' => 'r',
                    'ɐ' or 'ɑ' or 'æ' or 'ʌ' => 'a',
                    'ɛ' or 'ə' or 'ɘ' => 'e',
                    'ɔ' => 'o',
                    'ɪ' => 'i',
                    'ʊ' => 'u',
                    'ʏ' => 'y',
                    'œ' => 'ø',
                    'θ' or 'z' => 's',
                    'ʎ' or 'ʝ' or 'ɟ' => 'j',
                    'ŋ' => 'n', // « tengo » [teŋgo] ; le « ñ » (ɲ) reste distinct : « años » n'est pas « anos »
                    'ç' or 'χ' => 'x',
                    'w' => 'u',
                    'ˈ' or 'ˌ' or 'ː' or 'ˑ' or '.' or '/' or '[' or ']' or '-' or '‿' or '(' or ')' => null,
                    _ => c,
                };

                if (forme is not { } f) continue;

                // Les consonnes doubles (italien « macchina », « gatto ») se disent comme une seule, pour ce juge.
                if (sortie.Length > 0 && sortie[^1] == f && !"aeiouyø".Contains(f)) continue;
                sortie.Append(f);
            }

            // Le r roulé ne compte que devant une voyelle (« perro », « rojo ») ; ailleurs (« por favor ») il vaut le r simple.
            for (var i = 0; i < sortie.Length; i += 1)
            {
                if (sortie[i] == 'R' && (i + 1 >= sortie.Length || !"aeiouyø".Contains(sortie[i + 1]))) sortie[i] = 'r';
            }

            return sortie.ToString();
        }

        /// <summary>La distance d'édition entre deux suites de sons (insertion, suppression, remplacement).</summary>
        public static int Distance(string a, string b)
        {
            var precedente = new int[b.Length + 1];
            var courante = new int[b.Length + 1];
            for (var j = 0; j <= b.Length; j += 1) precedente[j] = j;

            for (var i = 1; i <= a.Length; i += 1)
            {
                courante[0] = i;
                for (var j = 1; j <= b.Length; j += 1)
                {
                    var cout = a[i - 1] == b[j - 1] ? 0 : 1;
                    courante[j] = Math.Min(Math.Min(courante[j - 1] + 1, precedente[j] + 1), precedente[j - 1] + cout);
                }

                (precedente, courante) = (courante, precedente);
            }

            return precedente[b.Length];
        }

        /// <summary>
        /// Ce qui s'écrit dans le message de l'élève, à la place de ce que le micro a compris : jamais la transcription
        /// brute. L'écran le reconnaît (<c>estPrononciationEnLangue</c>, VerdictSon.js) et n'affiche que le verdict.
        /// </summary>
        public static string TexteDeLEleve(VerdictSon verdict) =>
            verdict.Juste ? $"J'ai prononcé « {verdict.Attendu} »." : $"J'ai essayé de prononcer « {verdict.Attendu} ».";

        /// <summary>
        /// #129 (Adam, 04/12) : le message est-il le texte de <see cref="TexteDeLEleve"/> (ce qui précède les faits du code,
        /// « \n\n[ ») ? Il cite le MODÈLE du professeur, pas ce que l'élève a écrit ni ce que le micro a transcrit : il ne
        /// corrige aucun mot ✗ et n'est pas une faute. Renvoie (phrase demandée, juste) ou null.
        /// </summary>
        public static (string Attendu, bool Juste)? LireVerdict(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return null;
            var fin = message.IndexOf("\n\n[", StringComparison.Ordinal);
            var m = VerdictDuTexte().Match(fin >= 0 ? message[..fin] : message);
            return m.Success ? (m.Groups["a"].Value, m.Groups["e"].Length == 0) : null;
        }

        [GeneratedRegex(@"^\s*J['’]ai\s+(?:(?<e>essayé\s+de\s+prononcer)|prononcé)\s+«\s*(?<a>.+?)\s*»\s*\.?\s*$", RegexOptions.Singleline)]
        private static partial Regex VerdictDuTexte();

        /// <summary>Le fait donné au professeur pour ce tour (jamais persisté).</summary>
        /// <param name="entenduConnu">false quand le verdict est rebâti du message (#129) : ce que le micro a entendu est inconnu,
        /// jamais « rien de clair entendu » (CORRIGER Ismail #127).</param>
        public static string FaitPourLeProfesseur(VerdictSon verdict, string langue, bool entenduConnu = true)
        {
            var etiquette = langue.ToUpperInvariant();
            var francais = Langues.TryGetValue(langue, out var l) ? l.Francais : "la langue";

            return verdict.Juste
                ? $"[Fait pour ce tour, qui l'emporte sur le rappel précédent : un outil a écouté la voix de l'élève : il a bien prononcé « {verdict.Attendu} » en {francais}, ce que tu lui as demandé de dire. "
                  + "Son écran affiche déjà « Bonne prononciation » : félicite-le en une phrase, ne le lui fais PAS redire, et passe à la suite. Ne juge pas l'orthographe : il a parlé, il n'a rien écrit. Ne parle jamais de cet outil à l'élève.]"
                : $"[Fait pour ce tour, qui l'emporte sur le rappel précédent : un outil a écouté la voix de l'élève : sa prononciation de « {verdict.Attendu} » n'était pas encore juste"
                  + (!entenduConnu ? string.Empty : string.IsNullOrEmpty(verdict.Entendu) ? " (rien de clair entendu)" : $" (entendu : {verdict.Entendu})") + ". "
                  + $"Son écran affiche « Mauvaise prononciation ». Ne le gronde pas et ne parle pas d'orthographe : redis le mot toi-même dans sa balise ([{etiquette}]{verdict.Attendu}[/{etiquette}]) et fais-le réessayer, avec encouragement. "
                  + "S'il vient déjà de réessayer deux fois, encourage-le et passe à la suite. Ne parle jamais de cet outil à l'élève.]";
        }

        private static string LireChaine(string? reponse, string propriete)
        {
            var racine = Json(reponse);
            return racine is { } r && r.TryGetProperty(propriete, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
        }

        private static JsonElement? Json(string? reponse)
        {
            if (string.IsNullOrWhiteSpace(reponse)) return null;

            var debut = reponse.IndexOf('{');
            var fin = reponse.LastIndexOf('}');
            if (debut < 0 || fin <= debut) return null;

            try
            {
                using var document = JsonDocument.Parse(reponse[debut..(fin + 1)]);
                return document.RootElement.Clone();
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
