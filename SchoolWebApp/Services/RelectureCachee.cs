using System.Text;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LA RELECTURE DU PROFESSEUR NE PART PAS CHEZ L'ENFANT — signalement #89, KO au retest du lot 7 (Adam, 30/11/2026, CE1,
    /// rédaction). Les rappels de <see cref="NouvelleVersionDuTexte"/> partaient bien, mais Adrien ne relevait que la majuscule
    /// et le point, puis recopiait le texte propre (« Le chat se réveille et il mange sa pâtée. ») avec « tout est juste » :
    /// il VOYAIT les fautes (il les corrigeait dans sa version) mais ne les listait jamais avant de parler.
    ///
    /// Sur ces tours seulement, le rappel lui demande de commencer par un bloc <c>[RELECTURE]…[/RELECTURE]</c> : chaque faute
    /// qui reste, une par ligne, ou « aucune ». Ce bloc est sa relecture ; il est retiré ici, dans le même filtre que les
    /// apartés (<see cref="ApartesInternes"/>), donc aux quatre passages : le flux (écran ET voix), le texte enregistré,
    /// l'historique relu et l'écran rechargé.
    ///
    /// FLUX : un « [ » n'est retenu que tant que le texte peut encore devenir « [RELECTURE] » ; dans le bloc, tout est retenu
    /// jusqu'à « [/RELECTURE] », puis les blancs qui suivent partent aussi. Un bloc jamais fermé (ou plus long que
    /// <see cref="LongueurMaximum"/>) part tel quel : mieux vaut une liste visible qu'une réponse vide.
    /// </summary>
    public static class RelectureCachee
    {
        public const string Ouverture = "[RELECTURE]";
        public const string Fermeture = "[/RELECTURE]";

        /// <summary>Au-delà, ce n'est plus une relecture : le texte retenu part tel quel.</summary>
        public const int LongueurMaximum = 1500;

        /// <summary>Le texte entier, sans ses blocs de relecture (même résultat que le flux).</summary>
        public static string Retirer(string? texte)
        {
            if (string.IsNullOrEmpty(texte) || texte.IndexOf(Ouverture, StringComparison.OrdinalIgnoreCase) < 0)
                return texte ?? string.Empty;

            var filtre = new Filtre();
            return filtre.Passer(texte) + filtre.Terminer();
        }

        public sealed class Filtre
        {
            private readonly StringBuilder _retenu = new();
            private bool _dansLeBloc;
            private bool _apresRetrait;

            /// <summary>Nombre de blocs retirés depuis le début du flux.</summary>
            public int Retires { get; private set; }

            public string Passer(string? fragment)
            {
                if (string.IsNullOrEmpty(fragment)) return string.Empty;

                var sortie = new StringBuilder();
                foreach (var c in fragment) Lire(c, sortie);
                return sortie.ToString();
            }

            public string Terminer()
            {
                // Une balise ou un bloc jamais fermé : le texte part tel quel.
                var reste = _retenu.ToString();
                _retenu.Clear();
                _dansLeBloc = false;
                _apresRetrait = false;
                return reste;
            }

            private void Lire(char c, StringBuilder sortie)
            {
                if (_dansLeBloc)
                {
                    _retenu.Append(c);
                    if (c == ']' && FinitPar(_retenu, Fermeture))
                    {
                        _retenu.Clear();
                        _dansLeBloc = false;
                        _apresRetrait = true;
                        Retires++;
                        return;
                    }

                    if (_retenu.Length > LongueurMaximum)
                    {
                        sortie.Append(_retenu);
                        _retenu.Clear();
                        _dansLeBloc = false;
                    }

                    return;
                }

                if (_retenu.Length > 0)
                {
                    _retenu.Append(c);
                    if (_retenu.Length == Ouverture.Length && EstDebutDe(_retenu, Ouverture))
                    {
                        _dansLeBloc = true;
                        return;
                    }

                    if (EstDebutDe(_retenu, Ouverture)) return;

                    // Ce n'en est pas une : tout part, sauf un « [ » qui en ouvre peut-être une.
                    _retenu.Length--;
                    sortie.Append(_retenu);
                    _retenu.Clear();
                    if (c != '[')
                    {
                        Ecrire(c, sortie);
                        return;
                    }
                }

                if (c == '[')
                {
                    _retenu.Append(c);
                    return;
                }

                Ecrire(c, sortie);
            }

            private void Ecrire(char c, StringBuilder sortie)
            {
                // Derrière un bloc retiré : ses blancs et ses sauts de ligne partent avec lui.
                if (_apresRetrait)
                {
                    if (char.IsWhiteSpace(c)) return;
                    _apresRetrait = false;
                }

                sortie.Append(c);
            }

            private static bool EstDebutDe(StringBuilder retenu, string balise)
            {
                if (retenu.Length > balise.Length) return false;
                for (var i = 0; i < retenu.Length; i++)
                {
                    if (char.ToUpperInvariant(retenu[i]) != balise[i]) return false;
                }

                return true;
            }

            private static bool FinitPar(StringBuilder retenu, string balise)
            {
                if (retenu.Length < balise.Length) return false;
                var debut = retenu.Length - balise.Length;
                for (var i = 0; i < balise.Length; i++)
                {
                    if (char.ToUpperInvariant(retenu[debut + i]) != balise[i]) return false;
                }

                return true;
            }
        }
    }
}
