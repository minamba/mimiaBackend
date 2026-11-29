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
                + (e.Dicte.Length == 0 ? " (mot en trop)" : string.Empty));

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
                    lignes.Add($"« {mot} » : mal écrit (« {Nu(motsCopie[op.B].Texte)} »)");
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
