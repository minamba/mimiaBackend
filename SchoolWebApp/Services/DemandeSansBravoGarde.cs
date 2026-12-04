using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// UNE DEMANDE NE SE FÉLICITE PAS, GARANTI PAR LE CODE — Minsu, le 04/12/2026, signalement #63 ROUVERT (retest lot 16,
    /// Adam, CP, Maths, Nora). L'élève demande « Je voudrais faire la suite des nombres, qu'est-ce qui vient après 9 ? » ;
    /// Nora : « Oui, bravo Adam, c'est bien 81 ! » (2 fois sur 2, avec un nombre que l'enfant n'a jamais écrit). Le juge lit
    /// maintenant ce message comme une DEMANDE (<see cref="CalculAuTableau"/>, QuestionDeLEleve) et le fait dit « ni bravo, ni
    /// juste » ; mais une consigne ne garantit pas une tournure interdite (leçons #72, #77, #118). Cause profonde : rien ne
    /// valide une réponse que l'enfant n'a pas donnée.
    ///
    /// Allumé seulement au tour où le fait « DEMANDE » du juge part (état étroit, lu dans les consignes du tour). Les phrases
    /// d'OUVERTURE de la réponse qui valident une réponse (« bravo », « c'est bien … », « c'est juste », « exact », « bonne
    /// réponse », « tu as trouvé », « bien joué », « c'est ça ») sont retirées ; une ouverture courte sans validation
    /// (« Oui ! », « D'accord Adam ! », « Bien sûr ! ») part telle quelle et la lecture continue. Dès la première phrase qui
    /// ne valide pas (ou un bloc « [ »), tout le reste passe sans retenue. Rien n'est remplacé : « D'accord, on continue la
    /// suite des nombres. » reste la réponse. Générique : le juge est commun à tous les professeurs.
    /// </summary>
    public sealed partial class DemandeSansBravoGarde
    {
        /// <summary>Le début du fait de demande écrit par le juge (<see cref="CalculAuTableau"/>, VerdictDeDemande).</summary>
        public const string MarqueurDuFait = "ce message de l'élève est une DEMANDE";

        private const int OuverturesLues = 4;

        private readonly StringBuilder _tampon = new();
        private bool _libre;
        private int _lues;
        private bool _couperLeBlanc;
        private bool _dejaSorti;

        /// <summary>Nombre de phrases retirées (journal).</summary>
        public int Retraits { get; private set; }

        /// <summary>Le garde du tour : seulement si le fait « DEMANDE » du juge est dans les consignes du tour.</summary>
        public static DemandeSansBravoGarde? Depuis(string? consignesDuTour) =>
            consignesDuTour?.Contains(MarqueurDuFait, StringComparison.Ordinal) == true ? new DemandeSansBravoGarde() : null;

        [GeneratedRegex(@"(?<!\p{L})(?:bravo|bien\s+jou[ée]e?|bonne\s+r[ée]ponse|exact(?:ement)?|correct|c['’\s]?est\s+(?:bien|juste|exact|correct|[çc]a)|tu\s+as\s+(?:trouv[ée]|raison|bon|juste|r[ée]ussi))(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex Valide();

        public string Passer(string? fragment)
        {
            if (string.IsNullOrEmpty(fragment)) return string.Empty;
            if (_libre) return fragment;
            _tampon.Append(fragment);
            return Lire(fin: false);
        }

        public string Terminer()
        {
            if (_libre) return string.Empty;
            return Lire(fin: true);
        }

        private string Lire(bool fin)
        {
            var sortie = new StringBuilder();
            while (!_libre && _tampon.Length > 0)
            {
                var texte = _tampon.ToString();
                var blancs = texte.Length - texte.TrimStart().Length;
                if (blancs == texte.Length)
                {
                    if (!fin) break;
                    if (!_couperLeBlanc) sortie.Append(texte);
                    _tampon.Clear();
                    break;
                }

                // Un bloc (« [ARDOISE] », « [TABLEAU_EFFACE] ») : plus d'ouverture à lire.
                if (texte[blancs] == '[')
                {
                    Liberer(sortie);
                    break;
                }

                var i = texte.IndexOfAny(['.', '!', '?', '…', '\n'], blancs);
                int finDePhrase;
                if (i < 0)
                {
                    if (!fin) break;
                    finDePhrase = texte.Length;
                }
                else if (texte[i] == '\n')
                {
                    finDePhrase = i + 1;
                }
                else
                {
                    finDePhrase = i;
                    while (finDePhrase < texte.Length && texte[finDePhrase] is '.' or '!' or '?' or '…') finDePhrase++;
                    // « ! » ou « ?! » encore en route, « 3.5 » : sûr seulement avec un caractère après.
                    if (finDePhrase == texte.Length && !fin) break;
                    while (finDePhrase < texte.Length && texte[finDePhrase] is ' ' or '\t') finDePhrase++;
                }

                var phrase = texte[..finDePhrase];
                _tampon.Remove(0, phrase.Length);
                _lues++;
                if (Valide().IsMatch(phrase))
                {
                    Retraits++;
                    // Les sauts de ligne qui suivaient la phrase retirée ne laissent pas un blanc en tête de réponse.
                    _couperLeBlanc = sortie.Length == 0 && !_dejaSorti;
                    continue;
                }

                sortie.Append(_couperLeBlanc ? phrase.TrimStart() : phrase);
                _couperLeBlanc = false;
                _dejaSorti = true;
                // Une ouverture courte sans validation (« Oui ! », « D'accord Adam ! ») : on lit encore la suivante.
                var mots = Regex.Matches(phrase, @"\p{L}+").Count;
                if (mots > 4 || _lues >= OuverturesLues) Liberer(sortie);
            }
            return sortie.ToString();
        }

        private void Liberer(StringBuilder sortie)
        {
            _libre = true;
            var reste = _tampon.ToString();
            sortie.Append(_couperLeBlanc ? reste.TrimStart() : reste);
            _couperLeBlanc = false;
            _tampon.Clear();
        }
    }
}
