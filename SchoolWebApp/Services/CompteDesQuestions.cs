using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// QUESTIONS ANNONCÉES / QUESTIONS POSÉES — signalement #132 (Adam, 04/12/2026, conversation 57, Physique-Chimie).
    /// Le professeur annonce « une évaluation de quatre questions », pose la question 1 avec [DEBUT_EVALUATION] ;
    /// l'élève dit « Je suis prêt » et le CODE redonne la question 1 (<see cref="MiseEnRouteEvaluation"/>). Après les
    /// réponses aux questions 1, 2 et 3, le professeur conclut « Voilà la note : 4 sur 4 » avec 3 questions : il a compté
    /// quatre messages de question dans le fil (la question 1 redonnée comptée deux fois).
    ///
    /// GARANTIE DU CODE (un fait, pas une consigne de plus) : pendant un contrôle ouvert, le serveur compte lui-même les
    /// questions annoncées (« quatre questions », « 4 questions », « Question 1 (sur 4) ») et les NUMÉROS de question déjà
    /// posés depuis [DEBUT_EVALUATION] (une question redonnée ne compte qu'une fois). S'il en reste à poser, le fait le dit
    /// au professeur avec le numéro de la suivante : la note ne se donne pas avant.
    ///
    /// Prudence : aucun fait si le nombre annoncé n'est pas lu, si un message du professeur du contrôle ne porte aucun
    /// numéro de question (« question suivante » : on ne sait plus compter), ou si un numéro dépasse l'annonce.
    /// PORTÉE GÉNÉRIQUE (contrôle commun à tous les professeurs). COÛT : ≈ 50 jetons, seulement pendant un contrôle
    /// ouvert et tant qu'il reste des questions.
    /// </summary>
    public static partial class CompteDesQuestions
    {
        /// <summary>Le fait du tour, ou null.</summary>
        /// <param name="historique">Le fil AVANT le message de l'élève, du plus ancien au plus récent (« user » = élève).</param>
        public static string? Fait(IEnumerable<(string? Role, string? Contenu)> historique)
        {
            var etat = Lire(historique);
            if (etat is null) return null;
            var (annoncees, posees) = etat.Value;
            var restantes = Enumerable.Range(1, annoncees).Where(n => !posees.Contains(n)).ToList();
            if (restantes.Count == 0) return null;

            var deja = string.Join(", ", posees);
            var suivante = restantes[0];
            var derniere = restantes[^1];
            return $"\n\n[QUESTIONS DE CE CONTRÔLE (compte du serveur) : tu en as annoncé {annoncees}. "
                + $"Déjà posée{(posees.Count > 1 ? "s" : "")} : {deja} — une question redonnée ne compte qu'une fois. "
                + $"Il en reste {restantes.Count} à poser : la prochaine est la question {suivante}. "
                + $"Pas de note avant sa réponse à la question {derniere}.]";
        }

        /// <summary>(questions annoncées, numéros déjà posés) pendant un contrôle ouvert, ou null si on ne sait pas compter.</summary>
        public static (int Annoncees, SortedSet<int> Posees)? Lire(IEnumerable<(string? Role, string? Contenu)> historique)
        {
            var fil = historique.Where(m => !string.IsNullOrWhiteSpace(m.Contenu)).ToList();

            // Le dernier [DEBUT_EVALUATION], sans fermeture ni abandon après lui (= LecteurEvaluation.EstOuvert).
            var debut = -1;
            for (var i = fil.Count - 1; i >= 0; i--)
            {
                var (role, contenu) = fil[i];
                if (role == "user") continue;
                if (contenu!.Contains(LecteurEvaluation.Abandon, StringComparison.Ordinal)
                    || contenu.Contains("[/EVALUATION]", StringComparison.OrdinalIgnoreCase)) return null;
                if (contenu.Contains(LecteurEvaluation.Debut, StringComparison.Ordinal)) { debut = i; break; }
            }
            if (debut < 0) return null;

            var annoncees = Annoncees(fil, debut);
            if (annoncees is not (>= 2 and <= 20)) return null;

            var posees = new SortedSet<int>();
            for (var i = debut; i < fil.Count; i++)
            {
                var (role, contenu) = fil[i];
                if (role == "user") continue;
                var numeros = Numeros(contenu!);
                if (numeros.Count == 0) return null;
                posees.UnionWith(numeros);
            }
            if (posees.Count == 0 || posees.Max > annoncees) return null;
            return (annoncees.Value, posees);
        }

        /// <summary>
        /// Le nombre annoncé : dans le message du top départ d'abord, sinon dans les messages du professeur juste avant
        /// (la proposition « une évaluation en 4 questions »), sans remonter au-delà d'une évaluation précédente.
        /// </summary>
        private static int? Annoncees(List<(string? Role, string? Contenu)> fil, int debut)
        {
            for (var i = debut; i >= 0 && i >= debut - 2 * LecteurEvaluation.ToursSansTopDepart; i--)
            {
                var (role, contenu) = fil[i];
                if (role == "user") continue;
                if (i < debut && (contenu!.Contains("[/EVALUATION]", StringComparison.OrdinalIgnoreCase)
                    || contenu.Contains(LecteurEvaluation.Debut, StringComparison.Ordinal))) return null;
                var n = MiseEnRouteEvaluation.Normaliser(contenu);
                var m = Annonce().Match(n);
                if (m.Success) return Nombre(m.Groups["n"].Value);
                m = SurN().Match(n);
                if (m.Success) return Nombre(m.Groups["n"].Value);
            }
            return null;
        }

        /// <summary>Les numéros de question cités dans un message du professeur (« Question 2 », « deuxième question »).</summary>
        public static HashSet<int> Numeros(string message)
        {
            var n = MiseEnRouteEvaluation.Normaliser(message);
            var numeros = new HashSet<int>();
            foreach (Match m in Numero().Matches(n))
                if (Nombre(m.Groups["n"].Value) is int x) numeros.Add(x);
            foreach (Match m in Ordinal().Matches(n))
                if (Rang(m.Groups["o"].Value) is int x) numeros.Add(x);
            return numeros;
        }

        private static int? Nombre(string mot) => mot switch
        {
            "un" or "une" => 1, "deux" => 2, "trois" => 3, "quatre" => 4, "cinq" => 5,
            "six" => 6, "sept" => 7, "huit" => 8, "neuf" => 9, "dix" => 10,
            _ => int.TryParse(mot, out var x) && x is >= 1 and <= 20 ? x : null,
        };

        private static int? Rang(string mot) => mot switch
        {
            "premiere" => 1, "deuxieme" or "seconde" => 2, "troisieme" => 3, "quatrieme" => 4, "cinquieme" => 5,
            "sixieme" => 6, "septieme" => 7, "huitieme" => 8, "neuvieme" => 9, "dixieme" => 10,
            _ => null,
        };

        private const string Nombres = @"\d{1,2}|un|une|deux|trois|quatre|cinq|six|sept|huit|neuf|dix";

        // Lu sur le texte normalisé (minuscules, sans accents, ponctuation en espaces).
        [GeneratedRegex(@"\b(?<n>\d{1,2}|deux|trois|quatre|cinq|six|sept|huit|neuf|dix)\s+(?:petites?\s+|courtes?\s+)?questions\b", RegexOptions.CultureInvariant)]
        private static partial Regex Annonce();

        [GeneratedRegex(@"\bquestion\s+(?:1|un|une)\s+sur\s+(?<n>\d{1,2}|deux|trois|quatre|cinq|six|sept|huit|neuf|dix)\b", RegexOptions.CultureInvariant)]
        private static partial Regex SurN();

        [GeneratedRegex(@"\bquestion\s+(?:n\s+|no\s+|numero\s+)?(?<n>" + Nombres + @")\b", RegexOptions.CultureInvariant)]
        private static partial Regex Numero();

        [GeneratedRegex(@"\b(?<o>premiere|deuxieme|seconde|troisieme|quatrieme|cinquieme|sixieme|septieme|huitieme|neuvieme|dixieme)\s+question\b", RegexOptions.CultureInvariant)]
        private static partial Regex Ordinal();
    }
}
