using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>Un écart numéroté, tel que le tableau le montre à l'élève.</summary>
    /// <param name="Numero">Le badge : 1, 2, 3… dans l'ordre du texte.</param>
    /// <param name="Dicte">Ce qui était dicté à cet endroit — vide pour un mot en trop.</param>
    /// <param name="Copie">Ce que l'élève a écrit — vide pour un mot oublié.</param>
    public record EcartDictee(int Numero, string Dicte, string Copie);

    /// <summary>
    /// LES ÉCARTS NUMÉROTÉS DU TABLEAU, RECALCULÉS CÔTÉ SERVEUR — Camara, le
    /// 03/10/2026, en correction de dictée d'anglais.
    ///
    /// Le tableau numérote les erreurs (①, ②, ③…) et le professeur ne voyait
    /// pas ces numéros : il recomptait de tête, par « lignes ». Il a annoncé
    /// trois erreurs sur la première ligne, s'est dédit deux fois, a inventé un
    /// mot — « end qui manque dans weekend », dans un texte sans « weekend » —,
    /// puis, l'élève ayant vu « trois fautes » sur la phrase suivante (③ ④ ⑤),
    /// est revenu à la première. Il ne peut pas parler des numéros qu'on ne lui
    /// donne pas.
    ///
    /// UNE SEULE RÈGLE, ÉCRITE DEUX FOIS — ET À LA LETTRE. C'est la copie fidèle
    /// de `src/lib/storage/diffDictee.js` (`cleMot`, `decouper`, `aligner`,
    /// `numeroter`) : mêmes coûts, même ordre de remontée, mêmes égalités. Un
    /// calcul « équivalent » donnerait un n° 4 au professeur pendant que
    /// l'élève voit un n° 5 — pire que pas de numéro du tout. SI L'UN CHANGE,
    /// L'AUTRE DOIT SUIVRE ; les cas de `ecartsDicteeServeur.test.js` fixent
    /// la sortie attendue des deux côtés.
    ///
    /// Seule la partie qui NUMÉROTE est portée : surligner, relier et poser
    /// les badges sont de l'affichage.
    /// </summary>
    public static partial class EcartsDictee
    {
        /// <summary>
        /// Chinois et japonais : pas d'espaces entre les mots — chaque caractère
        /// est une unité. Mêmes plages que `MORCEAUX` côté front.
        /// </summary>
        [GeneratedRegex(
            @"(\s+)|([぀-ヿ㐀-䶿一-鿿豈-﫿])"
            + @"|([^\s぀-ヿ㐀-䶿一-鿿豈-﫿]+)")]
        private static partial Regex Morceaux();

        [GeneratedRegex(@"^[^\p{L}\p{N}]+|[^\p{L}\p{N}]+$")]
        private static partial Regex BordsNonLettres();

        /// <summary>Un message qui commence comme une question : ce n'est pas une réécriture (contrôle d'Omar, #83).</summary>
        [GeneratedRegex(@"^\W*(c['’]?est[- ](quoi|le|la)|qu['’]?est[- ]ce|est[- ]ce|comment|pourquoi|combien|ou\s+est|où\s+est)\b",
            RegexOptions.IgnoreCase)]
        private static partial Regex DebutInterrogatif();

        private const double CoutRemplacementLointain = 2.5;

        /// <summary>La forme d'un mot qu'on compare : ni casse, ni ponctuation autour.</summary>
        public static string CleMot(string? mot)
        {
            var cle = (mot ?? string.Empty)
                .Normalize(NormalizationForm.FormC)
                .ToLowerInvariant()
                .Replace('’', '\'').Replace('‘', '\'').Replace('`', '\'').Replace('´', '\'')
                .Replace("œ", "oe")
                .Replace("æ", "ae");

            return BordsNonLettres().Replace(cle, string.Empty);
        }

        /// <summary>Les mots d'un texte, dans l'ordre : leur forme écrite et leur clé.</summary>
        private static List<(string Texte, string Cle)> Mots(string? texte)
        {
            var mots = new List<(string, string)>();

            foreach (Match trouve in Morceaux().Matches((texte ?? string.Empty).Normalize(NormalizationForm.FormC)))
            {
                if (trouve.Groups[1].Success) continue;

                var cle = CleMot(trouve.Value);
                if (cle.Length > 0) mots.Add((trouve.Value, cle));
            }

            return mots;
        }

        /// <summary>Distance d'édition entre deux mots, en unités UTF-16 comme en JavaScript.</summary>
        private static int Distance(string a, string b)
        {
            var ligne = new int[b.Length + 1];
            for (var j = 0; j <= b.Length; j++) ligne[j] = j;

            for (var i = 1; i <= a.Length; i++)
            {
                var diagonale = ligne[0];
                ligne[0] = i;

                for (var j = 1; j <= b.Length; j++)
                {
                    var dessus = ligne[j];
                    ligne[j] = Math.Min(
                        Math.Min(ligne[j] + 1, ligne[j - 1] + 1),
                        diagonale + (a[i - 1] == b[j - 1] ? 0 : 1));
                    diagonale = dessus;
                }
            }

            return ligne[b.Length];
        }

        private static bool Proches(string a, string b) =>
            Distance(a, b) <= Math.Max(1, Math.Max(a.Length, b.Length) / 2);

        private enum TypeOp { Egal, Faute, Oubli, Ajout }

        private sealed class Operation
        {
            public TypeOp Type { get; init; }
            public int A { get; init; } = -1;
            public int B { get; init; } = -1;
            public int Erreur { get; set; }
        }

        private static List<Operation> Aligner(IReadOnlyList<string> a, IReadOnlyList<string> b)
        {
            var n = a.Count;
            var m = b.Count;

            double Remplacement(int i, int j) =>
                a[i] == b[j] ? 0 : (Proches(a[i], b[j]) ? 1 : CoutRemplacementLointain);

            var cout = new double[n + 1, m + 1];
            for (var i = 0; i <= n; i++) cout[i, 0] = i;
            for (var j = 0; j <= m; j++) cout[0, j] = j;

            for (var i = 1; i <= n; i++)
            {
                for (var j = 1; j <= m; j++)
                {
                    cout[i, j] = Math.Min(
                        cout[i - 1, j - 1] + Remplacement(i - 1, j - 1),
                        Math.Min(cout[i - 1, j] + 1, cout[i, j - 1] + 1));
                }
            }

            var operations = new List<Operation>();
            var x = n;
            var y = m;

            while (x > 0 || y > 0)
            {
                if (x > 0 && y > 0)
                {
                    var prix = Remplacement(x - 1, y - 1);

                    // L'égalité stricte, comme en JavaScript : les coûts sont des
                    // sommes de 0, 1 et 2,5, exactes en virgule flottante.
                    if (prix < CoutRemplacementLointain && cout[x, y] == cout[x - 1, y - 1] + prix)
                    {
                        operations.Add(new Operation { Type = prix == 0 ? TypeOp.Egal : TypeOp.Faute, A = x - 1, B = y - 1 });
                        x--;
                        y--;
                        continue;
                    }
                }

                if (x > 0 && cout[x, y] == cout[x - 1, y] + 1)
                {
                    operations.Add(new Operation { Type = TypeOp.Oubli, A = x - 1 });
                    x--;
                    continue;
                }

                operations.Add(new Operation { Type = TypeOp.Ajout, B = y - 1 });
                y--;
            }

            operations.Reverse();
            return operations;
        }

        private static void Numeroter(List<Operation> operations)
        {
            var numero = 0;
            (int Numero, bool Faute, int Trous)? region = null;

            foreach (var op in operations)
            {
                if (op.Type == TypeOp.Egal)
                {
                    region = null;
                    continue;
                }

                var rejoint = region is { } r && (op.Type == TypeOp.Faute
                    ? !r.Faute && r.Trous <= 1
                    : (r.Faute ? r.Trous == 0 : true));

                if (!rejoint)
                {
                    numero++;
                    region = (numero, false, 0);
                }

                var courante = region!.Value;
                region = op.Type == TypeOp.Faute
                    ? (courante.Numero, true, courante.Trous)
                    : (courante.Numero, courante.Faute, courante.Trous + 1);

                op.Erreur = courante.Numero;
            }
        }

        /// <summary>
        /// Les écarts numérotés, ou null quand la copie ne ressemble pas assez au
        /// texte pour que le tableau les numérote — même seuil que le front :
        /// au moins 30 % des mots dictés retrouvés.
        /// </summary>
        public static IReadOnlyList<EcartDictee>? Calculer(string? dicte, string? copie)
        {
            var motsDicte = Mots(dicte);
            var motsCopie = Mots(copie);

            if (motsDicte.Count == 0 || motsCopie.Count == 0) return null;

            var operations = Aligner(
                motsDicte.Select(m => m.Cle).ToList(),
                motsCopie.Select(m => m.Cle).ToList());

            var communs = operations.Count(op => op.Type == TypeOp.Egal);
            if (communs < Math.Max(1, motsDicte.Count * 0.3)) return null;

            Numeroter(operations);

            return operations
                .Where(op => op.Erreur > 0)
                .GroupBy(op => op.Erreur)
                .OrderBy(g => g.Key)
                .Select(g => new EcartDictee(
                    g.Key,
                    string.Join(' ', g.Where(op => op.A >= 0).Select(op => motsDicte[op.A].Texte)),
                    string.Join(' ', g.Where(op => op.B >= 0).Select(op => motsCopie[op.B].Texte))))
                .ToList();
        }

        /// <summary>
        /// Les mots dictés et ce qu'il a écrit à leur place, un mot contre un mot,
        /// quand ils se ressemblent assez pour être le même mot mal écrit — SANS le
        /// seuil des 30 % : une dictée de mots d'un CP peut être fausse partout.
        /// Ne numérote rien et ne sert pas au tableau ; voir <see cref="LettresMuettes"/>.
        /// </summary>
        internal static IReadOnlyList<(string Dicte, string Copie)> MotsMalEcrits(string? dicte, string? copie)
        {
            var motsDicte = Mots(dicte);
            var motsCopie = Mots(copie);
            if (motsDicte.Count == 0 || motsCopie.Count == 0) return [];

            return Aligner(motsDicte.Select(m => m.Cle).ToList(), motsCopie.Select(m => m.Cle).ToList())
                .Where(op => op.Type == TypeOp.Faute)
                .Select(op => (motsDicte[op.A].Cle, motsCopie[op.B].Cle))
                .ToList();
        }

        /// <summary>
        /// Le fait joint à chaque tour pendant la correction : la liste que
        /// l'élève a sous les yeux, et la façon d'en parler.
        /// </summary>
        public static string? Marqueur(string? dicte, string? copie)
        {
            var ecarts = Calculer(dicte, copie);
            if (ecarts is null || ecarts.Count == 0) return null;

            var lignes = ecarts.Select(e =>
                $"n°{e.Numero} — dictée {(e.Dicte.Length > 0 ? $"« {e.Dicte} »" : ": rien")}"
                + $" / sa copie {(e.Copie.Length > 0 ? $"« {e.Copie} »" : ": rien (mot oublié)")}"
                + (e.Dicte.Length == 0 ? " (mot en trop)" : string.Empty)
                + ((LettresManquantes(e) ?? LettreAChanger(e)) is { } manque ? $" ({manque})" : string.Empty));

            return "[LES ÉCARTS NUMÉROTÉS AU TABLEAU — exactement ce que l'élève voit, "
                + "calculé par l'application :\n"
                + string.Join("\n", lignes) + "\n"
                + $"Il y en a {ecarts.Count}, pas un de plus : ne recompte jamais. Désigne-les par "
                + "leur NUMÉRO (« l'erreur n°3 »), jamais par « la première ligne » ou « la "
                + "deuxième ligne » : le tableau revient à la ligne où il veut, et l'élève ne voit "
                + "pas les mêmes lignes que toi. La ponctuation et les majuscules ne sont pas "
                + "numérotées. L'élève parle à voix haute et un mot étranger peut arriver déformé "
                + "(« end » pour « and ») : rapporte ce qu'il dit à cette liste, et n'invente "
                + "jamais un mot qui n'est pas dans les deux textes.]";
        }

        /// <summary>
        /// LA LETTRE QUI MANQUE, DITE PAR LE CODE — signalement #107 (Adam, CE1, 30/11/2026) : « rue » / « ru » puis
        /// « nez » / « ne » ; le professeur a dit « il manque la lettre « e » dans « ne », pour écrire « nez » » (il
        /// avait recopié la lettre de l'erreur précédente). Un seul mot de chaque côté, et seulement les cas sûrs : la
        /// copie est le début du mot dicté (lettres de la fin), ou le mot dicté moins UNE lettre. Sinon null.
        /// </summary>
        internal static string? LettresManquantes(EcartDictee e)
        {
            var d = CleMot(e.Dicte);
            var c = CleMot(e.Copie);
            if (c.Length == 0 || d.Length <= c.Length || d.Contains(' ') || c.Contains(' ')) return null;

            if (d.StartsWith(c, StringComparison.Ordinal))
            {
                var fin = d[c.Length..];
                return fin.Length == 1
                    ? $"il manque la lettre « {fin} » à la fin"
                    : $"il manque les lettres « {fin} » à la fin";
            }

            if (d.Length != c.Length + 1) return null;

            for (var i = 0; i < d.Length; i++)
            {
                if (string.Concat(d.AsSpan(0, i), d.AsSpan(i + 1)) == c)
                    return $"il manque la lettre « {d[i]} »";
            }

            return null;
        }

        /// <summary>
        /// LA LETTRE À CHANGER, DITE PAR LE CODE — commentaire 88 du #107 (Adam, CP, 30/11/2026) : dictée « loup. dix.
        /// feu. sac. nid. », copie « lou dis / feu / sak ni ». Le fait disait « il manque p » et « il manque d », rien
        /// pour « dis » et « sak » : le professeur a étendu à tous « il manque une lettre à la fin, qui ne se dit
        /// jamais » (faux : rien ne manque, et le c de « sac » se prononce). Un seul mot de chaque côté, même longueur,
        /// UNE seule lettre différente (hors simple accent : « ete » / « été » reste muet). Sinon null.
        /// </summary>
        internal static string? LettreAChanger(EcartDictee e)
        {
            var d = CleMot(e.Dicte);
            var c = CleMot(e.Copie);
            if (c.Length == 0 || d.Length != c.Length || d.Contains(' ') || c.Contains(' ')) return null;

            var diff = Enumerable.Range(0, d.Length).Where(i => d[i] != c[i]).ToList();
            if (diff.Count != 1) return null;
            var (lj, lc) = (d[diff[0]], c[diff[0]]);
            if (!char.IsLetter(lj) || !char.IsLetter(lc) || SansAccent(lj) == SansAccent(lc)) return null;

            return $"rien ne manque : il a écrit « {lc} » à la place de « {lj} »";

            static char SansAccent(char x) =>
                x.ToString().Normalize(NormalizationForm.FormD)[0];
        }

        // #112 : « il A corrigé », pas « tu m'aides à corriger » (message réel d'Adam : « On laisse la dictée. Je voudrais
        // écrire la suite d'une petite histoire sur un chat, je l'écris et tu m'aides à corriger. » → « chat » compté juste).
        [GeneratedRegex(@"\bcorrig(é|ée|és|ées)(?!\w)|\b(ai|deja|déjà)\s+(deja\s+|déjà\s+)?corrige(?!\w)", RegexOptions.IgnoreCase)]
        private static partial Regex ParleDeCorrection();

        /// <summary>
        /// LES ÉCARTS QU'IL A DÉJÀ CORRIGÉS, LUS SUR SES MESSAGES — signalement #107 (Adam, CE1, 30/11/2026) : dictée
        /// en attente « sac. pot. rue. nez. chat. », « rue » et « nez » réécrits juste à la séance d'avant ; la séance
        /// suivante repartait de « Erreur n°1 … « ru » », trois fois. Le professeur ne voit pas les séances passées.
        ///
        /// Un écart compte pour corrigé quand l'élève a écrit, après sa copie, un message COURT (au plus 3 mots, ou
        /// le nombre de mots de l'écart + 2) — ou qui parle de correction (« j'ai déjà corrigé rue ») — contenant le
        /// mot dicté tel quel, sans la forme fautive de sa copie, sans « ? » ni négation. Une phrase recopiée ou une
        /// question qui cite le mot ne compte pas. La copie rendue au clavier (marquée) non plus.
        /// </summary>
        public static IReadOnlyList<EcartDictee> DejaCorriges(string? dicte, string? copie, IEnumerable<string?>? messagesEleve)
        {
            var ecarts = Calculer(dicte, copie);
            if (ecarts is null || messagesEleve is null) return [];

            var messages = messagesEleve
                .Select(MessageCandidat)
                .Where(m => m is not null)
                .Select(m => m!.Value)
                .ToList();

            return ecarts
                .Where(e => e.Dicte.Length > 0 && messages.Any(m => Reecrit(e, m)))
                .ToList();
        }

        /// <summary>
        /// UNE RÉÉCRITURE COMPTE SI ELLE RÉPOND AU PROFESSEUR SUR CET ÉCART — signalement #112 (Adam, CE1, 30/11/2026) :
        /// dictée 7 « sac. pot. rue. nez. chat. » en attente, « chat » (n°3) jamais réécrit ; la reprise suivante a dit
        /// « « sac », « pot », « rue », « nez » et « chat » sont tous justes maintenant ». <see cref="DejaCorriges"/>
        /// prenait N'IMPORTE QUEL message court contenant « chat », de toutes les séances de la matière depuis la copie :
        /// une ligne d'une AUTRE dictée tapée au clavier, une réponse d'un autre exercice…
        ///
        /// Ici, sur le fil complet (professeur et élève, du plus ancien au plus récent) : un message de l'élève ne compte
        /// pour l'écart n°k que si le DERNIER message du professeur avant lui parlait de cet écart (il cite la forme
        /// fautive de la copie, ou « n°k » / « erreur k »), en plus des règles de <see cref="DejaCorriges"/>. Le fil
        /// s'arrête à la première nouvelle dictée (copie au clavier rendue après la nôtre, ou texte [DICTEE] dicté) ; les
        /// lignes tapées PENDANT une dictée au clavier ne comptent jamais.
        /// </summary>
        public static IReadOnlyList<EcartDictee> DejaCorrigesDansLeFil(
            string? dicte, string? copie, IEnumerable<(string? Role, string? Contenu)>? fil, int? dicteeId = null) =>
            CorrigesDansLeFil(dicte, copie, fil, stricte: false, dicteeId);

        /// <summary>
        /// LES ÉCARTS À RÉÉCRIRE, AVEC LA PLACE DE LEURS MOTS DANS LA DICTÉE — signalement #133 (Adam, CE1, 04/12/2026) :
        /// dictée 6 « chat. noir. grand. petit. lit. », copie « sak po » (aucun mot commun, donc pas de numéros au
        /// tableau). <see cref="Calculer"/> rendait null : aucun mot réécrit ne s'accumulait d'un tour à l'autre, le
        /// professeur redemandait « chat » validé au tour d'avant, et la reprise ne se fermait jamais (#117).
        /// Numérotés : exactement ceux du tableau. Sans numéros (copie trop loin du texte, #83) : un écart par mot dicté
        /// mal écrit ou absent de la copie, dans l'ordre du texte — numéro INTERNE, jamais montré à l'élève.
        /// Null si rien n'a été dicté.
        /// </summary>
        private static (IReadOnlyList<EcartDictee> Ecarts, Dictionary<int, List<int>> Places, bool Numerotes)?
            EcartsAReecrire(string? dicte, string? copie)
        {
            var motsDicte = Mots(dicte);
            if (motsDicte.Count == 0) return null;
            var motsCopie = Mots(copie);

            var operations = Aligner(motsDicte.Select(m => m.Cle).ToList(), motsCopie.Select(m => m.Cle).ToList());
            if (Calculer(dicte, copie) is { } numerotes)
            {
                Numeroter(operations);
                var places = operations.Where(op => op.Erreur > 0 && op.A >= 0).GroupBy(op => op.Erreur)
                    .ToDictionary(g => g.Key, g => g.Select(op => op.A).ToList());
                return (numerotes, places, true);
            }

            var ecarts = new List<EcartDictee>();
            var placesSansNumeros = new Dictionary<int, List<int>>();
            foreach (var op in operations.Where(op => op.Type is TypeOp.Faute or TypeOp.Oubli))
            {
                var numero = ecarts.Count + 1;
                ecarts.Add(new EcartDictee(numero, BordsNonLettres().Replace(motsDicte[op.A].Texte, string.Empty),
                    op.Type == TypeOp.Faute ? BordsNonLettres().Replace(motsCopie[op.B].Texte, string.Empty) : string.Empty));
                placesSansNumeros[numero] = [op.A];
            }
            return (ecarts, placesSansNumeros, false);
        }

        /// <summary>Les places des mots dictés que ce message écrit justes (alignement de <see cref="Reecriture"/>).</summary>
        private static HashSet<int> PlacesEcritesJustes(string? dicte, string? message) =>
            Aligner(Mots(dicte).Select(m => m.Cle).ToList(), Mots(message).Select(m => m.Cle).ToList())
                .Where(op => op.Type == TypeOp.Egal).Select(op => op.A).ToHashSet();

        private static bool ToutesJustes(Dictionary<int, List<int>> places, int numero, HashSet<int> justes) =>
            places.TryGetValue(numero, out var p) && p.Count > 0 && p.All(justes.Contains);

        /// <param name="stricte">#117 v2 (🟠 d'Omar) : lecture de la FERMETURE en base (<see cref="ToutCorrigeDansLeFil"/>).
        /// Un écart ne compte que si le dernier message du prof le CITE (son n°, ou sa forme fautive / son mot dicté entre
        /// guillemets) ; ou, si le prof cite un AUTRE écart de la dictée (« Parfait, « rue » est corrigé ! »), quand l'élève
        /// écrit le mot dicté SEUL (« nez »). Ni un simple mot du prof (« et », « à »), ni le seul « corrigé » ne suffisent.</param>
        /// <param name="dicteeId">#117 rouvert (Adam, 04/12/2026) : la dictée reprise par son numéro. Le fil part de sa copie
        /// (24/11) et passe par d'AUTRES dictées avant la reprise du jour : sans ce numéro, la lecture s'arrêtait à la première
        /// [DICTEE] et ne voyait jamais les réécritures du 04/12. Avec lui, le fil se lit par morceaux : une autre dictée
        /// ([DICTEE], copie au clavier, [DICTEE_AU_TABLEAU] d'un autre numéro) suspend la lecture, et
        /// [DICTEE_AU_TABLEAU]n de CETTE dictée la reprend. Sans numéro : inchangé (arrêt à la nouvelle dictée).</param>
        private static IReadOnlyList<EcartDictee> CorrigesDansLeFil(
            string? dicte, string? copie, IEnumerable<(string? Role, string? Contenu)>? fil, bool stricte,
            int? dicteeId = null)
        {
            if (EcartsAReecrire(dicte, copie) is not { } aReecrire || fil is null) return [];
            var ecarts = aReecrire.Ecarts;

            var corriges = new HashSet<int>();
            string? dernierProf = null;
            var profEnCours = false; // plusieurs bulles du prof de suite = un seul tour (#112 v2)
            var premier = true;
            var actif = true;        // #117 rouvert : faux pendant une AUTRE dictée (lecture par morceaux)

            foreach (var (role, contenu) in fil)
            {
                var texte = contenu ?? string.Empty;
                var estPremier = premier;
                premier = false;

                if (string.Equals(role, "assistant", StringComparison.OrdinalIgnoreCase))
                {
                    if (dicteeId is int id)
                    {
                        var reprises = LecteurDictee.AuTableau().Matches(texte)
                            .Select(r => int.TryParse(r.Groups["id"].Value, out var n) ? n : 0).ToList();
                        if (reprises.Contains(id))
                        {
                            actif = true;           // CETTE dictée revient au tableau : sa correction reprend ici
                            dernierProf = texte;
                            profEnCours = true;
                            continue;
                        }
                        if (reprises.Count > 0 || texte.Contains("[DICTEE]", StringComparison.OrdinalIgnoreCase))
                        {
                            actif = false;          // une autre dictée : ses réécritures ne parlent pas de la nôtre
                            dernierProf = null;
                            profEnCours = false;
                            continue;
                        }
                    }
                    else if (texte.Contains("[DICTEE]", StringComparison.OrdinalIgnoreCase)) break; // une nouvelle dictée commence

                    if (!actif) continue;
                    dernierProf = profEnCours ? dernierProf + "\n" + texte : texte;
                    profEnCours = true;
                    continue;
                }

                profEnCours = false;

                if (texte.Contains("[DICTÉE AU CLAVIER", StringComparison.OrdinalIgnoreCase))
                {
                    if (estPremier) continue; // NOTRE copie : le fil part d'elle (DateDeLaCopie)
                    if (dicteeId is null) break; // la copie d'une autre dictée : la suite parle d'elle
                    actif = false;
                    dernierProf = null;
                    continue;
                }

                if (!actif || dernierProf is null || MessageCandidat(texte) is not { } m) continue;

                // #133 : « noir grand petit lit » (plusieurs mots réécrits d'un coup, réponse à « Essaie d'écrire « noir » »)
                // compte aussi pour les tours SUIVANTS, avec l'alignement de Reecriture — comme au tour même (#121 v2).
                // Avant, seul un message court comptait, et le mot validé était redemandé au tour d'après.
                var justes = Reecriture(dicte, copie, texte) is null ? [] : PlacesEcritesJustes(dicte, texte);

                if (stricte)
                {
                    var citeLaDictee = ecarts.Any(x => CiteLEcart(dernierProf, x))
                        || AfficheOuCiteLaDictee(dernierProf, dicte, dicteeId);
                    foreach (var e in ecarts.Where(e => e.Dicte.Length > 0 && !corriges.Contains(e.Numero)))
                    {
                        if ((CiteLEcart(dernierProf, e) && Reecrit(e, m))
                            || (citeLaDictee && m.Cles.SequenceEqual(Mots(e.Dicte).Select(x => x.Cle)))
                            || (citeLaDictee && ToutesJustes(aReecrire.Places, e.Numero, justes)))
                            corriges.Add(e.Numero);
                    }
                    continue;
                }

                var prof = Mots(dernierProf).Select(x => x.Cle).ToList();
                var parleDeLaDictee = ParleDeCetteDictee(dernierProf, ecarts)
                    || AfficheOuCiteLaDictee(dernierProf, dicte, dicteeId);
                foreach (var e in ecarts.Where(e => e.Dicte.Length > 0 && !corriges.Contains(e.Numero)))
                {
                    var fautif = Mots(e.Copie).Select(x => x.Cle).ToList();
                    var parleDeLEcart = parleDeLaDictee || Contient(prof, fautif) || CiteLeNumero(dernierProf, e.Numero);
                    if ((parleDeLEcart && Reecrit(e, m))
                        || (parleDeLaDictee && ToutesJustes(aReecrire.Places, e.Numero, justes)))
                        corriges.Add(e.Numero);
                }
            }

            return ecarts.Where(e => corriges.Contains(e.Numero)).ToList();
        }

        /// <summary>
        /// #117 (Adam, CE1, 30/11/2026) : TOUTES les erreurs numérotées de la dictée sont réécrites justes dans le fil —
        /// même lecture que le rappel d'accueil (<see cref="DejaCorrigesDansLeFil"/>), donc la dictée ne doit plus être
        /// reprise. Faux sans écart numéroté, ou si un écart n'est pas réécrit (un mot en trop, sans mot dicté, ne se
        /// réécrit pas : il ne compte pas). v2 (🟠 d'Omar) : cette décision ÉCRIT en base, elle lit donc le fil en mode
        /// STRICT (voir <see cref="CorrigesDansLeFil"/>) ; le rappel d'accueil garde sa lecture.
        /// </summary>
        /// <remarks>#117 rouvert / #133 : aussi SANS numéros au tableau (un écart par mot dicté, <see cref="EcartsAReecrire"/>),
        /// et lu par morceaux depuis la reprise par numéro (<paramref name="dicteeId"/>).</remarks>
        public static bool ToutCorrigeDansLeFil(
            string? dicte, string? copie, IEnumerable<(string? Role, string? Contenu)>? fil, int? dicteeId = null)
        {
            var aReecrire = EcartsAReecrire(dicte, copie)?.Ecarts.Where(e => e.Dicte.Length > 0).Select(e => e.Numero).ToList();
            if (aReecrire is null || aReecrire.Count == 0 || fil is null) return false;

            var corriges = CorrigesDansLeFil(dicte, copie, fil, stricte: true, dicteeId).Select(e => e.Numero).ToHashSet();
            return aReecrire.All(corriges.Contains);
        }

        /// <summary>#117 v2 : le message du prof cite CET écart — « n°k » / « erreur k », ou sa forme fautive ou son mot dicté entre « ».</summary>
        private static bool CiteLEcart(string prof, EcartDictee e)
        {
            if (CiteLeNumero(prof, e.Numero)) return true;
            var fautif = CleMot(e.Copie);
            var juste = CleMot(e.Dicte);
            return EntreGuillemets().Matches(prof).Select(g => CleMot(g.Groups[1].Value))
                .Any(c => c.Length > 0 && (c == fautif || c == juste));
        }

        /// <summary>
        /// #133 (🟠 d'Ismail, dictée-PHRASE sans numéros) : le tour du prof porte sur CETTE dictée sans citer un écart mot à mot —
        /// (a) il l'affiche au tableau par son numéro ([DICTEE_AU_TABLEAU]n) ; ou (b) il cite entre « » une suite d'au moins
        /// 2 mots CONSÉCUTIFS de la dictée (« Réécris toute la phrase : « Le chat dort dans son panier » », « Maintenant
        /// « dans son panier » »). Une question sans citation (« Quel animal aboie ? ») ou un seul mot hors écart : faux.
        /// </summary>
        private static bool AfficheOuCiteLaDictee(string prof, string? dicte, int? dicteeId)
        {
            if (dicteeId is int id && LecteurDictee.AuTableau().Matches(prof)
                    .Any(r => int.TryParse(r.Groups["id"].Value, out var n) && n == id))
                return true;

            var dictee = Mots(dicte).Select(x => x.Cle).ToList();
            return GroupeEntreGuillemets().Matches(prof)
                .Select(g => Mots(g.Groups[1].Value).Select(x => x.Cle).ToList())
                .Any(g => g.Count >= 2 && Contient(dictee, g));
        }

        [GeneratedRegex(@"«\s*([^«»]{1,300}?)\s*»")]
        private static partial Regex GroupeEntreGuillemets();

        private static bool CiteLeNumero(string prof, int numero) =>
            Regex.IsMatch(prof, $@"(n°|n\s*°|numéro|numero|erreur)\s*{numero}(?!\d)", RegexOptions.IgnoreCase);

        [GeneratedRegex(@"«\s*([^«»]{1,40}?)\s*»")]
        private static partial Regex EntreGuillemets();

        /// <summary>
        /// LE PROF EST EN TRAIN DE CORRIGER CETTE DICTÉE — contrôle d'Ismail sur #112 (régression #107, fil réel f88) : « Parfait,
        /// « rue » est corrigé ! » puis l'élève tape « nez » : ce « nez » DOIT compter pour le n°2, même si le prof n'a pas encore
        /// nommé l'écart suivant. Vrai quand le prof cite entre guillemets un mot (juste ou fautif) d'un écart, nomme un n°k qui
        /// existe, ou constate une correction (« corrigé »). « Quel animal miaule ? », « Le contraire de « chien » ? » : faux.
        /// Les guillemets évitent qu'un mot court et courant de la copie (« ne ») suffise.
        /// </summary>
        private static bool ParleDeCetteDictee(string prof, IReadOnlyList<EcartDictee> ecarts)
        {
            if (ParleDeCorrection().IsMatch(prof)) return true;
            if (ecarts.Any(e => CiteLeNumero(prof, e.Numero))) return true;

            var mots = ecarts
                .SelectMany(e => new[] { e.Dicte, e.Copie })
                .Select(CleMot)
                .Where(c => c.Length > 0)
                .ToHashSet();

            return EntreGuillemets().Matches(prof).Any(g => mots.Contains(CleMot(g.Groups[1].Value)));
        }

        /// <summary>Le message, découpé, s'il peut être une réécriture : ni copie, ni ligne de dictée, ni question, ni négation.</summary>
        private static (string Texte, List<string> Cles)? MessageCandidat(string? m)
        {
            if (string.IsNullOrWhiteSpace(m)
                || m.Contains("[DICT", StringComparison.OrdinalIgnoreCase)
                || m.Contains("DICTÉE AU CLAVIER", StringComparison.OrdinalIgnoreCase)
                || m.Contains('?')
                || DebutInterrogatif().IsMatch(m)) return null;

            var cles = Mots(m).Select(x => x.Cle).ToList();
            if (cles.Contains("pas") || cles.Contains("jamais") || cles.Contains("sais")) return null;
            return (m, cles);
        }

        /// <summary>Le message réécrit juste le mot de l'écart : court (ou parle de correction), mot juste présent, forme fautive absente.</summary>
        private static bool Reecrit(EcartDictee e, (string Texte, List<string> Cles) m)
        {
            var juste = Mots(e.Dicte).Select(x => x.Cle).ToList();
            var fautif = Mots(e.Copie).Select(x => x.Cle).ToList();
            return (m.Cles.Count <= Math.Max(3, juste.Count + 2) || ParleDeCorrection().IsMatch(m.Texte))
                && Contient(m.Cles, juste)
                && !Contient(m.Cles, fautif);
        }

        private static bool Contient(List<string> mots, List<string> suite)
        {
            if (suite.Count == 0 || suite.Count > mots.Count) return false;
            for (var i = 0; i + suite.Count <= mots.Count; i++)
                if (mots.Skip(i).Take(suite.Count).SequenceEqual(suite)) return true;
            return false;
        }

        /// <summary>Le fait de <see cref="DejaCorriges"/>, ou null s'il n'a rien corrigé depuis sa copie.</summary>
        public static string? FaitDejaCorriges(string? dicte, string? copie, IEnumerable<string?>? messagesEleve) =>
            FaitDesCorriges(dicte, copie, DejaCorriges(dicte, copie, messagesEleve));

        /// <summary>Le fait de <see cref="DejaCorrigesDansLeFil"/> (#112), ou null.</summary>
        public static string? FaitDejaCorrigesDansLeFil(
            string? dicte, string? copie, IEnumerable<(string? Role, string? Contenu)>? fil, int? dicteeId = null) =>
            FaitDesCorriges(dicte, copie, DejaCorrigesDansLeFil(dicte, copie, fil, dicteeId));

        /// <summary>
        /// LES ÉCARTS QUE SON MESSAGE RÉÉCRIT JUSTES, SELON <see cref="Reecriture"/> — #121 v2 (🟠 d'Ismail) : la lecture
        /// tolérante du fil (#112) ne compte un mot que dans un message court ; « il dort dans son panier » ou la phrase
        /// entière réécrite juste n'y comptaient pas, et le fait « déjà corrigés » disait « Reprends au n°2 » alors que
        /// <see cref="Reecriture"/> disait « panier » bien écrit. Un écart compte quand TOUS ses mots dictés sont « bien
        /// écrits » dans l'alignement du message. Vide si le message n'est pas une réécriture (question, copie elle-même…).
        /// </summary>
        public static IReadOnlyList<EcartDictee> CorrigesParReecriture(string? dicte, string? copie, string? message)
        {
            // #133 : aussi sans numéros au tableau (un écart par mot dicté) — voir EcartsAReecrire.
            if (Reecriture(dicte, copie, message) is null || EcartsAReecrire(dicte, copie) is not { } aReecrire) return [];

            var justes = PlacesEcritesJustes(dicte, message);
            return aReecrire.Ecarts.Where(e => ToutesJustes(aReecrire.Places, e.Numero, justes)).ToList();
        }

        /// <summary>#121 v2 : les écarts corrigés au tour = ceux du fil, plus ceux que son message réécrit justes.</summary>
        public static IReadOnlyList<EcartDictee> CorrigesAuTour(string? dicte, string? copie,
            IEnumerable<(string? Role, string? Contenu)>? fil, string? message, int? dicteeId = null)
        {
            return DejaCorrigesDansLeFil(dicte, copie, fil, dicteeId)
                .Concat(CorrigesParReecriture(dicte, copie, message))
                .GroupBy(e => e.Numero).Select(g => g.First())
                .OrderBy(e => e.Numero).ToList();
        }

        /// <summary>Le fait « déjà corrigés » pour une liste donnée (<see cref="CorrigesAuTour"/>), ou null si elle est vide.</summary>
        public static string? FaitDesCorrigesAuTour(string? dicte, string? copie, IReadOnlyList<EcartDictee> corriges) =>
            FaitDesCorriges(dicte, copie, corriges);

        /// <summary>
        /// LA COPIE TELLE QU'ELLE EST MAINTENANT — signalement #121 (Adam, CE1, 30/11/2026) : dictée « dos. pot. nid. »,
        /// copie « do pot ni ». « dos » réécrit juste (n°1), puis « nid » (n°2) : les faits de lettres muettes, calculés
        /// sur le seul message « nid », disaient « « dos » : on ne trouve pas ce mot écrit juste ; ce mot n'est PAS
        /// juste », et le professeur a redemandé « dos ». Ici, la copie où chaque écart déjà corrigé porte le mot dicté
        /// (la forme fautive remplacée à sa 1re place ; un mot oublié, ajouté à la fin) : les autres mots restent ceux
        /// de la copie.
        /// </summary>
        public static string? CopieApresCorrections(string? copie, IEnumerable<EcartDictee>? corriges)
        {
            if (copie is null || corriges is null) return copie;
            var texte = copie;
            foreach (var e in corriges.Where(e => e.Dicte.Length > 0))
            {
                if (e.Copie.Trim().Length == 0) { texte += " " + e.Dicte; continue; }
                var forme = new Regex(@"(?<![\p{L}\p{N}'’])" + Regex.Escape(e.Copie.Trim()) + @"(?![\p{L}\p{N}])");
                var trouve = forme.Match(texte);
                texte = trouve.Success
                    ? texte[..trouve.Index] + e.Dicte + texte[(trouve.Index + trouve.Length)..]
                    : texte + " " + e.Dicte;
            }
            return texte;
        }

        private static string? FaitDesCorriges(string? dicte, string? copie, IReadOnlyList<EcartDictee> corriges)
        {
            if (corriges.Count == 0 || EcartsAReecrire(dicte, copie) is not { } aReecrire) return null;

            var restants = aReecrire.Ecarts
                .Where(e => corriges.All(c => c.Numero != e.Numero))
                .ToList();

            // #133 : sans numéros au tableau, on parle des MOTS (le numéro est interne, l'élève ne le voit pas).
            if (!aReecrire.Numerotes)
            {
                return "[MOTS DÉJÀ RÉÉCRITS JUSTES PAR L'ÉLÈVE depuis sa copie — calculé par l'application sur ses messages, "
                    + "y compris ses réponses précédentes, même s'il les a réécrits un par un : "
                    + string.Join(", ", corriges.Select(e => $"« {CleMot(e.Dicte)} »"))
                    + ". Ils sont ACQUIS : ne les lui redemande pas et ne dis jamais qu'ils restent à corriger. "
                    + (restants.Count > 0
                        ? $"Il reste à réécrire, et SEULEMENT ceux-là : {string.Join(", ", restants.Select(e => $"« {CleMot(e.Dicte)} »"))}. "
                            + $"Reprends par « {CleMot(restants[0].Dicte)} ».]"
                        : "Il n'en reste aucun : dis-lui que toute sa dictée est corrigée, sans lui faire réécrire ces mots.]");
            }

            var liste = string.Join(", ", corriges.Select(e => $"n°{e.Numero} (« {CleMot(e.Dicte)} »)"));

            return "[DÉJÀ CORRIGÉS PAR L'ÉLÈVE depuis sa copie — calculé par l'application sur ses messages, y compris "
                + $"ceux d'une séance précédente : {liste}. Ne les lui redemande pas et ne les présente plus comme des "
                + "erreurs à corriger. "
                + (restants.Count > 0
                    ? $"Reprends au n°{restants[0].Numero}, le premier qui reste "
                        + $"(il reste : {string.Join(", ", restants.Select(e => $"n°{e.Numero}"))}).]"
                    : "Il n'en reste aucun : dis-lui que toute sa dictée est corrigée, sans lui faire réécrire ces "
                        + "mots.]");
        }

        /// <summary>
        /// LA COPIE TROP LOIN DU TEXTE, COMPARÉE QUAND MÊME MOT À MOT — signalement #83 (Adam, CE1, 24/11/2026) :
        /// dictée « chat. noir. grand. petit. lit. », copie « au clavier / peti / li ». Aucun mot commun, donc pas de
        /// numéros (<see cref="Marqueur"/> rend null) : le professeur ne recevait que les lettres muettes de « peti »
        /// et « li », et a conclu « Tu as bien écrit chat, noir et grand, c'est tout bon ! ».
        /// Ce fait dit, dans l'ordre du texte, ce qui est bien écrit, mal écrit, absent ou en trop.
        /// Null quand les numéros existent (le fait <see cref="Marqueur"/> suffit) ou que rien n'a été dicté.
        /// </summary>
        public static string? BilanSansNumeros(string? dicte, string? copie)
        {
            var motsDicte = Mots(dicte);
            if (motsDicte.Count == 0 || Calculer(dicte, copie) is not null) return null;

            const string Regle = "Ne dis JAMAIS qu'un mot est bien écrit s'il n'est pas dans « Bien écrits » : "
                + "un mot absent de sa copie est un mot OUBLIÉ, pas un mot réussi.]";

            var motsCopie = Mots(copie);
            if (motsCopie.Count == 0)
            {
                return "[SA COPIE EST VIDE — calculé par l'application : aucun mot de la dictée n'est écrit. "
                    + "Bien écrits : aucun. " + Regle;
            }

            string Nu(string texte) => BordsNonLettres().Replace(texte, string.Empty);

            var operations = Aligner(
                motsDicte.Select(m => m.Cle).ToList(),
                motsCopie.Select(m => m.Cle).ToList());

            var lignes = new List<string>();
            var bienEcrits = new List<string>();
            var groupe = new List<string>();
            TypeOp? typeGroupe = null;

            void Fermer()
            {
                if (groupe.Count > 0)
                {
                    var mots = "« " + string.Join(" ", groupe) + " »";
                    lignes.Add(typeGroupe == TypeOp.Oubli
                        ? $"{mots} : absent de sa copie (oublié)"
                        : $"{mots} : dans sa copie, mais pas dans la dictée");
                }

                groupe.Clear();
                typeGroupe = null;
            }

            foreach (var op in operations)
            {
                if (op.Type is TypeOp.Oubli or TypeOp.Ajout)
                {
                    if (typeGroupe != op.Type) Fermer();
                    typeGroupe = op.Type;
                    groupe.Add(Nu(op.Type == TypeOp.Oubli ? motsDicte[op.A].Texte : motsCopie[op.B].Texte));
                    continue;
                }

                Fermer();
                var mot = Nu(motsDicte[op.A].Texte);
                if (op.Type == TypeOp.Egal)
                {
                    lignes.Add($"« {mot} » : bien écrit");
                    bienEcrits.Add($"« {mot} »");
                }
                else
                {
                    // Commentaire 88 du #107 (CP) : sans la lettre en cause, « dis » et « sak » passaient pour des
                    // lettres muettes oubliées, comme « lou » et « ni » à côté. Le code dit laquelle, quand c'est sûr.
                    var ecart = new EcartDictee(0, mot, Nu(motsCopie[op.B].Texte));
                    var precision = LettresManquantes(ecart) ?? LettreAChanger(ecart);
                    lignes.Add($"« {mot} » : mal écrit (« {Nu(motsCopie[op.B].Texte)} »"
                        + (precision is null ? string.Empty : $" — {precision}") + ")");
                }
            }

            Fermer();

            // Retest KO #83 (Adam, 29/11/2026) : « lou jarden » pour « loup. feuille. jardin. » — le bilan disait
            // « jardin : mal écrit », et le professeur n'a cité que « lou » et « feuille ». La liste à reprendre, en entier.
            var aReprendre = operations
                .Where(op => op.Type is TypeOp.Faute or TypeOp.Oubli)
                .Select(op => $"« {Nu(motsDicte[op.A].Texte)} »")
                .ToList();

            return "[SA COPIE COMPARÉE À LA DICTÉE, MOT À MOT — calculé par l'application ; le tableau ne numérote "
                + "rien, la copie est trop loin du texte :\n"
                + string.Join("\n", lignes) + "\n"
                + "Bien écrits : " + (bienEcrits.Count == 0 ? "aucun" : string.Join(", ", bienEcrits)) + ". "
                + (aReprendre.Count == 0 ? string.Empty
                    : $"À reprendre, TOUS ({aReprendre.Count}) : {string.Join(", ", aReprendre)} — quand tu fais le point "
                        + "ou lui demandes de réécrire, nomme chacun, aucun n'est oublié. ")
                + Regle;
        }

        /// <summary>
        /// SA RÉÉCRITURE PENDANT LA CORRECTION, JUGÉE MOT À MOT — retest KO #83 (Adam, 29/11/2026). Copie « lou jarden »,
        /// le professeur fait réécrire, l'enfant tape « loup feuille jarden » : le professeur ne recevait que les faits de
        /// la PREMIÈRE copie (« lou », le « p » muet) et a répondu « tu as bien corrigé jardin ; pour loup, il manque
        /// encore le p ». Ce fait compare le message qu'il vient d'envoyer aux mots dictés.
        /// Null si le message ne ressemble pas à une réécriture (moins de 60 % de ses mots sont des mots dictés, bien
        /// ou mal écrits ; ou un seul mot approché et aucun juste), s'il est la copie elle-même, ou si rien n'a été dicté.
        /// </summary>
        public static string? Reecriture(string? dicte, string? copie, string? message)
        {
            var motsDicte = Mots(dicte);
            var motsMessage = Mots(message);
            if (motsDicte.Count == 0 || motsMessage.Count == 0) return null;

            // Contrôle d'Omar (#83) : une QUESTION n'est pas une réécriture, même faite de mots dictés
            // (« c'est le mot lit ? », « le chat ? », « comment on écrit petit ? »).
            if (message!.Contains('?') || DebutInterrogatif().IsMatch(message)) return null;

            var clesMessage = motsMessage.Select(m => m.Cle).ToList();
            if (clesMessage.SequenceEqual(Mots(copie).Select(m => m.Cle))) return null;

            var operations = Aligner(motsDicte.Select(m => m.Cle).ToList(), clesMessage);
            var rapproches = operations.Count(op => op.Type is TypeOp.Egal or TypeOp.Faute);
            // Un seul mot approché ne suffit pas : « oui » ressemble à « loup » (2 lettres d'écart).
            var justes = operations.Count(op => op.Type == TypeOp.Egal);
            if (rapproches < motsMessage.Count * 0.6 || (justes == 0 && rapproches < 2)) return null;

            string Nu(string texte) => BordsNonLettres().Replace(texte, string.Empty);

            var lignes = new List<string>();
            var bien = new List<string>();
            var mal = new List<string>();

            foreach (var op in operations)
            {
                switch (op.Type)
                {
                    case TypeOp.Egal:
                        lignes.Add($"« {Nu(motsDicte[op.A].Texte)} » : bien écrit");
                        bien.Add($"« {Nu(motsDicte[op.A].Texte)} »");
                        break;
                    case TypeOp.Faute:
                        lignes.Add($"« {Nu(motsDicte[op.A].Texte)} » : TOUJOURS MAL ÉCRIT (« {Nu(motsMessage[op.B].Texte)} »)");
                        mal.Add($"« {Nu(motsDicte[op.A].Texte)} »");
                        break;
                    case TypeOp.Ajout:
                        lignes.Add($"« {Nu(motsMessage[op.B].Texte)} » : pas dans la dictée");
                        break;
                }
            }

            return "[SA RÉÉCRITURE, COMPARÉE À LA DICTÉE — calculé par l'application sur le message qu'il vient "
                + "d'envoyer (le tableau montre toujours sa PREMIÈRE copie, qui ne compte plus pour ces mots) :\n"
                + string.Join("\n", lignes) + "\n"
                + "Bien écrits maintenant : " + (bien.Count == 0 ? "aucun" : string.Join(", ", bien)) + ". "
                + "Encore faux : " + (mal.Count == 0 ? "aucun" : string.Join(", ", mal)) + ". "
                + "Juge sa réécriture avec cette liste SEULEMENT : ne dis jamais qu'un mot « bien écrit » est faux ou qu'il "
                + "lui manque une lettre, ni qu'un mot « encore faux » est corrigé.]";
        }
    }
}
