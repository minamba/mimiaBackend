using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// #100 KO lot 10 (décision de Min's 10h05, solution A) : « jamais faux sans faute certaine ». Au banc, le professeur
    /// a déclaré fausse la phrase JUSTE d'Adam : « Mais il manque un petit mot : on dit « hablo un poco de español » ».
    /// Garantie par le code (comme #77/#72) : quand le fait <see cref="LangueEtrangereAuTour.JugerLAutrePhraseDAbord"/>
    /// est parti AVEC le repère <see cref="LangueEtrangereAuTour.AucuneFauteVue"/> (le code n'y voit aucune faute), toute
    /// phrase de la réponse, AVANT le tableau, qui affirme une faute (« il manque », « on dit »…) en citant une
    /// « correction » qui n'est que sa phrase plus ou moins un mot FACULTATIF CONNU (« de » entre « poco » et une langue,
    /// « el » entre « hablar » et une langue, pronom sujet en tête) est remplacée par le verdict « c'est juste ».
    /// Volontairement étroit : un mot ajouté qui corrige une vraie faute (« Me gusta el fútbol ») n'est jamais touché ;
    /// pour le reste, c'est le fait (consigne) qui protège.
    /// </summary>
    public sealed partial class AutrePhraseJusteGarde
    {
        private readonly string _phrase;
        private readonly List<string> _mots;
        private readonly StringBuilder _attente = new();
        private readonly StringBuilder _deja = new();
        private bool _fini;

        /// <summary>Nombre de phrases remplacées par le code dans ce flux.</summary>
        public int Corrigees { get; private set; }

        private AutrePhraseJusteGarde(string phrase)
        {
            _phrase = phrase.Trim();
            _mots = Mots(_phrase);
        }

        /// <summary>La garde du tour, ou null si le fait « autre phrase sans faute vue » n'est pas dans le message envoyé.</summary>
        public static AutrePhraseJusteGarde? Depuis(string? messageEnvoye)
        {
            if (string.IsNullOrEmpty(messageEnvoye) || !messageEnvoye.Contains(LangueEtrangereAuTour.AucuneFauteVue)) return null;
            var m = FaitAutrePhrase().Match(messageEnvoye);
            return m.Success && Mots(m.Groups["p"].Value).Count >= 2 ? new AutrePhraseJusteGarde(m.Groups["p"].Value) : null;
        }

        public string Passer(string? fragment)
        {
            if (string.IsNullOrEmpty(fragment)) return string.Empty;
            if (_fini) return fragment;
            _attente.Append(fragment);
            var texte = _attente.ToString();

            // Le tableau = retour aux mots ✗ : la zone du verdict est finie, tout le reste part tel quel.
            var tableau = texte.IndexOf("[ARDOISE]", StringComparison.OrdinalIgnoreCase);
            if (tableau >= 0)
            {
                _fini = true;
                _attente.Clear();
                return Rendre(texte[..tableau]) + texte[tableau..];
            }

            var fin = Fins(texte).LastOrDefault(-1);
            if (fin < 0) return string.Empty;
            _attente.Remove(0, fin);
            return Rendre(texte[..fin]);
        }

        public string Terminer()
        {
            var reste = _attente.ToString();
            _attente.Clear();
            return reste.Length == 0 ? string.Empty : _fini ? reste : Rendre(reste);
        }

        private string Rendre(string morceau)
        {
            var sortie = new StringBuilder();
            var debut = 0;
            foreach (var fin in Fins(morceau).Append(morceau.Length).Distinct())
            {
                if (fin <= debut) continue;
                var phrase = morceau[debut..fin];
                debut = fin;
                var rendue = FauteInventee(phrase) ? Verdict(phrase) : phrase;
                if (rendue != phrase) Corrigees++;
                sortie.Append(rendue);
                _deja.Append(rendue);
            }
            return sortie.ToString();
        }

        private string Verdict(string phrase)
        {
            var blanc = phrase[..(phrase.Length - phrase.TrimStart().Length)];
            var finDeLigne = phrase[phrase.TrimEnd().Length..];
            var dejaCitee = Contient(Mots(_deja.ToString()), _mots.Take(Math.Min(3, _mots.Count)).ToList());
            var verdict = dejaCitee
                ? "Et ta phrase est juste, telle que tu l'as écrite !"
                : $"« {_phrase.TrimEnd('.', ' ')} » : c'est juste, telle que tu l'as écrite !";
            return blanc + verdict + finDeLigne;
        }

        /// <summary>La phrase affirme une faute en citant une « correction » = la phrase de l'élève ± un mot facultatif connu.</summary>
        internal bool FauteInventee(string phrase)
        {
            if (!Marqueur().IsMatch(phrase) || PasUneFaute().IsMatch(phrase)) return false;
            foreach (Match q in Citation().Matches(phrase))
            {
                var cite = Mots(q.Groups[1].Value.Replace("*", ""));
                if (VarianteFacultative(cite, _mots)) return true;
            }
            return false;
        }

        /// <summary>
        /// <paramref name="cite"/> (2 mots au moins) n'est pas un morceau de <paramref name="eleve"/>, mais le devient en lui
        /// retirant, ou en retirant à l'élève, UN mot facultatif connu.
        /// </summary>
        internal static bool VarianteFacultative(List<string> cite, List<string> eleve)
        {
            if (cite.Count < 2 || Contient(eleve, cite)) return false;
            for (var i = 0; i < cite.Count; i++)
                if (Facultatif(cite, i) && Contient(eleve, Sans(cite, i))) return true;
            for (var j = 0; j < eleve.Count; j++)
                if (Facultatif(eleve, j) && Contient(Sans(eleve, j), cite)) return true;
            return false;
        }

        private static readonly HashSet<string> Langues = new(StringComparer.Ordinal)
        {
            "español", "espanol", "francés", "frances", "inglés", "ingles", "alemán", "aleman", "italiano", "portugués",
            "portugues", "árabe", "arabe", "chino", "ruso", "japonés", "japones", "castellano", "catalán", "catalan",
        };

        private static readonly HashSet<string> Hablar = new(StringComparer.Ordinal)
        {
            "hablo", "hablas", "habla", "hablamos", "habláis", "hablais", "hablan", "hablar",
        };

        private static readonly HashSet<string> PronomsSujets = new(StringComparer.Ordinal)
        {
            "yo", "tú", "él", "ella", "nosotros", "nosotras", "vosotros", "vosotras", "ellos", "ellas", "usted", "ustedes",
        };

        /// <summary>Le mot <paramref name="i"/> peut être mis ou retiré sans rendre la phrase fausse.</summary>
        private static bool Facultatif(List<string> t, int i)
        {
            var avant = i > 0 ? t[i - 1] : null;
            var apres = i + 1 < t.Count ? t[i + 1] : null;
            return t[i] switch
            {
                "de" => avant == "poco" && apres is not null && Langues.Contains(apres),
                "el" => avant is not null && Hablar.Contains(avant) && apres is not null && Langues.Contains(apres),
                var w => i == 0 && PronomsSujets.Contains(w),
            };
        }

        private static List<string> Sans(List<string> t, int i) => t.Where((_, k) => k != i).ToList();

        /// <summary><paramref name="morceau"/> est une suite continue de <paramref name="tout"/>.</summary>
        private static bool Contient(List<string> tout, List<string> morceau)
        {
            if (morceau.Count == 0) return true;
            for (var i = 0; i + morceau.Count <= tout.Count; i++)
                if (morceau.Select((m, k) => tout[i + k] == m).All(x => x)) return true;
            return false;
        }

        private static List<string> Mots(string s) =>
            Regex.Matches(s.ToLowerInvariant(), @"\p{L}+").Select(m => m.Value).ToList();

        /// <summary>Fins de phrase (indice juste après) hors des guillemets « » : « Me llamo Adam. Hablo… » reste entière.</summary>
        private static IEnumerable<int> Fins(string texte)
        {
            var dansCitation = 0;
            for (var i = 0; i < texte.Length; i++)
            {
                var c = texte[i];
                if (c == '«') dansCitation++;
                else if (c == '»' && dansCitation > 0) dansCitation--;
                else if (c == '\n') yield return i + 1;
                else if (dansCitation == 0 && c is '.' or '!' or '?' or '…' && i + 1 < texte.Length && char.IsWhiteSpace(texte[i + 1]))
                    yield return i + 1;
            }
        }

        [GeneratedRegex(@"IL A ÉCRIT UNE AUTRE PHRASE EN [^:\]]+ : « (?<p>[^»\]]+) »\.")]
        private static partial Regex FaitAutrePhrase();

        [GeneratedRegex(@"«\s*([^»]+?)\s*»")]
        private static partial Regex Citation();

        [GeneratedRegex(@"il manque|manque|on dit|on écrit|il faut|pas tout à fait|presque|n['’]est pas|ce n['’]est pas|faute|erreur|attention|oubli|plutôt|ajoute|enlève|retire|corrig", RegexOptions.IgnoreCase)]
        private static partial Regex Marqueur();

        [GeneratedRegex(@"aucune faute|pas de faute|sans faute|rien à (corriger|ajouter|enlever|retirer)|ne manque rien|rien ne manque|aussi dire|peut aussi|les deux (sont|se disent|marchent)", RegexOptions.IgnoreCase)]
        private static partial Regex PasUneFaute();
    }
}
