using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// « PLUS PROCHE DE … » VÉRIFIÉ PAR LE CODE — KO retest #77 lot 10 (Adam, 30/11/2026, CE1, Nora, droite 0 / 500 /
    /// 1000). Le dessin est juste (flèche du 700 entre 500 et 1000), mais Nora dit deux fois le contraire : « j'ai mis la
    /// flèche sur 700, entre 500 et 1000, bien plus proche de 1000 », puis « … plus proche de 1000. Maintenant, dis-moi :
    /// est-ce que 700 est plus proche de 500 ou plus proche de 1000 ? » (200 d'écart contre 300). Déjà au lot 8 : « Tu vois,
    /// 700 est plus proche de 1000 que de 500. » Le modèle se trompe sur une comparaison de distances : le code la calcule.
    ///
    /// <see cref="Corriger"/> (et son <see cref="Filtre"/> de flux, phrase par phrase) : une AFFIRMATION « plus proche /
    /// plus près de A » (pas une question, pas un choix « … ou plus proche de B ») dont l'autre borne B est connue
    /// (« que de B », sinon « entre A et B » ou « avant A … après B » dans la réponse, le message de l'élève ou le message
    /// d'avant du prof), et dont le nombre placé N (strictement entre A et B, lu dans ce même contexte) est en fait plus
    /// proche de B. Si UN SEUL nombre N possible rend la phrase vraie (ou à égale distance), rien ne bouge. Correction :
    ///   - « …, bien plus proche de 1000 » (incise après une virgule) → incise retirée (la réponse n'est pas donnée) ;
    ///   - « 700 est plus proche de 1000 que de 500 » → bornes échangées ;
    ///   - sinon « plus proche de 1000 » → « plus proche de 500 ».
    /// <see cref="Fait"/> : quand l'ÉLÈVE affirme « N est plus près de A que de B », le verdict calculé part au prof.
    /// </summary>
    public static partial class ProcheDe
    {
        private const string Nombre = @"(?:\d{1,3}(?:[  ]\d{3})+|\d+)(?!\d)";

        [GeneratedRegex(@"(?<incise>,\s*(?:(?:et\s+)?(?:donc|bien|beaucoup|nettement|un\s+peu|encore|tout|plutôt|plutot|elle\s+est|il\s+est|c'est|c’est)\s+)*)?plus\s+(?:proche|pr[eè]s)\s+(?:de\s+|du\s+|d'|d’)(?<a>" + Nombre + @")(?:\s+que\s+(?:de\s+|du\s+|d'|d’)(?<b>" + Nombre + @"))?(?!\s*(?:,\s*)?ou\b)", RegexOptions.IgnoreCase)]
        private static partial Regex Affirmation();

        [GeneratedRegex(@"entre\s+(?:le\s+)?(?<x>" + Nombre + @")\s+et\s+(?:le\s+)?(?<y>" + Nombre + @")", RegexOptions.IgnoreCase)]
        private static partial Regex Entre();

        [GeneratedRegex(@"(?:avant|apr[eè]s)\s+(?:le\s+)?(?<x>" + Nombre + @")[^.?!\n]{0,40}?(?:avant|apr[eè]s)\s+(?:le\s+)?(?<y>" + Nombre + @")", RegexOptions.IgnoreCase)]
        private static partial Regex AvantApres();

        [GeneratedRegex(Nombre)]
        private static partial Regex Nombres();

        [GeneratedRegex(@"(?<sens>avant|apr[eè]s)\s+(?:le\s+|la\s+)?(?<x>" + Nombre + @")", RegexOptions.IgnoreCase)]
        private static partial Regex Seul();

        [GeneratedRegex(@"(?<n>" + Nombre + @")\s*(?:,\s*)?(?:il\s+|elle\s+)?(?:est|c'est|c’est|se\s+trouve)?\s*(?:bien\s+)?plus\s+(?:proche|pr[eè]s)\s+(?:de\s+|du\s+|d'|d’)(?<a>" + Nombre + @")\s+que\s+(?:de\s+|du\s+|d'|d’)(?<b>" + Nombre + @")", RegexOptions.IgnoreCase)]
        private static partial Regex AffirmationComplete();

        // Sur un texte normalisé (minuscules, sans accents, apostrophes en espaces) : « n' / ne / pas / jamais / ni /
        // aucun(e) / plus du tout ».
        [GeneratedRegex(@"(?<![a-z])(?:n|ne|pas|jamais|ni|aucun|aucune|nullement)(?![a-z])")]
        private static partial Regex Nie();

        // Discours rapporté ou erreur reconnue, n'importe où dans la phrase.
        [GeneratedRegex(@"(?<![a-z])(?:j ai dit|j avais dit|je disais|je t ai dit|j ai ecrit|j avais ecrit|tu as dit|tu avais dit|tu dis|tu disais|on dit|on pourrait croire|je me suis trompee?|je me trompais|tu t es trompee?|c etait faux|c est faux|ce n est pas vrai|ce n etait pas vrai|mon erreur|une erreur|faux)(?![a-z])")]
        private static partial Regex Rapporte();

        private static string Normaliser(string texte)
        {
            var sansAccents = new string(texte.Normalize(NormalizationForm.FormD)
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
            return Regex.Replace(Regex.Replace(sansAccents.ToLowerInvariant(), @"['’]", " "), @"\s+", " ");
        }

        private static long Valeur(string s) => long.Parse(Regex.Replace(s, @"\D", ""), CultureInfo.InvariantCulture);

        private static List<(long X, long Y)> PairesDe(string t) => Entre().Matches(t).Concat(AvantApres().Matches(t))
            .Select(m => (Valeur(m.Groups["x"].Value), Valeur(m.Groups["y"].Value))).ToList();

        // KO #77 lot 13 : « N est plus près de A » SANS « que de B » (l'autre borne vient d'une paire) ; jamais un choix
        // « … de A ou de B ».
        [GeneratedRegex(@"(?<n>" + Nombre + @")\s*(?:,\s*)?(?:il\s+|elle\s+)?(?:est|c'est|c’est|se\s+trouve)?\s*(?:bien\s+)?plus\s+(?:proche|pr[eè]s)\s+(?:de\s+(?:la\s+|le\s+)?|du\s+|d'|d’)(?<a>" + Nombre + @")(?!\s*(?:,\s*)?(?:ou|que)\b)", RegexOptions.IgnoreCase)]
        private static partial Regex AffirmationSimple();

        /// <summary>
        /// La phrase corrigée (ou telle quelle). <paramref name="contexte"/> = ce qui entoure la phrase : la réponse déjà
        /// écrite, le message de l'élève, le message d'avant du prof (bornes « entre / avant-après » et nombres placés).
        /// </summary>
        public static string Corriger(string phrase, string contexte = "")
        {
            if (phrase.TrimEnd().EndsWith('?') || !Affirmation().IsMatch(phrase)) return phrase;
            // CORRIGER d'Ismail (v2) : une phrase qui RAPPORTE une affirmation (« j'avais dit qu'il était plus proche de
            // 1000, c'était faux », « je me suis trompée ») n'est jamais touchée : c'est le prof qui reconnaît son erreur.
            if (Rapporte().IsMatch(Normaliser(phrase))) return phrase;
            var tout = contexte + "\n" + phrase;
            var pairesPhrase = PairesDe(phrase);
            var pairesContexte = PairesDe(tout);
            var nombresPhrase = Nombres().Matches(phrase).Select(m => Valeur(m.Value)).Distinct().ToList();
            var nombres = Nombres().Matches(tout).Select(m => Valeur(m.Value)).Distinct().ToList();

            return Affirmation().Replace(phrase, m =>
            {
                // CORRIGER d'Ismail (v2) : une proposition NIÉE (« 700 n'est pas plus proche de 1000 », « ce n'est pas plus
                // près de 1000 que de 500 ») n'est jamais touchée. La proposition = depuis la dernière « , ; : » avant
                // « plus » (une incise « , bien plus proche » est sa propre proposition, sans négation possible).
                if (!m.Groups["incise"].Success)
                {
                    var avant = phrase[..m.Index];
                    var coupure = avant.LastIndexOfAny([',', ';', ':', '—', '–', '(']);
                    if (Nie().IsMatch(Normaliser(avant[(coupure + 1)..]))) return m.Value;
                }
                var a = Valeur(m.Groups["a"].Value);
                // L'autre borne, la plus proche d'abord : « que de B » ; une paire DANS la phrase (« entre 500 et 1000 »,
                // « avant 1000 … après 500 ») ; « après 500 » / « avant 1000 » seul dans la phrase (banc lot 10 : « il est un
                // peu après le 500, plus proche du 1000 », alors que la phrase d'avant disait « entre 0 et 1000 ») ; enfin
                // une paire du contexte.
                long? b = m.Groups["b"].Success ? Valeur(m.Groups["b"].Value) : null;
                b ??= pairesPhrase.Where(p => p.X == a ^ p.Y == a).Select(p => (long?)(p.X == a ? p.Y : p.X)).LastOrDefault();
                if (b is null)
                {
                    var seuls = Seul().Matches(phrase)
                        .Select(s => (Apres: s.Groups["sens"].Value.StartsWith("ap", StringComparison.OrdinalIgnoreCase), X: Valeur(s.Groups["x"].Value)))
                        .Where(s => s.Apres ? s.X < a : s.X > a).Select(s => s.X).Distinct().ToList();
                    if (seuls.Count == 1) b = seuls[0];
                }
                b ??= pairesContexte.Where(p => p.X == a ^ p.Y == a).Select(p => (long?)(p.X == a ? p.Y : p.X)).LastOrDefault();
                if (b is not { } autre || autre == a) return m.Value;

                var (bas, haut) = (Math.Min(a, autre), Math.Max(a, autre));
                // Le nombre placé : dans la phrase d'abord, sinon dans le contexte.
                var places = nombresPhrase.Where(n => n > bas && n < haut).ToList();
                if (places.Count == 0) places = nombres.Where(n => n > bas && n < haut).ToList();
                // Un seul nombre placé possible qui rend la phrase vraie (ou à égale distance) : rien ne bouge.
                if (places.Count == 0 || places.Any(n => Math.Abs(n - a) <= Math.Abs(n - autre))) return m.Value;

                if (m.Groups["b"].Success)
                {
                    var g = m.Groups;
                    return m.Value[..(g["a"].Index - m.Index)] + g["b"].Value
                        + m.Value[(g["a"].Index - m.Index + g["a"].Length)..(g["b"].Index - m.Index)] + g["a"].Value
                        + m.Value[(g["b"].Index - m.Index + g["b"].Length)..];
                }
                if (m.Groups["incise"].Success && m.Groups["incise"].Value.TrimStart().StartsWith(',')) return string.Empty;
                var ga = m.Groups["a"];
                return m.Value[..(ga.Index - m.Index)] + autre.ToString(CultureInfo.InvariantCulture) + m.Value[(ga.Index - m.Index + ga.Length)..];
            });
        }

        /// <summary>
        /// Quand l'élève affirme « N est plus près de A que de B » (N strictement entre A et B), le verdict calculé ; null sinon.
        /// </summary>
        public static string? Fait(string? messageDeLEleve, string contexte = "")
        {
            if (AffirmationDeLEleve(messageDeLEleve, contexte) is not var (n, a, b)) return null;
            long da = Math.Abs(n - a), db = Math.Abs(n - b);
            var plusProche = da < db ? a : db < da ? b : (long?)null;
            var verdict = plusProche is null
                ? $"{n} est exactement au milieu : à {da} de {a} et à {db} de {b}."
                : $"{n} est à {da} de {a} et à {db} de {b} : {n} est plus proche de {plusProche}. L'élève a {(plusProche == a ? "RAISON" : "TORT")}.";
            return $"\n\n[Vérifié par l'application (distances calculées) : {verdict} Si tu as dit le contraire avant, reconnais "
                + "ton erreur simplement. Ne dis rien de faux sur ces distances.]";
        }

        /// <summary>
        /// KO #77 lot 13 : l'affirmation de l'élève « N est plus près de A [que de B] » (N strictement entre A et B), ou null.
        /// Sans « que de B », l'autre borne vient d'une paire « entre A et B » / « avant … après » du message, sinon du
        /// <paramref name="contexte"/> (dernier message du prof) ; une seule borne possible, sinon null.
        /// </summary>
        public static (long N, long A, long B)? AffirmationDeLEleve(string? message, string contexte = "")
        {
            if (string.IsNullOrWhiteSpace(message)) return null;
            // KO #77 lot 16 (CAUSE PROFONDE) : en production, `message` est le déclencheur du builder = la parole de l'élève
            // SUIVIE des faits du tour (« \n\n[… »). Or `RegleDesReponsesFausses` (« [QUAND TU LUI DIS QUE C'EST FAUX… »)
            // part à CHAQUE tour hors contrôle : `Rapporte()` y trouvait « c'est faux » → null, donc ni fait ni garde,
            // jamais. On ne lit que la parole de l'élève.
            message = ParoleDeLEleve(message);
            // CORRIGER d'Ismail (lot 13 v2, point 2) : l'élève qui CONTESTE ou RAPPORTE (« tu as dit que… », « pourquoi tu
            // dis que… », « c'est faux », « tu t'es trompée ») n'affirme rien : null (ni fait ni garde).
            if (Rapporte().IsMatch(Normaliser(message))) return null;
            var m = AffirmationComplete().Match(message);
            if (m.Success)
            {
                if (Conteste(message, m) || Inexact(message, m.Groups["n"], m.Groups["a"], m.Groups["b"])) return null;
                long n = Valeur(m.Groups["n"].Value), a = Valeur(m.Groups["a"].Value), b = Valeur(m.Groups["b"].Value);
                return n > Math.Min(a, b) && n < Math.Max(a, b) ? (n, a, b) : null;
            }
            foreach (Match s in AffirmationSimple().Matches(message))
            {
                if (Conteste(message, s) || Inexact(message, s.Groups["n"], s.Groups["a"])) return null;
                long n = Valeur(s.Groups["n"].Value), a = Valeur(s.Groups["a"].Value);
                foreach (var source in new[] { message, contexte })
                {
                    var bornes = PairesDe(source).Where(p => p.X == a ^ p.Y == a).Select(p => p.X == a ? p.Y : p.X)
                        .Where(b => n > Math.Min(a, b) && n < Math.Max(a, b)).Distinct().ToList();
                    if (bornes.Count == 1) return (n, a, bornes[0]);
                    if (bornes.Count > 1) break;
                }
            }
            return null;
        }

        /// <summary>
        /// KO #77 lot 16 : la parole de l'élève seule, sans les faits que le builder ajoute derrière (le premier bloc
        /// « [ » en début de ligne : « \n\n[RÈGLE…] », « \n[TABLEAU…] »). Un message sans fait est rendu tel quel.
        /// </summary>
        public static string ParoleDeLEleve(string message)
        {
            var debut = DebutDesFaits().Match(message);
            return debut.Success ? message[..debut.Index] : message;
        }

        [GeneratedRegex(@"(?:\r?\n[ \t]*)+\[")]
        private static partial Regex DebutDesFaits();

        // CORRIGER d'Ismail (lot 13 v2, point 2) : négation AVANT l'affirmation, dans la même proposition (« Ce n'est pas
        // vrai que 700… », « Je crois pas que 700… »). « Non, 700 est… » et « …, non ? » restent des affirmations.
        private static bool Conteste(string message, Match m)
        {
            var avant = message[..m.Index];
            var coupure = avant.LastIndexOfAny(['.', '!', '?', '\n', ',', ';', ':', '—', '–', '(']);
            return Nie().IsMatch(Normaliser(avant[(coupure + 1)..]));
        }

        // CORRIGER d'Ismail (lot 13 v2, point 1) : un nombre de l'affirmation qui fait partie d'un décimal (« 2,5 »,
        // « 7.5 », sans espace : « 700, plus près » reste lu) ou qui porte un signe (« -6 », « −6 », « moins 6 ») : on ne
        // lit rien plutôt que de compter sur un nombre tronqué.
        private static bool Inexact(string message, params Group[] nombres) => nombres.Any(g =>
        {
            int i = g.Index, j = g.Index + g.Length;
            return (i >= 2 && message[i - 1] is ',' or '.' && char.IsDigit(message[i - 2]))
                || (j + 1 < message.Length && message[j] is ',' or '.' && char.IsDigit(message[j + 1]))
                || SigneAvant().IsMatch(message[..i]);
        });

        [GeneratedRegex(@"(?:[-−]\s?|(?<!\p{L})moins\s+)$", RegexOptions.IgnoreCase)]
        private static partial Regex SigneAvant();

        /// <summary>
        /// GARANTIE DU CODE — KO retest #77 lot 13 (Adam, 30/11/2026, CE1, Nora). L'élève affirme le FAUX : « Mais 700 est
        /// plus près de 1000 que de 500, non ? ». Le fait calculé partait (« L'élève a TORT ») et Nora a répondu « Tu as
        /// raison, Adam, et bravo d'avoir tenu bon ! … Tu avais tout à fait raison ! » (conclusion juste, approbation
        /// fausse). Le filtre <see cref="Filtre"/> ne corrige que les phrases « plus proche de A », jamais l'approbation, et
        /// une liste de tournures d'approbation ne tiendrait pas. Ici le code SAIT que l'affirmation de l'élève est fausse :
        /// la réponse du modèle est retenue et remplacée par le comptage du code (seuls les blocs de clôture sont gardés).
        /// </summary>
        public sealed partial class Garde(long n, long a, long b)
        {
            private readonly StringBuilder _tampon = new();

            /// <summary>Le message du code (toujours posé à <see cref="Terminer"/>).</summary>
            public string? Remplacement { get; private set; }

            /// <summary>Vrai si la réponse du modèle approuvait l'élève (journal seulement).</summary>
            public bool ModeleApprouvait { get; private set; }

            /// <summary>Le garde du tour : allumé seulement si l'élève affirme une proximité FAUSSE (ou à égale distance).</summary>
            public static Garde? Depuis(string? messageEleve, string contexte = "")
            {
                if (AffirmationDeLEleve(messageEleve, contexte) is not var (n, a, b)) return null;
                return Math.Abs(n - a) < Math.Abs(n - b) ? null : new Garde(n, a, b);
            }

            public string Passer(string? fragment)
            {
                if (!string.IsNullOrEmpty(fragment)) _tampon.Append(fragment);
                return string.Empty;
            }

            public string Terminer()
            {
                var texte = _tampon.ToString();
                _tampon.Clear();
                ModeleApprouvait = Approuve().IsMatch(texte);
                Remplacement = MessageDuCode(n, a, b);
                var cloture = string.Concat(Cloture().Matches(texte).Select(c => "\n\n" + c.Value.Trim()));
                return Remplacement + cloture;
            }

            /// <summary>Le comptage dit par le code (aucune approbation, conclusion calculée).</summary>
            public static string MessageDuCode(long n, long a, long b)
            {
                string T(long x) => x.ToString(CultureInfo.InvariantCulture);
                var (bas, haut) = (Math.Min(a, b), Math.Max(a, b));
                var compte = $"Vérifions en comptant. De {T(bas)} à {T(n)}, il y a {T(n - bas)}. De {T(n)} à {T(haut)}, il y a {T(haut - n)}.";
                if (n - bas == haut - n)
                    return $"{compte} C'est pareil : {T(n)} est pile au milieu entre {T(bas)} et {T(haut)}, il n'est pas plus près de {T(a)}. Tu peux me le redire avec tes mots ?";
                var (proche, loin) = n - bas < haut - n ? (bas, haut) : (haut, bas);
                var (petit, grand) = (Math.Min(n - bas, haut - n), Math.Max(n - bas, haut - n));
                return $"{compte} {T(petit)}, c'est moins que {T(grand)} : {T(n)} est plus près de {T(proche)} que de {T(loin)}. Tu peux me le redire avec tes mots ?";
            }

            [GeneratedRegex(@"\[(?<b>RAPPORT|FICHE)\b[^\]]*\][\s\S]*?\[/\k<b>\]|\[FIN_SEANCE\]")]
            private static partial Regex Cloture();

            [GeneratedRegex(@"(?<!\p{L})(?:tu as raison|tu avais raison|raison|bravo|exactement|bien vu|c'est (?:ça|juste|vrai)|oui)(?!\p{L})", RegexOptions.IgnoreCase)]
            private static partial Regex Approuve();
        }

        /// <summary>
        /// Le filtre du flux : retient la phrase en cours (jusqu'à « . ! ? » suivi d'un blanc, ou un saut de ligne), puis la
        /// rend corrigée par <see cref="Corriger"/>. Même texte que <see cref="Corriger"/> phrase par phrase, quelle que soit
        /// la découpe.
        /// </summary>
        public sealed class Filtre(string contexte)
        {
            private readonly StringBuilder _attente = new();
            private readonly StringBuilder _deja = new();

            public int Corrigees { get; private set; }

            public string Passer(string? fragment)
            {
                if (string.IsNullOrEmpty(fragment)) return string.Empty;
                _attente.Append(fragment);
                var texte = _attente.ToString();
                var fin = DerniereFin(texte);
                if (fin < 0) return string.Empty;
                _attente.Remove(0, fin);
                return Rendre(texte[..fin]);
            }

            public string Terminer()
            {
                var reste = _attente.ToString();
                _attente.Clear();
                return reste.Length == 0 ? string.Empty : Rendre(reste);
            }

            private string Rendre(string morceau)
            {
                var sortie = new StringBuilder();
                foreach (var phrase in Phrases(morceau))
                {
                    var corrigee = Corriger(phrase, contexte + "\n" + _deja);
                    if (corrigee != phrase) Corrigees++;
                    sortie.Append(corrigee);
                    _deja.Append(corrigee);
                }
                return sortie.ToString();
            }

            /// <summary>Indice juste après la dernière fin de phrase complète (blanc qui suit compris), ou -1.</summary>
            private static int DerniereFin(string texte)
            {
                for (var i = texte.Length - 1; i >= 0; i--)
                {
                    if (texte[i] == '\n') return i + 1;
                    if (texte[i] is '.' or '!' or '?' or '…' && i + 1 < texte.Length && char.IsWhiteSpace(texte[i + 1])) return i + 1;
                }
                return -1;
            }

            /// <summary>Découpe en phrases (chaque phrase garde sa ponctuation ; les blancs vont avec la phrase suivante).</summary>
            private static IEnumerable<string> Phrases(string texte)
            {
                var debut = 0;
                for (var i = 0; i < texte.Length; i++)
                {
                    var finDePhrase = texte[i] == '\n'
                        || (texte[i] is '.' or '!' or '?' or '…' && (i + 1 == texte.Length || char.IsWhiteSpace(texte[i + 1])));
                    if (!finDePhrase) continue;
                    yield return texte[debut..(i + 1)];
                    debut = i + 1;
                }
                if (debut < texte.Length) yield return texte[debut..];
            }
        }
    }
}
