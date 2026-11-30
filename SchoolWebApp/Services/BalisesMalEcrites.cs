using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// UNE BALISE MAL ÉCRITE PAR LE PROFESSEUR NE PART PAS CHEZ L'ENFANT — signalement #113 (Adam, 30/11/2026, Espagnol,
    /// Lucía). Après une compréhension orale, Lucía a écrit « [COMPREHENSION_ORALA][/COMPREHENSION_ORALA] » puis
    /// « [COMPREHENSION_ORAL] … reponse: … comprehension: … [/COMPREHENSION_ORAL] » (sans le E). Le front ne masque que le
    /// nom exact : le bilan destiné au parent s'est affiché dans la bulle et a été lu à voix haute, et l'archive n'a pas
    /// été enregistrée (le lecteur cherche lui aussi le nom exact).
    ///
    /// PORTÉE GÉNÉRIQUE : n'importe quel professeur peut mal recopier n'importe quelle balise de bilan. Une balise
    /// « [NOM] » ou « [/NOM] » en capitales, inconnue, mais à une ou deux lettres d'une balise de bilan connue
    /// (<see cref="Connues"/>), est RÉÉCRITE avec le bon nom : le front la masque alors (écran ET voix) et les lecteurs
    /// du back (archive pour le parent) la retrouvent. Un bloc VIDE (« [X][/X] », blancs compris) est retiré.
    ///
    /// Branché dans <see cref="ApartesInternes"/> (flux, texte enregistré, historique relu, écran rechargé), et sur le
    /// texte complet du tour avant tout lecteur de bilan (ChatViewModelBuilder).
    ///
    /// PRUDENCE : seuls les noms de 8 lettres ou plus sont corrigés (1 lettre d'écart jusqu'à 11, 2 au-delà), et
    /// seulement s'il n'y a qu'UNE balise connue à cette distance. Une balise connue n'est jamais touchée.
    /// </summary>
    public static partial class BalisesMalEcrites
    {
        /// <summary>Les balises de bilan/application, jamais montrées à l'élève (même liste que le front, ardoise.js).</summary>
        public static readonly IReadOnlyList<string> Connues =
        [
            "EVALUATION", "RAPPORT", "FICHE", "CONTROLE_PROGRAMME", "PROJET", "RAPPORT_ORIENTATION", "CONTROLE_NOTIONS",
            "CONTROLE_PRET", "EXAMEN_PRET", "EVALUATION_CORRIGEE", "CONTROLE_RESULTAT", "COPIE_CONTROLE",
            "EVALUATION_PREVUE", "DICTEE_CORRIGEE", "COMPREHENSION_ORALE", "EXPRESSION_ORALE", "EXPRESSION_ECRITE",
            "DICTEE_SUPPRIMEE", "COMPREHENSION_SUPPRIMEE", "DICTEE_AU_TABLEAU",
        ];

        private const int LongueurMinimum = 8;
        private const int LongueurMaximum = 48;

        /// <summary>Le bon nom d'une balise mal écrite, ou null (connue, trop loin, ambiguë, ou trop courte).</summary>
        public static string? NomCorrige(string nom)
        {
            if (nom.Length < LongueurMinimum - 1 || nom.Length > LongueurMaximum) return null;
            foreach (var c in nom) if (!EstLettreDeBalise(c)) return null;
            if (Connues.Contains(nom)) return null;

            string? meilleur = null;
            var ambigu = false;
            var meilleureDistance = int.MaxValue;

            foreach (var connue in Connues)
            {
                if (connue.Length < LongueurMinimum) continue;
                var seuil = connue.Length >= 12 ? 2 : 1;
                if (Math.Abs(connue.Length - nom.Length) > seuil) continue;

                var d = Distance(nom, connue);
                if (d > seuil) continue;

                if (d < meilleureDistance)
                {
                    meilleur = connue;
                    meilleureDistance = d;
                    ambigu = false;
                }
                else if (d == meilleureDistance)
                {
                    ambigu = true;
                }
            }

            return ambigu ? null : meilleur;
        }

        /// <summary>Le texte entier : noms corrigés, blocs vides retirés.</summary>
        public static string Corriger(string? texte) => Corriger(texte, out _);

        public static string Corriger(string? texte, out int corrigees)
        {
            corrigees = 0;
            if (string.IsNullOrEmpty(texte) || texte.IndexOf('[') < 0) return texte ?? string.Empty;

            var filtre = new Filtre();
            var sortie = filtre.Passer(texte) + filtre.Terminer();
            corrigees = filtre.Corrigees;

            var avant = sortie.Length;
            sortie = BlocVide().Replace(sortie, string.Empty);
            if (sortie.Length != avant) corrigees++;
            return sortie;
        }

        // « [X][/X] » vide (blancs compris), en capitales — un bloc sans contenu n'a rien à dire à personne.
        [GeneratedRegex(@"[ \t]*\[(?<nom>[A-Z][A-Z_]{2,47})\]\s*\[/\k<nom>\][ \t]*(?:\r?\n)?")]
        private static partial Regex BlocVide();

        private static bool EstLettreDeBalise(char c) => c is (>= 'A' and <= 'Z') or '_';

        private static int Distance(string a, string b)
        {
            var precedente = new int[b.Length + 1];
            var courante = new int[b.Length + 1];
            for (var j = 0; j <= b.Length; j++) precedente[j] = j;

            for (var i = 1; i <= a.Length; i++)
            {
                courante[0] = i;
                for (var j = 1; j <= b.Length; j++)
                {
                    var cout = a[i - 1] == b[j - 1] ? 0 : 1;
                    courante[j] = Math.Min(Math.Min(courante[j - 1] + 1, precedente[j] + 1), precedente[j - 1] + cout);
                }

                (precedente, courante) = (courante, precedente);
            }

            return precedente[b.Length];
        }

        /// <summary>
        /// LE FILTRE DE FLUX : un « [ » n'est retenu que tant que le texte peut encore être une balise en capitales
        /// (« [ », « [/ », lettres capitales et « _ »), puis rendu tel quel ou corrigé à la fermante.
        /// </summary>
        public sealed class Filtre
        {
            private readonly StringBuilder _retenu = new();

            public int Corrigees { get; private set; }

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
                _retenu.Clear();
                return reste;
            }

            private void Lire(char c, StringBuilder sortie)
            {
                if (_retenu.Length > 0)
                {
                    if (c == ']')
                    {
                        var interieur = _retenu.ToString(1, _retenu.Length - 1);
                        _retenu.Clear();
                        var fermante = interieur.StartsWith('/');
                        var nom = fermante ? interieur[1..] : interieur;
                        var corrige = NomCorrige(nom);
                        if (corrige is not null)
                        {
                            Corrigees++;
                            nom = corrige;
                        }

                        sortie.Append('[').Append(fermante ? "/" : string.Empty).Append(nom).Append(']');
                        return;
                    }

                    var possible = _retenu.Length <= LongueurMaximum
                        && (EstLettreDeBalise(c) || (c == '/' && _retenu.Length == 1));
                    if (possible)
                    {
                        _retenu.Append(c);
                        return;
                    }

                    sortie.Append(_retenu);
                    _retenu.Clear();
                }

                if (c == '[')
                {
                    _retenu.Append(c);
                    return;
                }

                sortie.Append(c);
            }
        }
    }
}
