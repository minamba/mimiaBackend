using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// UNE PHRASE ENTRE CROCHETS ÉCRITE PAR LE PROFESSEUR NE MONTRE PAS SES CROCHETS — signalement #123 (Adam, 30/11/2026,
    /// CE1 / Français, lot 16). Adrien a commencé sa réponse par « [On reste sur la lecture, Adam, on regarde la phrase
    /// ensuite !] » : il imite la forme des faits du tour, qu'il reçoit entre crochets. Ni le front ni le back ne
    /// retiraient ce bloc : affiché dans la bulle, lu à voix haute.
    ///
    /// PORTÉE GÉNÉRIQUE : tous les professeurs reçoivent leurs faits entre crochets. Une PHRASE entre crochets (une
    /// majuscule puis du texte ordinaire, au moins 4 mots, finie par . ! ? ou …, sans saut de ligne, 240 caractères au plus)
    /// n'est jamais une balise de l'application (« [ARDOISE] », « [ES] », « [DICTEE_CORRIGEE] » : capitales, sans espace) :
    /// - si elle a la forme d'un FAIT recopié (« application », « vérifié », un mot de 4 lettres ou plus en capitales :
    ///   « FAUX », « TORT », « JAMAIS »), elle est retirée en entier avec les blancs qui la suivent ;
    /// - sinon c'est une phrase dite à l'enfant : seuls les crochets partent, la phrase reste.
    /// Tout le reste passe tel quel (balises, « [ ] » à remplir, « [le chat] », mot entre crochets, crochet jamais fermé).
    ///
    /// Branché dans <see cref="ApartesInternes"/> (flux écran ET voix, texte enregistré, historique relu, écran rechargé).
    /// FLUX : un « [ » n'est retenu que tant que le texte peut encore devenir une telle phrase ; « [ES] » repart dès le « S ».
    /// </summary>
    public static partial class CrochetsDeRegie
    {
        public const int LongueurMaximum = 240;
        private const int MotsMinimum = 4;

        /// <summary>Le texte entier, sans les crochets de ses phrases entre crochets (même résultat que le flux).</summary>
        public static string Retirer(string? texte)
        {
            if (string.IsNullOrEmpty(texte) || texte.IndexOf('[') < 0) return texte ?? string.Empty;
            var filtre = new Filtre();
            return filtre.Passer(texte) + filtre.Terminer();
        }

        [GeneratedRegex(@"\b\p{Lu}[\p{Lu}'’]{3,}\b")]
        private static partial Regex MotEnCapitales();

        [GeneratedRegex(@"\b(?:application|v[ée]rifi[ée]e?s?\s+par)\b", RegexOptions.IgnoreCase)]
        private static partial Regex MotDeFait();

        /// <summary>Le bloc complet « […] » est-il une phrase entre crochets ? null : non ; true : fait recopié ; false : phrase à l'enfant.</summary>
        public static bool? Juger(string bloc)
        {
            if (bloc.Length < 3 || bloc[0] != '[' || bloc[^1] != ']' || bloc.Length > LongueurMaximum) return null;
            var contenu = bloc[1..^1].Trim();
            if (contenu.Length == 0 || !char.IsUpper(contenu[0])) return null;
            if (contenu.IndexOfAny(['[', ']', '\n', '\r']) >= 0) return null;
            var fin = contenu.TrimEnd('»', '"', ' ', ')');
            if (fin.Length == 0 || ".!?…".IndexOf(fin[^1]) < 0) return null;
            if (Regex.Matches(contenu, @"[\p{L}\d]+").Count < MotsMinimum) return null;
            if (!contenu.Any(char.IsLower)) return null;
            return MotDeFait().IsMatch(contenu) || MotEnCapitales().IsMatch(contenu);
        }

        /// <summary>Le texte retenu peut-il encore devenir une phrase entre crochets ?</summary>
        private static bool PeutDevenir(StringBuilder retenu)
        {
            if (retenu.Length > LongueurMaximum) return false;
            if (retenu.Length >= 2 && !char.IsUpper(retenu[1])) return false;
            // 3e caractère : « [On », « [À toi », « [L'histoire » — jamais « [ES », « [AR » (balise).
            if (retenu.Length >= 3 && !(char.IsLower(retenu[2]) || retenu[2] == ' ' || retenu[2] == '\'' || retenu[2] == '’')) return false;
            for (var i = 1; i < retenu.Length; i++)
                if (retenu[i] is '\n' or '\r' or '[') return false;
            return true;
        }

        public sealed class Filtre
        {
            private readonly StringBuilder _retenu = new();
            private bool _apresRetrait;

            public int Retirees { get; private set; }

            public string Passer(string? fragment)
            {
                if (string.IsNullOrEmpty(fragment)) return string.Empty;
                var sortie = new StringBuilder();
                foreach (var c in fragment) Lire(c, sortie);
                return sortie.ToString();
            }

            public string Terminer()
            {
                // Crochet jamais fermé : rien à juger, le texte part tel quel.
                var reste = _retenu.ToString();
                _retenu.Clear();
                _apresRetrait = false;
                return reste;
            }

            private void Lire(char c, StringBuilder sortie)
            {
                if (_retenu.Length > 0)
                {
                    _retenu.Append(c);
                    if (c == ']')
                    {
                        var bloc = _retenu.ToString();
                        _retenu.Clear();
                        switch (Juger(bloc))
                        {
                            case true:
                                Retirees++;
                                _apresRetrait = true;
                                return;
                            case false:
                                Retirees++;
                                sortie.Append(bloc[1..^1]);
                                return;
                            default:
                                sortie.Append(bloc);
                                return;
                        }
                    }

                    if (PeutDevenir(_retenu)) return;

                    // Ce n'en est pas une : tout part, sauf un « [ » qui en ouvre peut-être une autre.
                    _retenu.Length--;
                    sortie.Append(_retenu);
                    _retenu.Clear();
                    if (c != '[')
                    {
                        sortie.Append(c);
                        return;
                    }
                }

                if (c == '[')
                {
                    _apresRetrait = false;
                    _retenu.Append(c);
                    return;
                }

                // Les blancs qui suivent un fait retiré partent avec lui.
                if (_apresRetrait && char.IsWhiteSpace(c)) return;
                _apresRetrait = false;
                sortie.Append(c);
            }
        }
    }
}
