using System.Text;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// UNE BALISE INVENTÉE PAR LE PROFESSEUR NE PART PAS CHEZ L'ENFANT — signalement #106 (Adam, 30/11/2026, CE2, dictée de
    /// phrases). Le premier message de la dictée se pose avec la balise <c>[TYPE_DICTEE]</c> (« mots ou phrases ? ») ; au
    /// message suivant, Adrien a imité cette balise pour la question « sur ton cahier ou au clavier ? » et écrit
    /// « Tu l'écris sur ton cahier ou au clavier ?\n[TYPE_SUPPORT]\n\n[DICTEE]… ». <c>[TYPE_SUPPORT]</c> n'existe nulle part
    /// dans l'application : personne ne la retirait, elle s'affichait dans une bulle et partait à la synthèse vocale.
    ///
    /// PORTÉE GÉNÉRIQUE : la seule balise <c>[TYPE_…]</c> connue (front et back) est <see cref="TypeDeDictee.Balise"/>.
    /// Toute autre <c>[TYPE_XXX]</c> est une imitation du modèle, quel que soit le professeur : elle est retirée, avec les
    /// blancs et le saut de ligne qui la suivent. Rien d'autre n'est touché (les autres balises, connues ou non, passent).
    ///
    /// Branché dans <see cref="ApartesInternes"/> (son <see cref="ApartesInternes.Filtre"/> et son
    /// <see cref="ApartesInternes.Retirer(string?, out int)"/>), qui couvre déjà les quatre passages : le flux (écran ET
    /// voix), le texte enregistré, l'historique relu par le professeur et l'écran rechargé.
    ///
    /// FLUX : un « [ » n'est retenu que tant que le texte peut encore devenir « [TYPE_… » ; « [DICTEE] » repart dès le
    /// « D ». Le même <see cref="Filtre"/> sert au texte entier, donc l'écran, la voix et l'historique disent la même chose.
    /// </summary>
    public static class BalisesInventees
    {
        private const string Debut = "[TYPE_";

        /// <summary>Au-delà, ce n'est pas une balise : le texte retenu part tel quel.</summary>
        private const int LongueurMaximum = 48;

        /// <summary>Le texte entier, sans ses balises inventées (même résultat que le flux).</summary>
        public static string Retirer(string? texte) => Retirer(texte, out _);

        public static string Retirer(string? texte, out int retirees)
        {
            if (string.IsNullOrEmpty(texte) || texte.IndexOf(Debut, StringComparison.Ordinal) < 0)
            {
                retirees = 0;
                return texte ?? string.Empty;
            }

            var filtre = new Filtre();
            var sortie = filtre.Passer(texte) + filtre.Terminer();
            retirees = filtre.Retirees;
            return sortie;
        }

        /// <summary>« [TYPE_XXX] » complète, et pas la balise connue.</summary>
        public static bool EstInventee(string balise)
        {
            if (balise.Length <= Debut.Length + 1 || balise.Length > LongueurMaximum) return false;
            if (!balise.StartsWith(Debut, StringComparison.Ordinal) || balise[^1] != ']') return false;
            if (string.Equals(balise, TypeDeDictee.Balise, StringComparison.Ordinal)) return false;

            for (var i = Debut.Length; i < balise.Length - 1; i++)
            {
                if (!EstLettreDeBalise(balise[i])) return false;
            }

            return true;
        }

        private static bool EstLettreDeBalise(char c) => c is (>= 'A' and <= 'Z') or '_';

        /// <summary>Le texte retenu peut-il encore devenir une balise « [TYPE_XXX] » ?</summary>
        private static bool PeutDevenirUneBalise(StringBuilder retenu)
        {
            if (retenu.Length > LongueurMaximum) return false;

            for (var i = 0; i < retenu.Length; i++)
            {
                var c = retenu[i];
                if (i < Debut.Length ? c != Debut[i] : !EstLettreDeBalise(c)) return false;
            }

            return true;
        }

        public sealed class Filtre
        {
            private readonly StringBuilder _retenu = new();
            private bool _apresRetrait;

            /// <summary>Nombre de balises retirées depuis le début du flux.</summary>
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
                // Une balise jamais fermée : rien à juger, le texte part tel quel.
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
                        var balise = _retenu.ToString();
                        _retenu.Clear();
                        if (EstInventee(balise))
                        {
                            Retirees++;
                            _apresRetrait = true;
                            return;
                        }

                        sortie.Append(balise);
                        return;
                    }

                    if (PeutDevenirUneBalise(_retenu)) return;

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

                // Derrière une balise retirée : ses blancs et son saut de ligne partent avec elle.
                if (_apresRetrait)
                {
                    if (c is ' ' or '\t' or '\r') return;
                    _apresRetrait = false;
                    if (c == '\n') return;
                }

                sortie.Append(c);
            }
        }
    }
}
