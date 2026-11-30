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
    /// jusqu'à la fermeture, puis les blancs qui suivent partent aussi.
    ///
    /// #89 v2 (Omar, 30/11) : LE CONTENU D'UN BLOC N'EST JAMAIS ÉMIS — il liste les formes justes, donc la réponse. Quelle
    /// que soit sa longueur, il reste retenu jusqu'à sa fermeture. La fermeture est reconnue écrite autrement
    /// (« [/ RELECTURE] », « [/RELECTURE ] », « [FIN RELECTURE] », casse indifférente). Un bloc jamais fermé (coupure
    /// max_tokens, balise oubliée) est jeté : seul ce qui suit sa première ligne vide part ; si rien de visible n'est
    /// sorti du tout, <see cref="PhraseDeRepli"/> évite une bulle vide.
    /// </summary>
    public static class RelectureCachee
    {
        public const string Ouverture = "[RELECTURE]";
        public const string Fermeture = "[/RELECTURE]";

        /// <summary>
        /// Repli quand toute la réponse était un bloc non fermé (aucun repli « réponse vide » n'existe plus loin) : ne dit
        /// ni juste ni faux, ne donne aucune forme, relance la relecture.
        /// </summary>
        public const string PhraseDeRepli = "On relit ton texte ensemble, mot par mot : lis-moi ta première phrase.";

        // Contenu d'une balise de fermeture, sans blancs ni casse : [/RELECTURE], [/ RELECTURE], [FIN RELECTURE]…
        private static readonly string[] Fermetures =
            ["/RELECTURE", "FINRELECTURE", "FINDERELECTURE", "FINDELARELECTURE", "/FINRELECTURE", "RELECTUREFIN"];

        private const int LongueurMaximumFermeture = 40;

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
            private bool _aEcrit; // quelque chose de visible est déjà sorti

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
                var reste = _retenu.ToString();
                if (_dansLeBloc)
                {
                    // #89 v2 : bloc jamais fermé → jeté. Seul ce qui suit sa première ligne vide part, sinon rien.
                    reste = ApresLaPremiereLigneVide(reste);
                    Retires++;
                    if (reste.Length == 0 && !_aEcrit) reste = PhraseDeRepli;
                }

                if (reste.Trim().Length > 0) _aEcrit = true;
                _retenu.Clear();
                _dansLeBloc = false;
                _apresRetrait = false;
                return reste;
            }

            private static string ApresLaPremiereLigneVide(string bloc)
            {
                var lignes = bloc.Replace("\r\n", "\n").Split('\n');
                for (var i = 1; i < lignes.Length; i++)
                {
                    if (lignes[i].Trim().Length == 0)
                        return string.Join("\n", lignes.Skip(i + 1)).Trim();
                }

                return string.Empty;
            }

            private void Lire(char c, StringBuilder sortie)
            {
                if (_dansLeBloc)
                {
                    // #89 v2 : retenu quelle que soit la longueur, jamais émis.
                    _retenu.Append(c);
                    if (c == ']' && FinitParUneFermeture(_retenu))
                    {
                        _retenu.Clear();
                        _dansLeBloc = false;
                        _apresRetrait = true;
                        Retires++;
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
                    _aEcrit = true;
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

                if (!char.IsWhiteSpace(c)) _aEcrit = true;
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

            // Le retenu finit par « ] » : la balise qui se ferme là est-elle une fermeture, même écrite autrement ?
            private static bool FinitParUneFermeture(StringBuilder retenu)
            {
                var interieur = new StringBuilder();
                for (var i = retenu.Length - 2; i >= 0 && retenu.Length - i <= LongueurMaximumFermeture; i--)
                {
                    var c = retenu[i];
                    if (c == '[')
                    {
                        var cle = interieur.ToString();
                        return Fermetures.Contains(cle);
                    }

                    if (c == '\n' || c == ']') return false;
                    if (!char.IsWhiteSpace(c) && c != '-' && c != '_') interieur.Insert(0, char.ToUpperInvariant(c));
                }

                return false;
            }
        }
    }
}
