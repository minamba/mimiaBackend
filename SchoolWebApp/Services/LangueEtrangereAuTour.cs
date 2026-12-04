using System.Text;
using System.Text.RegularExpressions;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LES FAITS DU TOUR D'UN COURS DE LANGUE ÉTRANGÈRE — retest KO d'Adam du lot 5 (30/11/2026, #94 #95 #97 #98).
    ///
    /// LE BLOC « LangueEtrangereEcriteEtParlee » PART BIEN (socle de tous les professeurs de langue étrangère), mais il
    /// est loin dans le prompt système, et la spécialité espagnole dit juste avant « les corrections : en français ;
    /// l'espagnol dans l'ardoise ou la balise ». Le modèle suit la règle la plus proche et la plus simple : ~90 % de
    /// français en 3e et en seconde, « hable » validé, « la coche » laissé. Une consigne ne vaut pas un fait : le code
    /// calcule ici, AU TOUR, ce qui est vérifiable (forme tapée sans accent, genre d'un nom piège, ¿ oublié, part de
    /// langue due à la classe ou demandée par l'élève, trous du tableau, « apprendre à dire ») et le dit au professeur
    /// juste avant sa réponse. Aucun fait = aucun jeton de plus.
    ///
    /// PORTÉE : générique (tous les professeurs de langue étrangère) pour la part de langue, les trous du tableau et
    /// « apprendre à dire » ; espagnol pour l'orthographe et le genre (lexique propre à la langue, extensible).
    /// </summary>
    public static partial class LangueEtrangereAuTour
    {
        private static readonly Dictionary<string, string> NomDeLaLangue = new(StringComparer.Ordinal)
        {
            ["en"] = "anglais", ["es"] = "espagnol", ["de"] = "allemand", ["it"] = "italien", ["zh"] = "chinois",
            ["ar"] = "arabe",
        };

        /// <summary>Le nom de la langue enseignée par ce professeur (« espagnol »), ou null (français, pas une langue).</summary>
        public static string? NomDeLaLangueDu(string? agentSlug) =>
            PromptsPedagogiques.LangueDe(agentSlug) is { } l && l != "fr" ? NomDeLaLangue.GetValueOrDefault(l, "la langue") : null;

        // ------------------------------------------------------------------ compréhension orale : langue de la question (D11)

        /// <summary>
        /// D11 (audit espagnol 2, tranché par Min's le 04/12/2026) : la langue de la QUESTION de compréhension orale suit la
        /// classe, en espagnol seulement. 5e (et avant) : en français. 4e : en espagnol simple, redonnée en français s'il
        /// bloque. 3e (et lycée) : en espagnol. À tous les niveaux, sa réponse est acceptée en français OU en espagnol.
        /// Remplace, pour l'espagnol, la puce « QUESTIONNE APRÈS, EN FRANÇAIS » de la consigne d'écoute (commune aux
        /// langues) ; null = règle commune inchangée (autre langue, ou classe inconnue).
        /// La question en espagnol part dans sa PROPRE balise [ES] avec « Según el texto » / « Dime lo que has entendido » :
        /// sans ces mots, l'écran (ardoise.js, QUESTION_SUR_L_ECOUTE) la cache comme une suite du passage lu.
        /// </summary>
        public static string? QuestionDeComprehension(string? agentSlug, string? niveau)
        {
            if (PromptsPedagogiques.LangueDe(agentSlug) != "es") return null;
            var rang = RangDeClasse(niveau);
            if (rang == 0) return null;
            var classe = rang switch
            {
                6 => "6e", 7 => "5e", 8 => "4e", 9 => "3e", 10 => "seconde", 11 => "première", _ => "terminale",
            };
            const string BaliseQuestion = "dans sa PROPRE balise [ES], juste après le passage, en commençant par "
                + "« Según el texto, … » ou « Dime lo que has entendido » (sans ces mots, l'écran la cache comme une suite "
                + "du passage)";
            var question = rang <= 7
                ? $"QUESTIONNE APRÈS, EN FRANÇAIS (il est en {classe}). Ta question de compréhension est en français, hors "
                    + "de la balise [ES] : il débute, une question en espagnol testerait deux choses à la fois."
                : rang == 8
                    ? $"QUESTIONNE APRÈS, EN ESPAGNOL SIMPLE (il est en {classe}). Une question courte, avec des mots qu'il "
                        + $"connaît, {BaliseQuestion}. S'il bloque sur la question (il ne la comprend pas, répond à côté ou "
                        + "te le dit), redonne-la EN FRANÇAIS."
                    : $"QUESTIONNE APRÈS, EN ESPAGNOL (il est en {classe}), {BaliseQuestion}. S'il ne la comprend pas, "
                        + "redis-la plus simplement, en espagnol.";
            return question + " SA RÉPONSE EST ACCEPTÉE EN FRANÇAIS OU EN ESPAGNOL, au choix : tu juges ce qu'il a "
                + "compris, jamais la langue de sa réponse, et tu ne lui demandes pas de répondre dans l'autre langue.";
        }

        /// <summary>
        /// Le rappel du tour pendant une écoute ouverte (D11), ou null : la langue de la question passe avant le fait
        /// « LANGUE DE CE MESSAGE » (qui demande les questions dans la langue dès la 3e, ou quand il écrit en espagnol).
        /// </summary>
        public static string? RappelQuestionDeComprehension(string? agentSlug, string? niveau) =>
            QuestionDeComprehension(agentSlug, niveau) is { } regle
                ? $"[QUESTION DE COMPRÉHENSION — {regle} Pour cette question, cette règle passe avant « LANGUE DE CE MESSAGE ».]"
                : null;

        // ------------------------------------------------------------------ orthographe (espagnol)

        /// <summary>
        /// Formes tapées SANS accent / sans ñ qui ne sont PAS des mots espagnols (aucune ambiguïté) → forme juste.
        /// Les paires ambiguës (esta/está, si/sí, el/él, tu/tú) ne sont pas ici : leur sens dépend de la phrase.
        /// </summary>
        private static readonly Dictionary<string, string> SansAccent = new(StringComparer.OrdinalIgnoreCase)
        {
            ["espanol"] = "español", ["espanola"] = "española", ["frances"] = "francés", ["ingles"] = "inglés",
            ["aleman"] = "alemán", ["anos"] = "años", ["ano"] = "año", ["manana"] = "mañana", ["nino"] = "niño",
            ["nina"] = "niña", ["ninos"] = "niños", ["senor"] = "señor", ["senora"] = "señora", ["espana"] = "España",
            ["pequeno"] = "pequeño", ["pequena"] = "pequeña", ["companero"] = "compañero", ["companera"] = "compañera",
            ["tambien"] = "también", ["despues"] = "después", ["ademas"] = "además", ["jamas"] = "jamás",
            ["todavia"] = "todavía", ["aqui"] = "aquí", ["alli"] = "allí", ["ahi"] = "ahí", ["facil"] = "fácil",
            ["dificil"] = "difícil", ["musica"] = "música", ["arbol"] = "árbol", ["lapiz"] = "lápiz",
            ["cancion"] = "canción", ["leccion"] = "lección", ["corazon"] = "corazón", ["habitacion"] = "habitación",
            ["telefono"] = "teléfono", ["numero"] = "número", ["pagina"] = "página", ["sabado"] = "sábado",
            ["miercoles"] = "miércoles", ["platano"] = "plátano", ["rapido"] = "rápido",
            ["ultimo"] = "último", ["proximo"] = "próximo",
            // Audit espagnol 2 (D8, « vi una pelicula ») : noms et adjectifs accentués courants au collège, jamais des mots
            // sans leur accent (« medico » n'existe que comme verbe rare, « yo medico » : même choix que numero / ultimo).
            ["pelicula"] = "película", ["peliculas"] = "películas", ["medico"] = "médico", ["medicos"] = "médicos",
            ["sabados"] = "sábados", ["matematicas"] = "matemáticas", ["informatica"] = "informática",
            // Pas « simpatico » : un mot vu ici n'est plus relu par l'accord (#104, « mi abuela es simpatico » → accord).
            ["lampara"] = "lámpara", ["boligrafo"] = "bolígrafo", ["rapida"] = "rápida", ["examenes"] = "exámenes", ["jovenes"] = "jóvenes", ["musicas"] = "músicas",
            ["dias"] = "días", ["tio"] = "tío", ["tia"] = "tía",
            ["yamo"] = "llamo", ["yama"] = "llama", ["yamas"] = "llamas",
            // #94 : les autres personnes d'estar sans accent ne sont jamais des mots (≠ esta/estas, voir EstarSansAccent).
            ["estan"] = "están", ["estais"] = "estáis",
        };

        /// <summary>
        /// Audit 1105 (C3, « ayer comi paella » au micro, KO) : le passé des verbes en -er/-ir SANS accent n'est jamais un mot
        /// (comi, comio, vivi, salio…) : la 1re personne (-í) et la 3e (-ió). Liste fermée de radicaux courants au collège ;
        /// « vi » / « vio » (sans accent en espagnol) n'y sont pas.
        /// </summary>
        private static readonly string[] RadicauxPasseErIr =
        [
            "com", "beb", "viv", "sal", "escrib", "abr", "aprend", "corr", "sub", "decid", "recib", "vend", "perd",
            "conoc", "volv", "part", "ocurr", "sent", "promet", "respond", "romp", "mov", "cog", "barr", "cos", "tem",
        ];

        /// <summary>
        /// Audit 1105 v2 : formes exclues. parti, senti, subi, abri, sali sont aussi des mots FRANÇAIS (le message tapé
        /// est lu en entier, français compris) ; « sentio » donnerait « sentió », or le passé de sentir est « sintió ».
        /// </summary>
        private static readonly HashSet<string> PasseErIrExclus = new(StringComparer.OrdinalIgnoreCase)
        { "parti", "senti", "subi", "abri", "sali", "sentio" };

        private static readonly Dictionary<string, string> PasseErIrSansAccent =
            RadicauxPasseErIr.SelectMany(r => new[] { (r + "i", r + "í"), (r + "io", r + "ió") })
                .Where(p => !PasseErIrExclus.Contains(p.Item1))
                .ToDictionary(p => p.Item1, p => p.Item2, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// « esta / estas » SANS accent là où c'est le verbe estar (signalement #111 : « el examen esta cerca », « mi madre
        /// esta cansada » validés au clavier). Le démonstratif « esta » est suivi d'un NOM ; le verbe, d'un lieu, d'un
        /// adverbe, d'une préposition, d'un participe, d'un gérondif ou d'un adjectif d'état (liste fermée : pas de nom
        /// en -ada comme « ensalada »). « lista(s) » est aussi un nom (« esta lista de palabras ») : verbe seulement devant
        /// une ponctuation, la fin du message, « para » ou « y ». Après « dónde / cómo / qué tal », en fin de question ou devant le sujet.
        /// </summary>
        [GeneratedRegex(@"(?<!\p{L})(?<v>estas?)\s+(?:cerca|lejos|aqu[ií]|all[ií]|ah[ií]|bien|mal|muy|en|con|delante|detr[aá]s|encima|debajo|enfrente|al|\p{L}+ados?|\p{L}{2,}(?:ando|iendo|yendo)|(?:cansad|enfadad|preocupad|ocupad|sentad|cerrad|abiert|content|enferm|llen|vac[ií]|suci|limpi|rot|nervios|aburrid|dormid|casad|enamorad|despiert|mojad|segur|tranquil|preparad|perdid|hart|emocionad|sorprendid|lent)[oa]s?|list[oa]s?(?=\s*(?:[?.!,;]|$)|\s+(?:para|y)(?!\p{L}))|triste|tristes|feliz|felices)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex EstarSansAccent();

        [GeneratedRegex(@"(?<!\p{L})(?:d[oó]nde|c[oó]mo|qu[eé]\s+tal)\s+(?<v>estas?)(?=\s*(?:[?.!,]|$)|\s+(?:t[uú]|usted|ustedes|el|la|los|las|mi|mis|su|sus)(?!\p{L}))", RegexOptions.IgnoreCase)]
        private static partial Regex EstarSansAccentQuestion();

        /// <summary>Marqueur du passé (« ayer yo hable » → « hablé »).</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:ayer|anoche|anteayer|el (?:año|mes|fin de semana|verano|lunes|martes|domingo) pasado|la semana pasada|hace \p{L}+ (?:días|dias|años|anos))(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex MarqueurDuPasse();

        /// <summary>« yo » + verbe en -ar à la 1re personne du passé sans accent (hable, cante, trabaje…).</summary>
        [GeneratedRegex(@"(?<!\p{L})yo\s+(?<v>(?:habl|cant|trabaj|estudi|jug|mir|escuch|tom|compr|viaj|visit|llam|lleg|pas|cocin|bail|nad|camin|ayud|termin|gan|bes|dibuj|cen|desayun|lav|limpi|prepar|habit|mand|necesit|olvid|pens|regres|sac|us|vot|entr|esper|ech)e)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex YoPasseSansAccent();

        /// <summary>
        /// Audit 1105 (C3) : après un marqueur du passé, le même verbe en -ar SANS « yo » devant (« ayer hable con… ») et la
        /// 3e personne après él (accentué : « el » est l'article de « el trabajo ») / ella / usted (« ayer ella hablo » → habló). Jamais après « yo » (« yo hablo » est juste).
        /// v2 : pas de « entr » sans « yo » (« entre » est aussi la préposition : « entre las cinco y las seis »).
        /// </summary>
        [GeneratedRegex(@"(?<!(?<!\p{L})yo\s+)(?<!\p{L})(?<v>(?:habl|cant|trabaj|estudi|jug|mir|escuch|tom|compr|viaj|visit|llam|lleg|pas|cocin|bail|nad|camin|ayud|termin|gan|bes|dibuj|cen|desayun|lav|limpi|prepar|habit|mand|necesit|olvid|pens|regres|sac|us|vot|esper|ech)e)(?!\p{L})|(?<!\p{L})(?:él|ella|usted)\s+(?<v>(?:habl|cant|trabaj|estudi|jug|mir|escuch|tom|compr|viaj|visit|llam|lleg|cocin|bail|nad|camin|ayud|termin|gan|dibuj|cen|desayun|lav|limpi|prepar|mand|necesit|olvid|pens|regres|sac|vot|entr|esper|ech)o)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex PasseArSansAccent();

        /// <summary>
        /// Audit 1105 (B3) : « yo se levanto » (verbe à la 1re personne en -o) ; « tú se levantas » (-as/-es).
        /// v2 : SEULEMENT « se ». « yo te quiero », « tú me ayudas » sont justes (pronom complément) et « tu me donnes »
        /// est du français : le message tapé est lu en entier.
        /// « yo sé nadar » (sé tapé sans accent) est suivi d'un infinitif, jamais d'un -o ; les mots en -o qui ne sont pas des
        /// verbes (como, cuando, todo…) sont exclus.
        /// </summary>
        [GeneratedRegex(@"(?<!\p{L})(?:(?<yo>yo)\s+(?<p>se)\s+(?!(?:como|cuando|donde|todo|algo|mucho|poco|eso|esto|nada|muy|lo|no)(?!\p{L}))\p{L}{2,}o|t[uú]\s+(?<p>se)\s+(?!(?:mas|es|tres|antes|después|despues)(?!\p{L}))\p{L}{2,}[ae]s)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex PronomReflechi();

        /// <summary>Noms dont le genre piège un francophone : nom → article défini juste.</summary>
        private static readonly Dictionary<string, string> GenrePiege = new(StringComparer.OrdinalIgnoreCase)
        {
            ["coche"] = "el", ["problema"] = "el", ["día"] = "el", ["dia"] = "el", ["mapa"] = "el", ["planeta"] = "el",
            ["tema"] = "el", ["idioma"] = "el", ["sistema"] = "el", ["programa"] = "el", ["color"] = "el",
            ["dolor"] = "el", ["olor"] = "el", ["valor"] = "el", ["equipo"] = "el", ["árbol"] = "el",
            ["leche"] = "la", ["nariz"] = "la", ["sangre"] = "la", ["sal"] = "la", ["miel"] = "la",
            ["costumbre"] = "la", ["mano"] = "la", ["radio"] = "la", ["foto"] = "la", ["moto"] = "la",
            ["señal"] = "la", ["calle"] = "la", ["clase"] = "la", ["serie"] = "la",
        };

        [GeneratedRegex(@"(?<!\p{L})(?<art>el|la|un|una|los|las|unos|unas)\s+(?<nom>\p{L}+)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex ArticleNom();

        /// <summary>
        /// #104 KO lot 8 : accord de l'adjectif avec une PERSONNE dont le genre est sûr (« Mi madre esta cansado hoy. »).
        /// Sujet en liste fermée (personnes de la famille, de la classe, él/ella), puis ser/estar à la 3e personne, puis
        /// un adjectif en liste fermée (état ou trait courant), sans rien entre les deux : aucun nom n'y passe.
        /// </summary>
        [GeneratedRegex(@"(?<!\p{L})(?<!(?<!\p{L})de\s+(?:(?:mi|tu|su|mis|tus|sus|la|el|los|las|nuestr[oa]s?)\s+)?)(?<suj>madre|hermana|abuela|t[ií]a|prima|amiga|profesora|ni[nñ]a|chica|mujer|hija|ella|padre|hermano|abuelo|t[ií]o|primo|amigo|profesor|ni[nñ]o|chico|hombre|hijo|[eé]l)\s+(?:es|est[aá]|era|estaba|parece)\s+(?:muy\s+)?(?<adj>(?:cansad|enfadad|preocupad|ocupad|sentad|content|enferm|aburrid|dormid|casad|enamorad|despiert|mojad|segur|tranquil|preparad|perdid|hart|emocionad|sorprendid|nervios|alt|baj|guap|delgad|gord|rubi|moren|simp[aá]tic|antip[aá]tic|generos|perezos|trabajador|divertid|car[ií]ños|tímid|timid|list)(?<fin>[oa]))(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex AccordSujetAdjectif();

        private static readonly HashSet<string> SujetsFeminins = new(StringComparer.OrdinalIgnoreCase)
        { "madre", "hermana", "abuela", "tía", "tia", "prima", "amiga", "profesora", "niña", "nina", "chica", "mujer", "hija", "ella" };

        /// <summary>Une phrase interrogative espagnole : mot interrogatif ou verbe usuel de question.</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:cómo|qué|dónde|cuándo|cuál|cuáles|quién|cuánto|cuánta|cuántos|puedes|tienes|eres|estás|hay|se dice|te gusta|vienes|quieres)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex InterrogatifEspagnol();

        /// <summary>Les mots tapés, hors balises techniques ([DIT AU MICRO], [ES]…[/ES]).</summary>
        private static string Dit(string message) => Regex.Replace(message, @"\[[^\]]*\]", " ");

        /// <summary>
        /// Les fautes d'écriture que le code est SÛR de voir dans une réponse tapée en espagnol, sous forme
        /// « forme tapée → forme juste ». Vide si rien.
        /// </summary>
        public static IReadOnlyList<(string Tape, string Juste, string Pourquoi)> FautesEspagnol(string? message)
        {
            var fautes = new List<(string, string, string)>();
            if (string.IsNullOrWhiteSpace(message)) return fautes;
            var dit = Dit(message);
            var vus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Match m in Regex.Matches(dit, @"\p{L}+"))
            {
                var mot = m.Value;
                if (!SansAccent.TryGetValue(mot, out var juste) || string.Equals(juste, mot, StringComparison.OrdinalIgnoreCase)) continue;
                if (!vus.Add(mot)) continue;
                var pourquoi = mot.StartsWith("ya", StringComparison.OrdinalIgnoreCase) ? "graphie (ll)"
                    : juste.Contains('ñ') && !mot.Contains('ñ') ? "il manque le ñ" : "il manque l'accent écrit";
                if (juste.Length > 0 && char.IsUpper(juste[0]) && !char.IsUpper(mot[0])) pourquoi += " (et la majuscule)";
                fautes.Add((mot, juste, pourquoi));
            }

            foreach (Match m in EstarSansAccent().Matches(dit).Concat(EstarSansAccentQuestion().Matches(dit)))
            {
                var v = m.Groups["v"].Value;
                if (!vus.Add(v)) continue;
                var juste = (char.IsUpper(v[0]) ? "Est" : "est") + (v.Length == 4 ? "á" : "ás");
                fautes.Add((v, juste, "il manque l'accent écrit (verbe estar)"));
            }

            if (MarqueurDuPasse().IsMatch(dit))
            {
                foreach (Match m in YoPasseSansAccent().Matches(dit))
                {
                    var v = m.Groups["v"].Value;
                    if (!vus.Add(v)) continue;
                    fautes.Add((v, v[..^1] + "é", "passé (pretérito indefinido) : accent écrit sur le é final"));
                }
                foreach (Match m in PasseArSansAccent().Matches(dit))
                {
                    var v = m.Groups["v"].Value;
                    if (!vus.Add(v)) continue;
                    fautes.Add((v, v[..^1] + (v.EndsWith('e') || v.EndsWith('E') ? "é" : "ó"),
                        "passé (pretérito indefinido) : accent écrit sur la dernière voyelle"));
                }
            }

            // Audit 1105 (C3) : comi, comio, salio… ne sont jamais des mots, avec ou sans marqueur du passé.
            foreach (Match m in Regex.Matches(dit, @"\p{L}+"))
            {
                if (!PasseErIrSansAccent.TryGetValue(m.Value, out var juste) || !vus.Add(m.Value)) continue;
                fautes.Add((m.Value, (char.IsUpper(m.Value[0]) ? char.ToUpper(juste[0]) + juste[1..] : juste),
                    "passé (pretérito indefinido) : accent écrit sur la dernière voyelle"));
            }

            // Audit 1105 (B3, « Yo se levanto a las siete. ») : le pronom d'un verbe pronominal qui ne va pas avec « yo » / « tú ».
            foreach (Match m in PronomReflechi().Matches(dit))
            {
                var p = m.Groups["p"].Value;
                if (!vus.Add(p)) continue;
                var juste = m.Groups["yo"].Success ? "me" : "te";
                fautes.Add((p, char.IsUpper(p[0]) ? char.ToUpper(juste[0]) + juste[1..] : juste,
                    $"pronom : le pronom réfléchi ne va pas avec « {(m.Groups["yo"].Success ? "yo" : "tú")} »"));
            }

            foreach (Match m in ArticleNom().Matches(dit))
            {
                var art = m.Groups["art"].Value.ToLowerInvariant();
                var nom = m.Groups["nom"].Value;
                if (!GenrePiege.TryGetValue(nom, out var defini)) continue;
                var feminin = art is "la" or "una" or "las" or "unas";
                if (feminin == (defini == "la")) continue;
                var justeArt = art switch
                {
                    "la" => "el", "el" => "la", "una" => "un", "un" => "una",
                    "las" => "los", "los" => "las", "unas" => "unos", _ => "unas",
                };
                if (!vus.Add(m.Value)) continue;
                fautes.Add((m.Value, justeArt + " " + nom,
                    $"genre : « {nom} » est {(defini == "el" ? "masculin" : "féminin")} en espagnol"));
            }

            foreach (Match m in AccordSujetAdjectif().Matches(dit))
            {
                var suj = m.Groups["suj"].Value;
                var feminin = SujetsFeminins.Contains(suj);
                var adj = m.Groups["adj"].Value;
                if ((m.Groups["fin"].Value.ToLowerInvariant() == "a") == feminin || !vus.Add(adj)) continue;
                fautes.Add((adj, adj[..^1] + (feminin ? "a" : "o"),
                    $"accord : « {suj} » est {(feminin ? "féminin" : "masculin")}, l'adjectif s'accorde"));
            }

            // ¿ oublié : une phrase finie par « ? », espagnole, sans « ¿ ».
            foreach (Match m in Regex.Matches(dit, @"[^.!?¿¡\n]*\?"))
            {
                var phrase = m.Value.Trim();
                if (phrase.Length < 4 || !InterrogatifEspagnol().IsMatch(phrase)) continue;
                var debut = m.Index > 0 ? dit[..m.Index] : string.Empty;
                if (debut.TrimEnd().EndsWith('¿') || phrase.Contains('¿')) continue;
                fautes.Add((phrase, "¿" + phrase, "il manque le ¿ d'ouverture"));
                break;
            }
            return fautes;
        }

        /// <summary>
        /// Audit espagnol 2 (D10) : les pronoms réfléchis faux d'un texte (« Yo se ducho ») : personne (yo / tú), pronom
        /// tapé, verbe qui suit. Même détecteur que <see cref="FautesEspagnol"/> (B3).
        /// </summary>
        internal static IReadOnlyList<(string Personne, string Pronom, string Verbe)> PronomsReflechisFaux(string? texte)
        {
            if (string.IsNullOrWhiteSpace(texte)) return [];
            return PronomReflechi().Matches(Dit(texte))
                .Select(m => (m.Groups["yo"].Success ? "yo" : "tú", m.Groups["p"].Value, Regex.Match(m.Value, @"\p{L}+$").Value))
                .ToList();
        }

        /// <summary>
        /// #95 KO lot 7 : l'indice d'une faute SANS la forme juste. L'ancien fait donnait « forme juste : llamo » au
        /// professeur, qui la recopiait au tableau juste au-dessus de « il manque quelque chose à ces mots ».
        /// </summary>
        public static string IndiceSansReponse((string Tape, string Juste, string Pourquoi) faute)
        {
            var p = faute.Pourquoi;
            var majuscule = p.Contains("majuscule") ? " (et la majuscule)" : string.Empty;
            if (p.StartsWith("graphie")) return "ce son ne s'écrit pas avec un « y » ici" + majuscule;
            if (p.StartsWith("il manque le ñ")) return "il manque un signe sur une lettre" + majuscule;
            if (p.StartsWith("passé")) return p.Contains("é final") ? "au passé avec « yo », il manque quelque chose sur ce verbe"
                : "au passé, il manque quelque chose sur ce verbe";
            // Audit 1105 (B3) : « Pense à : yo me, tú te, él se… » donnait la réponse. L'indice ne nomme que la personne.
            if (p.StartsWith("pronom")) return "ce pronom ne va pas avec cette personne";
            if (p.StartsWith("genre")) return "revois l'article : ce nom n'a pas ce genre en espagnol";
            if (p.StartsWith("accord")) return "revois l'accord : de qui parles-tu, masculin ou féminin ?";
            if (p.StartsWith("il manque le ¿")) return "il manque un signe au début de la question";
            return "il manque un accent écrit" + majuscule;
        }

        /// <summary>Les phrases tapées par l'élève qui contiennent une faute, telles qu'il les a écrites (sans le français autour).</summary>
        public static IReadOnlyList<string> PhrasesFautives(string? message, IReadOnlyList<(string Tape, string Juste, string Pourquoi)> fautes)
        {
            var phrases = new List<string>();
            if (string.IsNullOrWhiteSpace(message) || fautes.Count == 0) return phrases;
            foreach (Match m in Regex.Matches(Dit(message), @"[^.!?\n]+[.!?]*"))
            {
                var phrase = m.Value.Trim();
                // « Je me présente : Me yamo Adam. » → seulement ce qui suit les deux-points.
                var deuxPoints = phrase.LastIndexOf(':');
                if (deuxPoints >= 0) phrase = phrase[(deuxPoints + 1)..].Trim();
                if (phrase.Length == 0) continue;
                var contient = fautes.Any(f => f.Tape.Contains(' ') || f.Tape.EndsWith('?')
                    ? phrase.Contains(f.Tape.TrimEnd('?').Trim(), StringComparison.OrdinalIgnoreCase)
                    : Regex.IsMatch(phrase, $@"(?<!\p{{L}}){Regex.Escape(f.Tape)}(?!\p{{L}})", RegexOptions.IgnoreCase));
                if (contient && !phrases.Contains(phrase)) phrases.Add(phrase);
            }
            return phrases;
        }

        /// <summary>Les lignes du tableau à écrire pour ces fautes : ses phrases telles quelles, puis une ligne ✗ par faute.</summary>
        public static string TableauDesFautes(string? message, IReadOnlyList<(string Tape, string Juste, string Pourquoi)> fautes)
        {
            var lignes = new List<string>(PhrasesFautives(message, fautes));
            lignes.AddRange(fautes.Select(f => $"✗ « {f.Tape} » : {IndiceSansReponse(f)}"));
            return string.Join("\n", lignes);
        }

        // ------------------------------------------------------------------ part de langue

        private static int RangDeClasse(string? niveau)
        {
            var n = (niveau ?? string.Empty).Trim().ToUpperInvariant();
            if (n.StartsWith("SIXIEME") || n == "6E") return 6;
            if (n.StartsWith("CINQUIEME") || n == "5E") return 7;
            if (n.StartsWith("QUATRIEME") || n == "4E") return 8;
            if (n.StartsWith("TROISIEME") || n == "3E") return 9;
            if (n.StartsWith("SECONDE") || n == "2NDE") return 10;
            if (n.StartsWith("PREMIERE") || n == "1ERE") return 11;
            if (n.StartsWith("TERMINALE") || n == "TLE") return 12;
            return 0;
        }

        private static readonly Dictionary<string, string[]> MotsOutils = new(StringComparer.Ordinal)
        {
            ["es"] = ["yo", "el", "los", "las", "es", "estoy", "soy", "quiero", "con", "mi", "mis", "por", "favor", "hola",
                      "muy", "pero", "y", "también", "fui", "fue", "fueron", "tengo", "gusta", "hablar", "puedes", "más",
                      "una", "ayer", "hoy", "mucho", "contigo", "español", "trabajar", "ser", "estar", "del", "al"],
            ["en"] = ["i", "the", "is", "am", "are", "you", "my", "and", "with", "to", "of", "it", "can", "please", "hello",
                      "yesterday", "went", "want", "like", "speak", "english", "more"],
        };

        /// <summary>Part de mots-outils de la langue dans le message (0 si langue sans liste).</summary>
        public static double PartDeLaLangue(string? langue, string? message)
        {
            if (langue is null || string.IsNullOrWhiteSpace(message) || !MotsOutils.TryGetValue(langue, out var outils)) return 0;
            var mots = Regex.Matches(Dit(message), @"\p{L}+").Select(m => m.Value.ToLowerInvariant()).ToList();
            if (mots.Count < 3) return 0;
            var set = new HashSet<string>(outils);
            var fr = new HashSet<string> { "je", "tu", "il", "est", "le", "les", "des", "un", "une", "et", "avec", "pour", "pas", "que", "c", "en" };
            var dans = mots.Count(m => set.Contains(m));
            var francais = mots.Count(m => fr.Contains(m) && !set.Contains(m));
            return francais >= dans ? 0 : (double)dans / mots.Count;
        }

        /// <summary>« ¿Puedes hablarme más en español? », « parle-moi plus en espagnol », « in English please ».</summary>
        public static bool DemandePlusDeLangue(string? langue, string? message)
        {
            if (langue is null || string.IsNullOrWhiteSpace(message) || !NomDeLaLangue.TryGetValue(langue, out var nom)) return false;
            var dit = Dit(message).ToLowerInvariant();
            // « comment on dit "plus" en espagnol ? » : une question de vocabulaire, pas une demande.
            if (Regex.IsMatch(dit, @"comment|dit-on|se dit|veut dire|tradui|cómo se dice")) return false;
            // LA DEMANDE INVERSE (contrôle d'Omar, espagnol v2) : « ne me parle pas en espagnol », « arrête… », « je comprends
            // rien quand tu parles en espagnol », « I don't speak English » ne demandent pas PLUS de langue.
            if (Refus().IsMatch(dit)) return false;
            if (Regex.IsMatch(dit, $@"(?<!\p{{L}})(?:plus|davantage|que|qu'|seulement|uniquement|tout)\s+(?:en\s+)?{nom}(?!\p{{L}})")
                || Regex.IsMatch(dit, $@"(?:parle|parler|parles|réponds|repond|répondre|écris)(?:-moi)?\s+(?:\p{{L}}+\s+){{0,2}}en\s+{nom}"))
                return true;
            return langue switch
            {
                "es" => Regex.IsMatch(dit, @"(?:más|mas|solo|sólo|todo)\s+en\s+español|habla(?:me|r)?\s+(?:\p{L}+\s+){0,2}en\s+español|en\s+español,?\s+por\s+favor"),
                "en" => Regex.IsMatch(dit, @"(?:more|only)\s+in\s+english|speak\s+(?:\p{L}+\s+){0,2}english|in\s+english,?\s+please"),
                _ => false,
            };
        }

        /// <summary>Une négation ou une plainte : « ne … pas / plus », « n'ai plus », « arrête », « comprends rien », « can't »…</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:ne|n['’])\s*(?:\p{L}+['’]?\s*){0,3}?(?:pas|plus|jamais)(?!\p{L})|(?<!\p{L})arr[êe]te|comprends?\s+(?:rien|pas|que\s+dalle)|(?<!\p{L})(?:can['’]?t|cannot|can\s+not|don['’]?t|do\s+not|won['’]?t|no\s+entiendo|no\s+(?:me\s+)?hables|deja\s+de)(?!\p{L})")]
        private static partial Regex Refus();

        /// <summary>Le message REFUSE la langue (négation ou plainte qui la nomme) : il annule une demande plus ancienne.</summary>
        public static bool RefusDeLaLangue(string? langue, string? message)
        {
            if (langue is null || string.IsNullOrWhiteSpace(message) || !NomDeLaLangue.TryGetValue(langue, out var nom)) return false;
            var dit = Dit(message).ToLowerInvariant();
            var nomme = Regex.IsMatch(dit, $@"(?<!\p{{L}})(?:{nom}|english|español|espanol)(?!\p{{L}})");
            return nomme && Refus().IsMatch(dit);
        }

        /// <summary>
        /// La demande de plus de langue qui tient pour la séance : le plus récent des messages (le tour, puis l'historique en
        /// remontant) qui en demande plus ou qui la refuse décide.
        /// </summary>
        public static bool DemandeEnCours(string? langue, string? message, IEnumerable<string?>? historiqueEleve)
        {
            foreach (var m in new[] { message }.Concat((historiqueEleve ?? []).Reverse()))
            {
                if (RefusDeLaLangue(langue, m)) return false;
                if (DemandePlusDeLangue(langue, m)) return true;
            }
            return false;
        }

        /// <summary>
        /// LE TOUR VIENT DU MICRO (contrôle d'Omar, espagnol v2) : l'écran le dit (<paramref name="ditAuMicro"/>), ou un verdict
        /// de voix REÇU de l'écran l'accompagne (exercice de prononciation : l'écran n'envoyait pas « dit au micro »).
        /// </summary>
        public static bool VenuDuMicro(bool ditAuMicro, bool? sonJusteRecu) => ditAuMicro || sonJusteRecu is not null;

        /// <summary>
        /// #111 KO lot 14 : REPÈRE DU MICRO dans le message envoyé au modèle. Tout tour d'espagnol venu du micro le porte
        /// (fait 1 bis, <see cref="Voix.ReponseDiteAuMicro"/>, ou repère seul posé par le builder) ; les gardes de sortie
        /// (<see cref="MicroSansReprocheGarde"/>, <see cref="FormeJusteGarde"/>) le relisent.
        /// </summary>
        public const string RepereMicro = "[DIT AU MICRO";

        /// <summary>Le fait 5 d'un mot ✗ redit au micro (A7) commence par ces mots.</summary>
        public const string RepereRedits = "Au micro, il a redit";

        /// <summary>Le message envoyé au modèle vient-il du micro (un des repères ci-dessus) ?</summary>
        public static bool MessageVenuDuMicro(string? messageEnvoye) =>
            !string.IsNullOrEmpty(messageEnvoye)
            && (messageEnvoye.Contains(RepereMicro, StringComparison.OrdinalIgnoreCase)
                || messageEnvoye.Contains(RepereRedits, StringComparison.Ordinal));

        // ------------------------------------------------------------------ trous et « apprendre à dire »

        [GeneratedRegex(@"_{3,}|…\s*\(|\.{3}\s*\(")]
        private static partial Regex Trous();

        [GeneratedRegex(@"\[ARDOISE\](?<c>.*?)\[/ARDOISE\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
        private static partial Regex Ardoise();

        [GeneratedRegex(@"(?:apprendre|savoir|comment)\s+(?:à\s+|a\s+)?(?:dire|écrire|ecrire|on\s+dit|se\s+dit|je\s+dis)|je\s+(?:voudrais|veux|aimerais)\s+(?:pouvoir\s+)?dire", RegexOptions.IgnoreCase)]
        private static partial Regex ApprendreADire();

        /// <summary>Le contenu du dernier bloc [ARDOISE] d'un message du professeur (null s'il n'y en a pas).</summary>
        public static string? DernierTableau(string? dernierDuProfesseur)
        {
            if (string.IsNullOrEmpty(dernierDuProfesseur)) return null;
            var ardoises = Ardoise().Matches(dernierDuProfesseur);
            return ardoises.Count > 0 ? ardoises[^1].Groups["c"].Value : null;
        }

        [GeneratedRegex(@"✗\s*«\s*(?<t>[^»]+?)\s*»")]
        private static partial Regex LigneCroix();

        /// <summary>
        /// #95 KO lot 9 : les mots marqués ✗ au dernier tableau que l'élève n'a PAS encore réécrits justes dans
        /// <paramref name="message"/> (tous si message est null : accueil), tels qu'IL les a écrits. Le professeur
        /// redonnait « francés » (mot oublié dans sa réponse) et « ¿Dónde estáis? » (accueil) au lieu de les faire chercher.
        /// </summary>
        public static IReadOnlyList<string> MotsEncoreACorriger(string? dernierDuProfesseur, string? message,
            IEnumerable<string?>? reponsesDepuisLeTableau = null)
        {
            var reste = new List<string>();
            if (DernierTableau(dernierDuProfesseur) is not { } tableau) return reste;
            // #95 KO lot 11 : un mot réécrit juste dans une réponse D'AVANT (depuis ce tableau) est corrigé, même si le
            // professeur l'a laissé au tableau. « Me llamo Adam. Hablo un poco español. » puis « y francés » seul : le
            // professeur répétait « trois mots qui attendent » (le code ne regardait que le dernier message).
            var reponses = (reponsesDepuisLeTableau ?? []).Append(message).ToList();
            foreach (var (tape, justes, _) in CroixDuTableau(tableau))
            {
                // Corrigé = dans la DERNIÈRE réponse qui en parle, la forme juste connue du code y est et la forme fausse n'y est plus.
                if (!reste.Contains(tape) && (justes.Count == 0 || EncoreACorriger(tape, justes, reponses))) reste.Add(tape);
            }
            return reste;
        }

        /// <summary>
        /// Les mots ✗ d'un tableau, tels que l'élève les a écrits, avec leurs formes justes connues du code et l'indice de la
        /// ligne ✗. v2 (Ismail) : « esta »/« estas » ne sont fautifs que selon le mot qui suit (#111/#94) : la forme juste se
        /// cherche aussi dans la phrase du tableau qui porte le mot ; #95 KO lot 11 : à défaut, la forme du verbe estar.
        /// </summary>
        public static IReadOnlyList<(string Tape, IReadOnlyList<string> Justes, string Indice)> CroixDuTableau(string? tableau)
        {
            var croix = new List<(string, IReadOnlyList<string>, string)>();
            if (string.IsNullOrEmpty(tableau)) return croix;
            var phrases = tableau.Split('\n').Where(l => !l.Contains('✗')).ToList();
            foreach (var ligne in tableau.Split('\n'))
            {
                var m = LigneCroix().Match(ligne);
                if (!m.Success) continue;
                var tape = m.Groups["t"].Value.Trim();
                if (tape.Length == 0 || croix.Any(c => c.Item1 == tape)) continue;
                var justes = FautesEspagnol(tape)
                    .Concat(phrases.SelectMany(l => FautesEspagnol(l)).Where(f => string.Equals(f.Tape, tape, StringComparison.OrdinalIgnoreCase)))
                    // Audit 1105 : le pronom (« se » → « me ») n'est pas suivi d'un tour à l'autre : « me » est un mot de tous les jours.
                    .Where(f => !f.Pourquoi.StartsWith("il manque le ¿") && !f.Pourquoi.StartsWith("pronom"))
                    .Select(f => f.Juste).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (justes.Count == 0 && tape.ToLowerInvariant() is "esta" or "estas")
                    justes.Add((char.IsUpper(tape[0]) ? "Est" : "est") + (tape.Length == 4 ? "á" : "ás"));
                var deuxPoints = ligne.IndexOf(':', m.Index + m.Length);
                var indice = deuxPoints >= 0 ? ligne[(deuxPoints + 1)..].Trim() : string.Empty;
                croix.Add((tape, justes, indice));
            }
            return croix;
        }

        /// <summary>
        /// #95 KO lot 11 (accueil « On repart sur "llamo", "español" et "francés" ? », repris du rapport) : les mots ✗ de TOUS
        /// les tableaux du fil que l'élève n'a jamais réécrits justes depuis (sa réponse du tour comprise), même si le
        /// tableau a changé entre-temps (« ¿Dónde estais? » puis « Mi madre está cansada »). Dernière apparition de chaque mot.
        /// </summary>
        /// <param name="libereApres">v2 (CORRIGER d'Omar, règle du prompt « forme juste après sa trouvaille ou deux essais
        /// ratés ») : un mot que l'élève a déjà raté <paramref name="libereApres"/> fois depuis sa 1re apparition (réponse du
        /// tour comprise, <see cref="EssaisRates"/>) n'est plus en attente : le professeur peut enfin donner la forme juste.
        /// Null = jamais libéré (faits, accueil).</param>
        public static IReadOnlyList<(string Tape, IReadOnlyList<string> Justes, string Indice)> MotsEnAttente(
            IEnumerable<(string Role, string? Contenu)> historique, string? reponse, int? libereApres = null)
        {
            var liste = historique.ToList();
            var derniers = new Dictionary<string, (int Rang, IReadOnlyList<string> Justes, string Indice)>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < liste.Count; i++)
            {
                if (liste[i].Role != "assistant" || DernierTableau(liste[i].Contenu) is not { } tableau) continue;
                // PREMIÈRE apparition : le professeur redessinait les mêmes ✗ APRÈS la correction (fil du lot 11, 08:54).
                foreach (var (tape, justes, indice) in CroixDuTableau(tableau)) derniers.TryAdd(tape, (i, justes, indice));
            }
            var attente = new List<(string, IReadOnlyList<string>, string)>();
            foreach (var (tape, (rang, justes, indice)) in derniers)
            {
                // Les formes justes viennent de la phrase du tableau d'origine (contexte de « esta »).
                var depuis = liste.Skip(rang + 1).Where(m => m.Role == "user").Select(m => m.Contenu);
                if (justes.Count == 0 || !EncoreACorriger(tape, justes, depuis.Append(reponse))) continue;
                if (libereApres is { } n && EssaisRates(tape, justes, depuis.Append(reponse)) >= n) continue;
                attente.Add((tape, justes, indice));
            }
            return attente;
        }

        /// <summary>
        /// #95 KO lot 11 v2 : « Déjà corrigés par lui, ne les redemande plus : « yamo », « espanol ». » — les mots ✗ des tableaux
        /// du fil qui ne sont plus en attente (cités tels qu'il les avait écrits, jamais leur forme juste). Vide sinon.
        /// </summary>
        internal static string DejaCorriges(IReadOnlyList<(string Role, string? Contenu)> fil, IReadOnlyList<string> enAttente)
        {
            var faits = fil.Where(m => m.Role == "assistant").SelectMany(m => CroixDuTableau(DernierTableau(m.Contenu)))
                .Where(c => c.Justes.Count > 0).Select(c => c.Tape).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(t => !enAttente.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();
            return faits.Count == 0 ? string.Empty
                : $" Déjà corrigés par lui, ne les redemande plus : {string.Join(", ", faits.Select(t => $"« {t} »"))}.";
        }

        /// <summary>
        /// Nombre de réponses où l'élève réécrit le mot encore faux : la forme tapée, ou une variante qui n'a que les accents de
        /// différents sans être une forme juste (« estàis », « estais » pour « estáis »).
        /// </summary>
        public static int EssaisRates(string tape, IReadOnlyList<string> justes, IEnumerable<string?> reponses)
        {
            var cle = SansAccents(tape);
            var n = 0;
            // #129 : un verdict de prononciation cite le modèle du professeur, ce n'est pas un essai de l'élève.
            foreach (var r in reponses.Where(r => !string.IsNullOrWhiteSpace(r) && Voix.PrononciationEnLangue.LireVerdict(r) is null))
            {
                var mots = Regex.Matches(Dit(r!), @"\p{L}+").Select(m => m.Value);
                if (mots.Any(m => SansAccents(m) == cle && !justes.Any(j => string.Equals(j.Trim('¿', '?', ' '), m, StringComparison.OrdinalIgnoreCase))))
                    n++;
            }
            return n;
        }

        /// <summary>
        /// Audit 1105 (A7) : une réponse DITE AU MICRO, avec les accents perdus par la transcription remis sur les mots ✗ qui
        /// ne diffèrent de leur forme juste QUE par les accents ou le ñ (« esta » → « está »). Renvoie aussi les mots ✗ ainsi
        /// redits (tels qu'il les avait écrits). « yamo » (graphie) ou « la coche » (genre) ne sont jamais remis.
        /// </summary>
        internal static (string Message, List<string> Redits) AuSon(string message,
            IEnumerable<(string Tape, IReadOnlyList<string> Justes, string Indice)> croix)
        {
            var redits = new List<string>();
            foreach (var (tape, justes, _) in croix)
            {
                var juste = justes.Select(j => j.Trim('¿', '?', ' ')).FirstOrDefault(j => !j.Contains(' ')
                    && SansAccents(j) == SansAccents(tape) && !string.Equals(j, tape, StringComparison.OrdinalIgnoreCase));
                if (juste is null) continue;
                var mot = new Regex($@"(?<!\p{{L}}){Regex.Escape(tape)}(?!\p{{L}})", RegexOptions.IgnoreCase);
                if (!mot.IsMatch(Dit(message))) continue;
                message = mot.Replace(message, m => char.IsUpper(m.Value[0]) ? char.ToUpper(juste[0]) + juste[1..] : juste);
                if (!redits.Contains(tape, StringComparer.OrdinalIgnoreCase)) redits.Add(tape);
            }
            return (message, redits);
        }

        private static bool EncoreACorriger(string tape, IReadOnlyList<string> justes, IEnumerable<string?> reponses)
        {
            var corrige = false;
            // #129 : « J'ai prononcé « Mi madre está en casa ». » ne réécrit pas « esta » (modèle du professeur cité).
            foreach (var r in reponses.Where(r => !string.IsNullOrWhiteSpace(r) && Voix.PrononciationEnLangue.LireVerdict(r) is null))
            {
                var dit = Dit(r!);
                bool Contient(string s) => s.Length > 0 && Regex.IsMatch(dit, $@"(?<!\p{{L}}){Regex.Escape(s.TrimStart('¿').TrimEnd('?').Trim())}(?!\p{{L}})", RegexOptions.IgnoreCase);
                if (justes.All(Contient) && !Contient(tape)) corrige = true;
                else if (Contient(tape)) corrige = false;
            }
            return !corrige;
        }

        /// <summary>
        /// #95 KO lot 11 : le message du professeur qui porte le tableau AFFICHÉ (le dernier [ARDOISE] des
        /// <paramref name="profondeur"/> derniers messages du professeur) et les réponses de l'élève écrites depuis. Un
        /// message du professeur sans [ARDOISE] ne change pas le tableau à l'écran : avant, le tour suivant perdait toute la
        /// correction en cours.
        /// </summary>
        public static (string? Porteur, IReadOnlyList<string?> ReponsesDepuis) TableauAffiche(
            IEnumerable<(string Role, string? Contenu)> historique, int profondeur = 4)
        {
            var liste = historique.ToList();
            var vus = 0;
            for (var i = liste.Count - 1; i >= 0 && vus < profondeur; i--)
            {
                if (liste[i].Role != "assistant" || string.IsNullOrWhiteSpace(liste[i].Contenu)) continue;
                vus++;
                if (DernierTableau(liste[i].Contenu) is not { } tableau) continue;
                // Les réponses comptent depuis la PREMIÈRE apparition d'un de ses mots ✗ : le professeur redessinait les trois
                // ✗ juste après « Me llamo Adam. Hablo un poco español. » (fil du lot 11, 08:54) ; compter depuis ce tableau
                // redonnait « llamo » et « español » à corriger.
                var croix = CroixDuTableau(tableau).Select(c => c.Tape).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var debut = i;
                for (var k = i - 1; k >= 0; k--)
                    if (liste[k].Role == "assistant" && CroixDuTableau(DernierTableau(liste[k].Contenu)).Any(c => croix.Contains(c.Tape)))
                        debut = k;
                return (liste[i].Contenu, liste.Skip(debut + 1).Where(m => m.Role == "user").Select(m => m.Contenu).ToList());
            }
            return (null, []);
        }

        /// <summary>Le dernier tableau du professeur (ou le message de l'élève) contient un exercice à trous.</summary>
        public static bool TrousEnCours(string? message, string? dernierDuProfesseur)
        {
            if (!string.IsNullOrEmpty(message) && Trous().IsMatch(message)) return true;
            if (string.IsNullOrEmpty(dernierDuProfesseur)) return false;
            var ardoises = Ardoise().Matches(dernierDuProfesseur);
            return ardoises.Count > 0 && Trous().IsMatch(ardoises[^1].Groups["c"].Value);
        }

        /// <summary>
        /// L'élève DEMANDE explicitement un nouveau travail (un texte à corriger, un autre exercice, « on passe à… »).
        /// #104 KO lot 6 (Seconde, Lucía). #104 v2 (Ismail) : plus de seuil de longueur ni d'« explique » / « conjugue » /
        /// « autre » seuls : un élève bloqué (« Je comprends pas, tu peux m'expliquer ? ») ou qui répond en une longue
        /// phrase (#95 Seconde, 18 mots) est toujours dans l'exercice.
        /// </summary>
        [GeneratedRegex(@"(?<!\p{L})(?:text[eo]s?(?!\p{L})|(?:autres?|otr[oa]s?|nouve(?:au|l|lle))\s+(?:exercices?|ejercicios?|textes?|textos?|sujets?|temas?|chose|cosa)(?!\p{L})|on\s+change|on\s+passe|passer\s+à|pasamos\s+a|cambiamos)", RegexOptions.IgnoreCase)]
        private static partial Regex AutreDemande();

        public static bool PasseAAutreChose(string? message) =>
            !string.IsNullOrWhiteSpace(message) && AutreDemande().IsMatch(Dit(message));

        // ------------------------------------------------------------------ le verdict d'une réponse courte

        /// <summary>
        /// LE TROU DU CODE (cause réelle du retest KO #94/#98) : le rappel « réponse courte » (#87, <see cref="ReponseCourte"/>)
        /// dit « si elle est juste, ta réponse COMMENCE par « Oui » », et le modèle juge sur le SENS. D'où « Oui, c'est bien ça
        /// pour "hablé" ! » sur « Ayer yo hable » et « Oui, "Yo soy estudiante" est juste ! » en français. Ce rappel, au tour
        /// même, l'emportait sur le bloc commun, loin dans le système.
        /// </summary>
        public const string PasDeOuiSurUneFaute =
            "[SA RÉPONSE CONTIENT DES FAUTES D'ÉCRITURE (voir « ÉCRIT DE L'ÉLÈVE ») : elle n'est PAS juste. Ne commence pas par "
            // Audit espagnol 2 (D8) : « ¡Muy bien, Léa! La frase tiene buen sentido… » sur une phrase à deux fautes.
            + "« Oui » ni par un compliment (« ¡Muy bien! », « ¡Bien! », « Bravo », « Parfait », « Excellent »), et ne dis pas "
            + "« c'est bien ça ».]";

        /// <summary>
        /// Audit espagnol 2 (D8) : le rappel de verdict du tour. <paramref name="rappelSansFaute"/> = le rappel #87 que le
        /// tour recevrait sans faute (réponse courte, ou réponse suivie d'une question), null sinon. Avec des fautes tapées
        /// sûres, c'est toujours « pas de Oui », QUELLE QUE SOIT LA LONGUEUR (une phrase longue qui répond à « Cuéntame »
        /// n'avait que le fait d'écrit et recevait « ¡Muy bien! ») ; seule exception gardée : une copie déjà jugée (#88,
        /// rien de plus sur une copie). Sans faute tapée : rien ne change.
        /// </summary>
        public static string? RappelDuVerdict(bool fautesTapees, string? rappelSansFaute, bool copieDejaJugee) =>
            !fautesTapees ? rappelSansFaute
            : rappelSansFaute is not null || !copieDejaJugee ? PasDeOuiSurUneFaute
            : null;

        public const string JusteVeutDireBienEcrite =
            "[Cours de langue, réponse TAPÉE : « juste » veut dire aussi bien ÉCRITE (accents, ñ, ¿ ¡, article et genre). "
            + "Une seule faute d'écriture, et ce n'est pas un « Oui ».]";

        /// <summary>#104 KO lot 8 : la forme juste ne monte jamais seule au tableau, la règle l'accompagne.</summary>
        public const string RegleApresBonneReponse =
            "[SI TU VALIDES SA RÉPONSE : ton [ARDOISE] de ce message montre la forme juste ET, juste dessous, la règle en "
            + "une ligne (« Mi madre está cansada hoy. » puis « estar : un état passager ») ; jamais la phrase seule. Si "
            + "elle est fausse : sa phrase telle qu'il l'a écrite + une ligne ✗ par faute que tu cites ; ensuite, ni ta "
            // Audit 1105 (B1) : ✗ « es » au tableau, puis « [ES]¿Tu madre está cansada siempre, o solo hoy?[/ES] ».
            + "question, ni ton indice, ni la voix ne contiennent la forme juste d'un mot que tu viens de marquer ✗ (pas "
            + "« ¿Tu madre está…? » après ✗ « es ») : il doit la trouver.]";

        /// <summary>#104 KO lot 10 : tous les mots ✗ du tableau sont réécrits justes, aucune faute vue par le code.</summary>
        public const string ToutCorrige =
            "[IL A CORRIGÉ TOUS LES MOTS ✗ DU TABLEAU : valide-le, et ce message contient OBLIGATOIREMENT un [ARDOISE] qui "
            + "remplace l'ancien : sa phrase juste telle qu'il vient de l'écrire, puis juste dessous la règle en une ligne "
            + "(« estar : un état passager »), sans plus aucune ligne ✗. Sans [ARDOISE], le tableau garderait sa phrase "
            + "fausse.]";

        /// <summary>#100 KO lot 10 : une autre phrase dans la langue pendant une correction en cours.</summary>
        public static string JugerLAutrePhraseDAbord(string phrase, string nomLangue, bool sansFauteVue = false) =>
            $"[IL A ÉCRIT UNE AUTRE PHRASE EN {nomLangue.ToUpperInvariant()} : « {phrase} »."
            + (sansFauteVue ? " " + AucuneFauteVue : "")
            + " Ce n'est pas la correction "
            + "attendue, mais c'est une phrase à JUGER, et D'ABORD : ta première phrase la cite et dit si elle est juste "
            + "(« … : c'est juste ! ») ou nomme sa faute. Ensuite réponds à sa question s'il en pose une. Enfin seulement, "
            + "reviens aux mots ✗ du tableau.]";

        /// <summary>
        /// #100 KO lot 10 (Min's 10h05, solution A) : « Hablo un poco español » (juste) déclarée fausse, « il manque un
        /// petit mot : on dit « hablo un poco de español » ». Le code n'y voyait aucune faute : il le dit. La garde de
        /// sortie <see cref="AutrePhraseJusteGarde"/> relit ce repère.
        /// </summary>
        public const string AucuneFauteVue =
            "Le code n'y voit aucune faute d'écriture (accents, ñ, signes) ; il ne juge pas la grammaire. Ne la dis fausse "
            + "que pour une faute CERTAINE (verbe, accord, pronom…), jamais pour un mot qui peut y être ou pas : une variante "
            + "juste n'est pas une faute, n'y ajoute ni n'en retire aucun mot.";

        /// <summary>Mots-outils français qui ne sont pas espagnols (« la », « que », « me » écartés).</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:je|j['’]|tu|il|elle|n['’]|pas|le|les|des|du|est|c['’]est|mon|ma|mes|sur|avec|pour|ai|suis|comment|quoi|et|qui|ce|donc|mais|voudrais|veux|fais|peux)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex MotOutilFrancais();

        private static string SansAccents(string s)
        {
            var d = s.Normalize(NormalizationForm.FormD);
            return new string(d.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();
        }

        /// <summary>
        /// #100 KO lot 10 : les phrases de <paramref name="message"/> écrites dans la langue (pas en français, 2 mots au
        /// moins, suite continue depuis la première), si AUCUNE n'est un essai sur la phrase du tableau (la moitié de ses
        /// mots, accents ignorés). Null sinon : il corrige (même mal), ou il n'écrit qu'en français.
        /// </summary>
        internal static string? AutrePhraseDansLaLangue(string? message, string tableau)
        {
            if (string.IsNullOrWhiteSpace(message) || EssaiSurLeTableau(message, tableau) is not false) return null;
            var phrases = Phrases(message);
            var dansLaLangue = new List<string>();
            foreach (var p in phrases)
            {
                if (p.Contains('?') || p.Contains('¿') || !p.Contains(' ') || Mots(p).Count < 2 || !EnEspagnol(p)) break;
                dansLaLangue.Add(p);
            }
            return dansLaLangue.Count > 0 ? string.Join(" ", dansLaLangue) : null;
        }

        private static List<string> Phrases(string message) =>
            Regex.Split(Dit(message), @"(?<=[.!?…])\s+|\n+").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

        private static List<string> Mots(string p) => Regex.Matches(SansAccents(p), @"\p{L}+").Select(m => m.Value).ToList();

        /// <summary>
        /// Le message est un essai sur la phrase du tableau : une de ses phrases reprend la moitié des mots de la phrase
        /// du tableau (accents ignorés), ou il ne tient qu'en 3 mots (le mot corrigé seul). Null si le tableau n'a pas de
        /// phrase (que des lignes ✗).
        /// </summary>
        internal static bool? EssaiSurLeTableau(string message, string tableau)
        {
            var motsTableau = tableau.Split('\n').Where(l => !l.Contains('✗')).SelectMany(Mots).ToHashSet();
            if (motsTableau.Count == 0) return null;
            if (Mots(Dit(message)).Count <= 3) return true;
            return Phrases(message).Any(p => Mots(p).Distinct().Count(motsTableau.Contains) * 2 >= motsTableau.Count);
        }

        /// <summary>
        /// #116 : le mot que l'élève a mis À LA PLACE du mot ✗ <paramref name="tape"/> en réécrivant la phrase du tableau
        /// (« Mi madre es cansada hoy. » pour ✗ « esta » dans « Mi madre esta cansada hoy. »), avec la phrase qui le porte.
        /// v2 (Omar) : c'est une vraie RÉÉCRITURE de la ligne du tableau. Les autres mots de la ligne, comparés sur leurs
        /// 4 premières lettres sans accents (« cansado » pour « cansada »), se retrouvent DANS L'ORDRE autour du mot, pour plus
        /// de la moitié d'entre eux ; au moins un voisin direct (un vrai mot, pas le début / la fin de phrase) est à sa place ;
        /// le mot mis à la place n'est pas un autre mot du tableau (mot oublié) ; un mot ✗ en début / fin de ligne reste en
        /// début / fin de phrase ; jamais une phrase française. Un mot-outil
        /// (« y », « el ») ou la fin de phrase ne suffit donc plus (« Quiero trabajar ser y estar. » sous « Hablo un poco
        /// espanol y frances. »). Null si le mot est le même (accents ignorés : essai sur l'accent, ou forme juste), ou si
        /// aucune phrase ne s'aligne.
        /// </summary>
        public static (string Mot, string Phrase)? MotALaPlace(string tape, string tableau, string message)
        {
            static string Cle(string w) { var s = SansAccents(w); return s.Length > 4 ? s[..4] : s; }
            static List<string> Jetons(string p) => Regex.Matches(p, @"\p{L}+").Select(m => m.Value).ToList();
            // Mots de a retrouvés dans le même ordre dans b (plus longue sous-suite commune, sur les clés).
            static int EnOrdre(List<string> a, List<string> b)
            {
                var d = new int[a.Count + 1, b.Count + 1];
                for (var x = 1; x <= a.Count; x++)
                    for (var y = 1; y <= b.Count; y++)
                        d[x, y] = a[x - 1] == b[y - 1] ? d[x - 1, y - 1] + 1 : Math.Max(d[x - 1, y], d[x, y - 1]);
                return d[a.Count, b.Count];
            }
            var cle = SansAccents(tape);
            foreach (var ligne in tableau.Split('\n').Where(l => !l.Contains('✗')))
            {
                var t = Jetons(ligne);
                var i = t.FindIndex(w => SansAccents(w) == cle);
                if (i < 0 || t.Count < 3) continue;
                var k = t.Select(Cle).ToList();
                var autres = k.Where((_, n) => n != i).ToHashSet();
                // « Ma réponse : Mi madre es cansada hoy. » : la phrase après les deux-points compte seule.
                foreach (var p in Phrases(message).Select(p => p.Contains(':') ? p[(p.LastIndexOf(':') + 1)..].Trim() : p))
                {
                    if (MotOutilFrancais().IsMatch(p)) continue;
                    var u = Jetons(p);
                    var ku = u.Select(Cle).ToList();
                    for (var j = 0; j < u.Count; j++)
                    {
                        var avant = i > 0 && j > 0 && ku[j - 1] == k[i - 1];
                        var apres = i < t.Count - 1 && j < u.Count - 1 && ku[j + 1] == k[i + 1];
                        if (!avant && !apres) continue;
                        // Mot ✗ en début / fin de ligne : sa place reste le début / la fin de la phrase (« …y el examen
                        // esta cerca. » sous « …espanol y frances. » ne met pas « el » à la place de « frances »).
                        if ((i == 0) != (j == 0) || (i == t.Count - 1) != (j == u.Count - 1)) continue;
                        if (SansAccents(u[j]) == cle) return null;
                        if (autres.Contains(ku[j])) continue;
                        var retrouves = EnOrdre(k[..i], ku[..j]) + EnOrdre(k[(i + 1)..], ku[(j + 1)..]);
                        if (retrouves * 2 > t.Count - 1) return (u[j], p);
                    }
                }
            }
            return null;
        }

        /// <summary>Mots qui disent « espagnol » à coup sûr dans une phrase sans mot-outil français.</summary>
        private static readonly HashSet<string> SignesEspagnol = new(MotsOutils["es"].Where(m => m is not ("y" or "es")), StringComparer.Ordinal)
        {
            "me", "llamo", "llama", "hablo", "habla", "se", "una", "unos", "unas", "nosotros", "vosotros", "ellos",
            "ella", "él", "está", "están", "estás", "estoy", "tienes", "tiene", "vivo", "vive", "nuestro", "nuestra",
            "su", "sus", "porque", "entonces", "ahora", "mañana", "también", "hermano", "hermana", "madre", "padre",
        };

        /// <summary>#100 KO lot 10 : une phrase espagnole = aucun mot-outil français ET un signe sûr (mot espagnol, ñ, á í ó ú, ¡).</summary>
        private static bool EnEspagnol(string phrase)
        {
            if (MotOutilFrancais().IsMatch(phrase)) return false;
            if (phrase.IndexOfAny(['ñ', 'Ñ', 'á', 'í', 'ó', 'ú', '¡']) >= 0) return true;
            return Regex.Matches(phrase.ToLowerInvariant(), @"\p{L}+").Any(m => SignesEspagnol.Contains(m.Value));
        }

        /// <summary>La même précision hors espagnol (Marine, anglais…) : sans « ñ, ¿ ¡ ».</summary>
        public const string JusteVeutDireBienEcriteAutres =
            "[Cours de langue, réponse TAPÉE : « juste » veut dire aussi bien ÉCRITE (orthographe exacte de chaque mot). "
            + "Une seule faute d'écriture, et ce n'est pas un « Oui ».]";

        /// <summary>Le professeur enseigne une langue étrangère, la réponse est tapée, et le code y voit des fautes sûres.</summary>
        public static bool FautesTapees(string? agentSlug, string? message, bool ditAuMicro) =>
            !ditAuMicro && PromptsPedagogiques.LangueDe(agentSlug) == "es" && FautesTapeesEspagnol(message).Count > 0;

        /// <summary>
        /// Audit espagnol 2 (D8, 🟡 3 d'Ismail) : les fautes de <see cref="FautesEspagnol"/> SAUF le mot qu'il CITE dans
        /// une question en français sur son sens ou son écriture (« C'est quoi un medico ? », « Comment on écrit pelicula
        /// en espagnol ? ») : ce n'est pas une réponse, il demande. Le mot reste une faute s'il revient dans une autre
        /// phrase du message. Une faute de genre reste (« c'est bien la coche ? » propose une forme : #95 v3).
        /// </summary>
        public static IReadOnlyList<(string Tape, string Juste, string Pourquoi)> FautesTapeesEspagnol(string? message)
        {
            var fautes = FautesEspagnol(message);
            if (fautes.Count == 0) return fautes;
            // v2 (🟠 d'Ismail) : on ne retire QUE le mot cité, jamais toute la phrase (« Fui al cine el sabado, comment on
            // dit film ? » : sabado reste une faute). Mot cité = 1er mot après la tournure (articles, « quoi »… sautés),
            // ou le mot seul devant elle dans sa phrase (« pelicula ça veut dire quoi », « medico, ça s'écrit comment ? »).
            var texte = Dit(message!);
            var positionsCitees = new HashSet<int>();
            var debut = 0;
            foreach (var p in Regex.Split(texte, @"(?<=[.!?\n])"))
            {
                var mots = Regex.Matches(p, @"\p{L}+").ToList();
                foreach (Match t in QuestionEnFrancaisSurUnMot().Matches(p))
                {
                    var apres = mots.FirstOrDefault(m => m.Index >= t.Index + t.Length && !MotsAutourDeLaQuestion.Contains(m.Value));
                    if (apres != null) positionsCitees.Add(debut + apres.Index);
                    var avant = mots.Where(m => m.Index + m.Length <= t.Index && !MotsAutourDeLaQuestion.Contains(m.Value)).ToList();
                    if (avant.Count == 1) positionsCitees.Add(debut + avant[0].Index);
                }
                debut += p.Length;
            }
            if (positionsCitees.Count == 0) return fautes;
            var cites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ailleurs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(texte, @"\p{L}+"))
                (positionsCitees.Contains(m.Index) ? cites : ailleurs).Add(m.Value);
            return fautes.Where(f => f.Pourquoi.StartsWith("genre") || !cites.Contains(f.Tape) || ailleurs.Contains(f.Tape)).ToList();
        }

        /// <summary>Mots sautés pour trouver le mot cité autour de la tournure (articles, liaison, restes de la tournure).</summary>
        private static readonly HashSet<string> MotsAutourDeLaQuestion = new(StringComparer.OrdinalIgnoreCase)
        {
            "un", "une", "le", "la", "les", "l", "el", "los", "las", "du", "de", "des", "d", "mot", "ce", "quoi", "koi",
            "e", "que", "qu", "ça", "ca", "veut", "dire", "c", "est", "en", "espagnol",
        };

        /// <summary>Question en français sur le sens ou l'écriture d'un mot (avec ou sans « ? »).</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:c['’]est\s+quoi|c\s+(?:koi|quoi)|c['’]est\s+koi|comment\s+(?:on\s+)?tradui(?:t|re)|qu['’]est[\s-]ce\s+qu|(?:ça|ca|cela)\s+veut\s+dire|veut\s+dire\s+quoi|que\s+veut\s+dire|(?:ça|ca)\s+signifie|signifie\s+quoi|que\s+signifie|comment\s+(?:on\s+)?(?:dit|[ée]crit|[ée]crire|prononce)|comment\s+dit-on|comment\s+(?:ça|ca)\s+(?:se\s+dit|s['’][ée]crit|se\s+prononce)|comment\s+s['’][ée]crit|(?:ça|ca)\s+(?:se\s+dit|s['’][ée]crit)\s+comment|on\s+(?:dit|[ée]crit)\s+comment|se\s+traduit)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex QuestionEnFrancaisSurUnMot();

        /// <summary>La précision à joindre au rappel « commence par Oui » d'un cours de langue étrangère (null sinon).</summary>
        public static string? PrecisionDuVerdict(string? agentSlug, bool ditAuMicro) =>
            !ditAuMicro && PromptsPedagogiques.LangueDe(agentSlug) is { } l && l != "fr"
                ? (l == "es" ? JusteVeutDireBienEcrite : JusteVeutDireBienEcriteAutres) : null;

        /// <summary>
        /// #95 v3 : une QUESTION de vocabulaire (« la voiture, en espagnol, c'est bien la coche ? ») et pas une phrase
        /// espagnole tapée qui finit par « ? » (« ¿Estas lista para el examen? », « Como te yamas? ») : il faut le « ? »
        /// ET, soit seulement des fautes de genre, soit une demande en français. Sinon : tableau imposé, sans forme juste.
        /// </summary>
        internal static bool QuestionDeVocabulaire(string message, IReadOnlyList<(string Tape, string Juste, string Pourquoi)> fautes)
        {
            var dit = Dit(message);
            if (!dit.TrimEnd().EndsWith('?')) return false;
            return fautes.All(f => f.Pourquoi.StartsWith("genre")) || DemandeEnFrancais().IsMatch(dit);
        }

        /// <summary>Tournure de demande en français autour d'un mot (« c'est bien », « en espagnol », « on dit »…).</summary>
        [GeneratedRegex(@"(?<!\p{L})(?:c'est\s+bien|c['’]est\s+(?:juste|correct|comme\s+[cç]a)|en\s+espagnol|on\s+dit|ça\s+se\s+dit|ca\s+se\s+dit|se\s+dit|comment\s+(?:on\s+)?dit|veut\s+dire|est-ce\s+que|ça\s+s['’][ée]crit|ca\s+s['’][ée]crit|s['’][ée]crit)(?!\p{L})", RegexOptions.IgnoreCase)]
        private static partial Regex DemandeEnFrancais();

        // ------------------------------------------------------------------ le fait

        /// <summary>
        /// Le fait du tour pour un professeur de langue étrangère, ou null (aucun jeton). <paramref name="historiqueEleve"/>
        /// = ses messages d'avant (pour qu'une demande « plus en espagnol » tienne toute la séance).
        /// </summary>
        public static string? Fait(string? agentSlug, string? niveau, string? message, string? dernierDuProfesseur,
            IEnumerable<string?>? historiqueEleve, bool ditAuMicro, bool accueil = false,
            string? porteurDuTableau = null, IEnumerable<string?>? reponsesDepuisLeTableau = null,
            IEnumerable<(string Role, string? Contenu)>? fil = null, bool ecouteOuverte = false)
        {
            // #95 KO lot 11 : le tableau À L'ÉCRAN (dernier [ARDOISE] récent) porte la correction en cours, même si le
            // dernier message du professeur n'en a pas.
            var tableauProf = porteurDuTableau ?? dernierDuProfesseur;
            var langue = PromptsPedagogiques.LangueDe(agentSlug);
            if (langue is null || langue == "fr") return null;
            var nom = NomDeLaLangue.GetValueOrDefault(langue, "la langue");
            var sb = new StringBuilder();

            // Fait 4 et fait 5 décidés ICI (#111 KO lot 14) : le fait 1 bis a besoin de savoir si le fait 5 parlera.
            var apprendre = !string.IsNullOrEmpty(message) && ApprendreADire().IsMatch(Dit(message));
            // #129 (Adam, 04/12) : « J'ai essayé de prononcer « Mi madre esta en casa ». » (verdict du micro) cite le MODÈLE du
            // professeur : ni une réponse à la correction en cours, ni une transcription. A7 le lisait comme « esta » redit au
            // bon son → « c'est CORRIGÉ » + « tout est corrigé » : le professeur validait sa phrase écrite jamais corrigée.
            var verdictSon = Voix.PrononciationEnLangue.LireVerdict(message);
            var correctionEnCours = verdictSon is null && !accueil && !apprendre && !string.IsNullOrWhiteSpace(message) && !PasseAAutreChose(message)
                && DernierTableau(tableauProf) is { } tableauEnCours && tableauEnCours.Contains('✗');

            // Audit 1105 (A7) : au micro, les mots ✗ du tableau redits avec le bon son (accents perdus par la transcription).
            // #111 KO lot 14 (CAUSE) : A7 y ajoutait les mots en attente des tableaux d'AVANT (MotsEnAttente du fil) et le fait
            // 1 bis les retirait de sa liste « transcription, pas une faute » en comptant sur le fait 5… qui ne part que si le
            // tableau AFFICHÉ porte une ✗. « frances » (faute tapée d'une séance d'avant, laissée « pour plus tard ») redit au
            // micro sur un tableau sans ✗ ne recevait donc plus aucun fait : le professeur le reprochait (« il manque un accent »).
            // Désormais : « redit = corrigé » seulement pour les ✗ du tableau affiché pendant une correction en cours (fait 5) ;
            // un mot en attente d'avant, redit au micro, reste EN ATTENTE et n'est pas reproché (fait 1 bis).
            var (messageAuSon, redits) = ditAuMicro && correctionEnCours
                ? AuSon(message!, CroixDuTableau(DernierTableau(tableauProf)))
                : (message, new List<string>());

            // 1. Orthographe d'une réponse TAPÉE (pas au micro : elle se juge au son).
            if (langue == "es" && !ditAuMicro)
            {
                // Audit 2 (D8) : pas le mot cité dans une question en français (« C'est quoi un medico ? »).
                var fautes = FautesTapeesEspagnol(message);
                if (fautes.Count > 0)
                {
                    // #95 KO lot 7 : plus de « forme juste : … » ici (le professeur la recopiait au tableau), et le
                    // tableau est DONNÉ par le code : ses phrases telles quelles + une ligne ✗ par faute.
                    sb.Append("[ÉCRIT DE L'ÉLÈVE, VÉRIFIÉ PAR LE CODE — il a TAPÉ ces formes fausses : ");
                    sb.Append(string.Join(" ; ", fautes.Select(f => $"« {f.Tape} » ({IndiceSansReponse(f)})")));
                    if (QuestionDeVocabulaire(message!, fautes))
                    {
                        // Une QUESTION de vocabulaire (« c'est bien la coche ? ») : il demande, on lui répond.
                        // #95 KO lot 9 (🟡) : « on dit "el coche" » donnait l'article sans le laisser chercher.
                        sb.Append(". C'est une question : commence par « presque », dis que l'article ne va pas et fais-le "
                            + "chercher (la terminaison ne dit pas toujours le genre) ; n'écris pas l'article juste avant "
                            + "qu'il l'ait proposé. Ne valide pas une forme fausse. C'est un message écrit : ne parle pas "
                            + "de sa prononciation.]");
                    }
                    else
                    {
                        sb.Append(". Ne valide PAS ce qu'il a écrit tant qu'elles y sont, même si le sens est bon. Dis ce qui "
                            + "est juste, puis NOMME chaque mot fautif sans jamais écrire sa forme juste : ni dans ton texte, "
                            + "ni à l'ardoise, ni dans la voix, ni glissée dans ta question, ni dans un indice (jamais la liste "
                            + "des pronoms ou des terminaisons de toutes les personnes : elle contient la réponse), même si ce mot a déjà été "
                            + "corrigé plus tôt (dis seulement que c'est le même mot que tout à l'heure, sans le réécrire juste : jamais "
                            + "« c'est le même mot que « … » » avec un mot accentué ou corrigé). Ton bloc "
                            + "[ARDOISE] de ce message contient EXACTEMENT ces lignes du code (aucune phrase corrigée, aucune "
                            + "phrase qu'il n'a pas encore écrite), plus les lignes ✗ des autres fautes que tu vois :\n---\n");
                        sb.Append(TableauDesFautes(message, fautes));
                        // #104 KO lot 8 : « EXACTEMENT ces lignes, et rien d'autre » interdisait la ligne ✗ d'une faute
                        // que le code ne voit pas (« cansado » : accord) alors que le professeur la citait. Audit 1105 (C2,
                        // « comimos en el restorante » jamais signalé, « juste un mot à revoir ») : le code ne voit qu'une
                        // partie des fautes ; le professeur relit TOUTE la phrase.
                        sb.Append("\n---\nLe code ne voit que les accents, le ñ, le ¿ et quelques fautes connues : RELIS le "
                            + "reste de sa phrase mot par mot (orthographe de chaque mot, verbe, accord, pronom). Pour chaque "
                            + "AUTRE faute, ajoute sa ligne « ✗ « mot » : indice » sous celles-ci, sans la forme juste : chaque "
                            + "faute a sa ligne ✗, et ne dis jamais « juste un mot à revoir » sans avoir tout relu. "
                            + "Ne lui demande jamais de recopier une correction : il cherche, tu valides ENSUITE, "
                            + "et c'est seulement là que la forme juste remplace la sienne au tableau. C'est un message "
                            + "écrit : ne parle pas de sa prononciation.]");
                    }
                }
            }

            // 1 bis. Réponse VENUE DU MICRO (signalement #111) : la transcription perd les accents et le ñ ; le professeur
            // relevait « esta » (= está) comme une faute d'écriture. Le code lui dit quels mots sont la transcription.
            else if (langue == "es" && verdictSon is null)
            {
                var perdus = FautesEspagnol(message).Where(f => !f.Pourquoi.StartsWith("genre") && !f.Pourquoi.StartsWith("accord") && !f.Pourquoi.StartsWith("pronom"))
                    // Audit 1105 (A7) : un mot ✗ du tableau redit au micro est traité par la correction en cours (fait 5).
                    .Where(f => !redits.Contains(f.Tape, StringComparer.OrdinalIgnoreCase)).ToList();
                if (perdus.Count > 0)
                {
                    // #111 KO lot 14 : un mot encore en attente d'une correction ÉCRITE (tableau d'avant) reste en attente ; il
                    // n'est ni reproché ni déclaré corrigé sur ce message dit au micro.
                    var enAttente = fil is null || accueil ? [] : MotsEnAttente(fil, null).Select(m => m.Tape)
                        .Where(t => perdus.Any(f => string.Equals(f.Tape, t, StringComparison.OrdinalIgnoreCase))).ToList();
                    sb.Append(RepereMicro + ", PAS TAPÉ — la transcription a écrit ");
                    // #95 KO lot 9 : « pour « está » » donnait la forme juste au professeur, qui la recopiait
                    // (« Es la misma palabra que antes, "está" », puis « réécris "Mi madre está cansada" avec l'accent »).
                    sb.Append(string.Join(", ", perdus.Select(f => $"« {f.Tape} »")));
                    sb.Append(" sans ses accents, son ñ ou son ¿ : ce n'est PAS une faute de l'élève. N'en parle pas, ne "
                        + "réécris pas ces mots avec leurs accents, ne lui demande pas de les réécrire "
                        // #111 v2 (🟡 d'Omar) : « ni plus tard » contredisait « à reprendre plus tard à l'écrit » d'un mot en attente.
                        + (enAttente.Count > 0 ? "maintenant" : "(ni maintenant ni plus tard)")
                        // Audit 1105 (A7) : « fais-le TAPER » (fait du micro) l'emportait : « tape-moi la phrase avec l'accent ».
                        + " : juge le SON. Même si tu lui avais demandé de réécrire sa phrase, ne lui demande pas "
                        + "de la taper pour ces mots : le son suffit.");
                    if (enAttente.Count > 0)
                        sb.Append($" {string.Join(", ", enAttente.Select(t => $"« {t} »"))} attendai{(enAttente.Count > 1 ? "en" : "")}t déjà "
                            + "une correction ÉCRITE d'avant : ce n'est pas corrigé pour autant, ça reste à reprendre plus tard À "
                            + "L'ÉCRIT (tapé), jamais sur ce message dit au micro.");
                    sb.Append(']');
                }
            }

            // #129 : au tour d'un verdict de prononciation, sa correction ÉCRITE en attente le reste (seul ce tour parle).
            if (verdictSon is not null && !accueil)
            {
                var enAttente = fil is not null ? MotsEnAttente(fil, null).Select(m => m.Tape).ToList()
                    : MotsEncoreACorriger(tableauProf, null, reponsesDepuisLeTableau).ToList();
                if (enAttente.Count > 0)
                {
                    if (sb.Length > 0) sb.Append("\n\n");
                    sb.Append($"[CORRECTION ÉCRITE TOUJOURS EN ATTENTE : {string.Join(", ", enAttente.Select(t => $"« {t} »"))}. Ce tour est "
                        + "seulement sa prononciation de ton modèle : suis le verdict de l'écran, ne dis pas que sa phrase écrite "
                        + "est juste ou complète et ne la remets pas au tableau comme juste. Il la corrigera plus tard, en la tapant.]");
                }
            }

            // 2. Part de langue : la classe, ce qu'il écrit, ce qu'il demande (et qui tient toute la séance).
            var rang = RangDeClasse(niveau);
            var demande = DemandeEnCours(langue, message, historiqueEleve);
            var ecritDansLaLangue = PartDeLaLangue(langue, message) >= 0.25;
            if (demande || rang >= 9 || ecritDansLaLangue)
            {
                if (sb.Length > 0) sb.Append("\n\n");
                var part = demande || rang >= 11
                    ? $"PRESQUE TOUT TON MESSAGE EN {nom.ToUpperInvariant()}"
                    // Audit 1105 (🟡 A3, 5e) : « tes félicitations… en espagnol » + « réponds-lui en espagnol » donnait un
                    // message surtout en français à un élève qui venait d'écrire en espagnol.
                    : rang >= 9 || ecritDansLaLangue
                        ? $"AU MOINS LA MOITIÉ DE TON MESSAGE EN {nom.ToUpperInvariant()}"
                        : $"tes félicitations, consignes courtes et relances en {nom}";
                sb.Append($"[LANGUE DE CE MESSAGE — {part} : félicitations, consignes, questions et relances dans la "
                    + $"langue, avec des mots simples qu'il connaît ; le français seulement pour une règle de grammaire "
                    + $"difficile ou une incompréhension, en une phrase (balise de voix comme d'habitude).");
                if (demande) sb.Append($" Il t'a DEMANDÉ de lui parler davantage en {nom} : fais-le, et garde-le pour la suite de la séance.");
                else if (ecritDansLaLangue) sb.Append($" Il t'écrit en {nom} : réponds-lui en {nom}.");
                // #130 (D11, Adam 04/12, 5e) : après « Compra manzanas y pan. », « réponds-lui en espagnol » l'emportait sur le
                // rappel D11 : 2e question « ¿a quién ve Juan en el mercado? ». Pendant une écoute, la question reste en français.
                if (ecouteOuverte && langue == "es" && rang is > 0 and <= 7 && (demande || ecritDansLaLangue))
                    sb.Append(" SAUF tes questions de compréhension sur le passage écouté : TOUTES en français (il est en "
                        + "5e ou avant), même après une réponse en espagnol.");
                sb.Append(']');
            }

            // 3. Exercice à trous au tableau : c'est à lui de les remplir, à CHAQUE tour (#95). #104 KO lot 6 : l'ancien
            // « recopie l'exercice » figeait le tableau sur l'exercice d'avant pendant que le professeur corrigeait le
            // nouveau texte (« Te escribo un pequeño texto, corrígelo ») ; il est retiré, et une demande explicite de
            // nouveau travail ajoute seulement que le tableau suit ce travail (#104 v2 : la consigne des trous reste).
            if (TrousEnCours(message, dernierDuProfesseur))
            {
                if (sb.Length > 0) sb.Append("\n\n");
                sb.Append("[EXERCICE À TROUS EN COURS : les trous sont à l'élève. Ne remplis aucun trou toi-même avant sa "
                    + "réponse, ni au tableau ni dans ton texte, même s'il l'avait trouvé une autre fois. Après sa réponse, "
                    + "le tableau montre ce qu'il a écrit (avec ✗ si c'est faux, la forme juste et la règle si c'est juste).");
                if (PasseAAutreChose(message))
                    sb.Append(" Il passe à autre chose : le tableau suit ce nouveau travail ; l'ancien exercice garde ses "
                        + "trous, ne les remplis pas.");
                sb.Append(']');
            }

            // 4. « Je voudrais apprendre à dire mon âge, j'ai douze ans » : pas SA phrase en modèle. #95 KO lot 7 : le
            // professeur ouvrait par « Oui, "tengo doce años" c'est exactement ça » et gardait au tableau l'ancienne
            // phrase qui la contenait déjà.
            if (apprendre)
            {
                if (sb.Length > 0) sb.Append("\n\n");
                sb.Append("[IL VEUT APPRENDRE À DIRE QUELQUE CHOSE : il n'a encore rien dit dans la langue, donc pas de "
                    + "« Oui, c'est exactement ça ». Montre la structure avec un AUTRE exemple (autre nombre, autre "
                    + "personne), au tableau et à l'oral, puis demande-lui de construire SA phrase. N'écris jamais sa phrase "
                    + "à lui, ni au tableau, ni dans ton texte, ni dans ta question. Le tableau de ce message ne contient QUE "
                    + "la structure et l'autre exemple : n'y remets aucune phrase d'avant (elle peut contenir sa réponse).]");
            }

            // 5. #95 KO lot 7 : une correction EN COURS (lignes ✗ au dernier tableau) et il répond. Le professeur réécrivait
            // toute la phrase corrigée (« Hablo un poco español y francés. ») alors qu'il n'avait corrigé qu'un mot.
            // (correctionEnCours est décidé en tête, avant le fait 1 bis.)
            if (correctionEnCours)
            {
                // Audit 1105 (A7, KO) : au MICRO, « Mi madre esta cansada » redit après ✗ « esta » : la transcription n'écrit
                // pas les accents, donc le son est juste, mais le fait disait « Encore à corriger : esta… redemande-les » et le
                // professeur demandait de TAPER la phrase avec l'accent. Le code remet les accents perdus (mot ✗ qui ne
                // diffère de sa forme juste QUE par les accents / le ñ) avant de juger ce qui reste.
                message = messageAuSon;
                if (sb.Length > 0) sb.Append("\n\n");
                sb.Append("[CORRECTION EN COURS AU TABLEAU (lignes ✗) : remplace seulement ce qu'il vient de corriger "
                    + "lui-même (forme juste + règle en une ligne). Chaque mot ✗ qu'il n'a pas encore réécrit juste reste au "
                    + "tableau tel qu'il l'a écrit, avec sa ligne ✗ et sans sa forme juste ; ne réécris pas sa phrase "
                    + "entière corrigée. S'il se trompe encore, donne un indice de plus (la règle, un autre mot qui suit la "
                    + "même règle), jamais la forme juste à recopier.");
                // #95 KO lot 9 : « Hablo un poco español. » (sans « y frances ») → « complète avec "francés" ».
                var reste = MotsEncoreACorriger(tableauProf, message, reponsesDepuisLeTableau);
                // #116 (lot 12) : après ✗ « esta », il réécrit sa phrase avec un AUTRE mot à sa place (« Mi madre es cansada
                // hoy. ») : « redemande « esta » » faisait citer au professeur l'ancienne phrase, et « es » n'était jamais jugé.
                // Seulement quand le code CONNAÎT la forme juste et que le mot mis à la place n'en est pas une (accents
                // ignorés) : après ✗ « es » (forme juste inconnue), « Mi madre esta cansado » au micro est le bon mot.
                var croixDuTableau = CroixDuTableau(DernierTableau(tableauProf));
                List<(string Tape, string Mot, string Phrase)> remplaces = message is null ? [] : croixDuTableau
                    .Where(c => reste.Contains(c.Tape) && c.Justes.Count > 0)
                    .Select(c => (c.Tape, c.Justes, Place: MotALaPlace(c.Tape, DernierTableau(tableauProf)!, message)))
                    .Where(r => r.Place is not null && !r.Justes.Any(j => SansAccents(j.Trim('¿', '?', ' ')) == SansAccents(r.Place.Value.Mot)))
                    .Select(r => (r.Tape, r.Place!.Value.Mot, r.Place.Value.Phrase)).ToList();
                var aRedemander = reste.Where(t => !remplaces.Any(r => r.Tape == t)).ToList();
                if (aRedemander.Count > 0)
                    sb.Append($" Encore à corriger par lui : {string.Join(", ", aRedemander.Select(t => $"« {t} »"))}. S'il ne les a "
                        + "pas réécrits (oubliés ou laissés de côté), redemande-les en les citant EXACTEMENT comme ci-dessus, "
                        + "jamais avec la lettre ou l'accent qui manque, ni dans « complète avec … ».");
                foreach (var phrase in remplaces.Select(r => r.Phrase).Distinct())
                    sb.Append($" Il a RÉÉCRIT sa phrase autrement : « {phrase} ».");
                foreach (var (tape, mot, _) in remplaces)
                    sb.Append($" À la place de « {tape} », il a écrit « {mot} » : juge ce mot dans SA nouvelle phrase.");
                // #116 v2 (Omar) : le code ne sait pas si le mot mis à la place est juste (« parece », « enferma » le sont) :
                // le fait reste neutre, une variante juste se valide.
                if (remplaces.Count > 0)
                    sb.Append(" Juge CETTE nouvelle phrase, pas l'ancienne : relis-la mot par mot et ne lui attribue pas une "
                        + "phrase qu'il n'a pas écrite. Ligne ✗ seulement pour une faute certaine ; une variante juste se "
                        + "valide. Ton [ARDOISE] montre sa nouvelle phrase telle qu'il l'a écrite, et pour chaque faute certaine "
                        + "une ligne ✗ avec un indice sans la forme juste.");
                // #95 KO lot 11 v2 (banc sur le fil exact) : le professeur relisait SES messages d'avant (« trois mots qui
                // attendent : yamo, espanol, frances ») et redemandait des mots déjà corrigés par l'élève. Avec le fil, le code
                // dit lesquels des autres tableaux restent et lesquels sont faits.
                if (fil is not null)
                {
                    var liste = fil.ToList();
                    var autres = MotsEnAttente(liste, message).Select(m => m.Tape)
                        .Where(t => !reste.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();
                    if (autres.Count > 0)
                        sb.Append($" Des tableaux d'avant, encore à corriger : {string.Join(", ", autres.Select(t => $"« {t} »"))}"
                            // #111 KO lot 14 : au micro, cette liste faisait reprocher « frances » redit à voix haute.
                            + (ditAuMicro ? " (plus tard, à l'écrit tapé : jamais sur ce message dit au micro)." : "."));
                    sb.Append(DejaCorriges(liste, reste.Concat(autres).ToList()));
                }
                if (redits.Count > 0)
                    sb.Append($" {RepereRedits} {string.Join(", ", redits.Select(t => $"« {t} »"))} avec le bon SON (la "
                        + "transcription n'écrit pas les accents) : c'est CORRIGÉ. Valide-le sans parler d'accent et sans lui "
                        + "demander de le taper (même si tu lui avais demandé de réécrire sa phrase) ; au tableau, la forme "
                        + "juste remplace la sienne.");
                sb.Append(']');

                // #104 KO lot 10 : il a corrigé le DERNIER mot ✗ (« Mi madre está cansada hoy. ») et le professeur a dit
                // « ¡Perfecto! » sans [ARDOISE] : le tableau a gardé sa phrase fausse et sa ligne ✗ jusqu'à la fin.
                // « remplace seulement ce qu'il vient de corriger » ne suffisait pas : le code le dit, au tour même.
                if (reste.Count == 0 && (langue != "es" || ditAuMicro || FautesEspagnol(message).Count == 0)
                    && EssaiSurLeTableau(message!, DernierTableau(tableauProf)!) is not false)
                    sb.Append("\n\n").Append(ToutCorrige)
                        .Append(redits.Count > 0 ? " [Dit au micro : écris sa phrase AVEC ses accents, sans parler d'accent.]" : "");
                // #100 KO lot 10 : on attend la phrase du tableau et il écrit UNE AUTRE phrase dans la langue (« Me llamo
                // Adam. Hablo un poco español. » + une question sur le ñ) : « redemande-les » l'emportait, sa phrase n'était
                // jamais jugée. Le code la cite et fixe l'ordre : verdict, réponse à sa question, retour au tableau.
                else if (langue == "es" && !ditAuMicro && reste.Count > 0 && AutrePhraseDansLaLangue(message, DernierTableau(tableauProf)!) is { } autre)
                    sb.Append("\n\n").Append(JugerLAutrePhraseDAbord(autre, nom, FautesEspagnol(autre).Count == 0));
            }

            // 5 bis. #104 KO lot 8 : après une bonne réponse, la forme juste s'écrivait SEULE au tableau (« Mi madre está
            // cansada hoy. », « Me levanto a las siete. »), jamais la règle : la consigne du système était trop loin. Le
            // rappel part quand il RÉPOND (pas de « ? ») à une question du professeur et que le code ne voit aucune faute.
            if (verdictSon is null && !accueil && !apprendre && !correctionEnCours && !TrousEnCours(message, dernierDuProfesseur) && !string.IsNullOrWhiteSpace(message)
                && !PasseAAutreChose(message) && !Dit(message).Contains('?')
                && (langue != "es" || ditAuMicro || FautesEspagnol(message).Count == 0)
                && !string.IsNullOrEmpty(dernierDuProfesseur) && Dit(dernierDuProfesseur).Contains('?')
                && Regex.Matches(Dit(message), @"\p{L}+").Count >= 3)
            {
                if (sb.Length > 0) sb.Append("\n\n");
                sb.Append(RegleApresBonneReponse);
            }

            // 6. #95 KO lot 7 : accueil de la séance suivante, « On repart sur "tengo doce años" ? ». Le compte rendu
            // contient la phrase qu'il devait encore produire.
            if (accueil)
            {
                if (sb.Length > 0) sb.Append("\n\n");
                sb.Append("[REPRISE DE SÉANCE : ne cite jamais (au tableau, dans ton texte, dans la voix) une phrase ou une "
                    + "forme qu'il devait encore trouver ou corriger, même si le compte rendu de la dernière séance la "
                    + "contient : redonne la consigne en français (« tu te souviens comment on dit ton âge ? »).");
                // #95 KO lot 9 : « On repart sur "¿Dónde estáis?" ? Tu veux bien me réécrire ce mot corrigé ? ».
                // #95 KO lot 11 : avec le fil, tous les mots ✗ jamais réécrits justes (pas seulement ceux du dernier tableau).
                var reste = fil is null ? MotsEncoreACorriger(tableauProf, null, reponsesDepuisLeTableau)
                    : MotsEnAttente(fil, null).Select(m => m.Tape).ToList();
                if (reste.Count > 0)
                    sb.Append($" Il lui restait à corriger : {string.Join(", ", reste.Select(t => $"« {t} »"))}. Pour y revenir, "
                        + "cite-les EXACTEMENT comme ci-dessus (tels qu'il les a écrits) et demande-lui ce qui manque ; "
                        + "jamais leur forme corrigée, ni dans ta question.");
                // v2 (banc, accueil 10:02) : le [RAPPORT] de la séance d'avant disait encore « Corriger yamo, espanol, frances »
                // alors qu'il avait corrigé yamo et espanol : le professeur les redemandait.
                if (fil is not null) sb.Append(DejaCorriges(fil.ToList(), reste));
                sb.Append(']');
            }

            return sb.Length > 0 ? sb.ToString() : null;
        }
    }
}
