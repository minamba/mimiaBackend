using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// CE QUE LE PROFESSEUR AVAIT ÉCRIT AU TABLEAU EN DERNIER, DIT MOT POUR MOT
    /// À L'ARRIVÉE — au lieu de « tu t'en souviens ».
    ///
    /// Signalement #74, commentaire de l'équipe (25/11/2026, CE1, Nora) : le
    /// problème de la séance d'avant était « Lina a 2 paquets de 3 bonbons » ;
    /// l'accueil suivant disait « On repart sur ton problème des 3 paquets de 3
    /// bonbons ? ». Le rappel du tableau effacé lui disait justement : « Ce que
    /// tu y avais écrit la dernière fois, tu t'en souviens » — il ne s'en
    /// souvenait pas, il le reconstruisait, et un nombre a changé.
    ///
    /// Le code a le texte exact dans l'historique : il le lui donne. C'est un
    /// fait vrai par construction (le dernier bloc [ARDOISE] écrit, dans la
    /// fenêtre d'historique), et il ne part que s'il existe. Les marques
    /// d'effacement sont ignorées : c'est justement ce qui a été effacé qu'on
    /// veut lui rendre.
    ///
    /// PORTÉE GÉNÉRIQUE : tous les professeurs, à chaque arrivée.
    /// </summary>
    public static partial class TableauPrecedent
    {
        /// <summary>Au-delà, le contenu est coupé : un tableau ne tient pas un cours entier.</summary>
        public const int LongueurMax = 600;

        /// <summary>
        /// Même lecture que le reste de l'application (FormesAuTableau, #48 ;
        /// lots #67/#75) : balise en minuscules comprise, et un dernier bloc
        /// NON FERMÉ (message coupé, balise oubliée) va jusqu'à la fin du message
        /// — l'écran l'affiche ainsi (contrôle d'Omar sur #74, 25/11/2026).
        /// </summary>
        [GeneratedRegex(@"\[ARDOISE\](?<corps>[\s\S]*?)(?:\[/ARDOISE\]|$)", RegexOptions.IgnoreCase)]
        private static partial Regex Ardoise();

        /// <summary>
        /// Le dernier contenu écrit au tableau par le professeur dans ces
        /// messages, ou null s'il n'y en a aucun.
        /// </summary>
        public static string? DernierContenu(IEnumerable<(string? Role, string? Contenu)> messages)
        {
            string? dernier = null;

            foreach (var (role, contenu) in messages)
            {
                if (!string.Equals(role, "assistant", StringComparison.Ordinal) || string.IsNullOrEmpty(contenu)) continue;

                var blocs = Ardoise().Matches(contenu);
                for (var i = blocs.Count - 1; i >= 0; i--)
                {
                    var corps = blocs[i].Groups["corps"].Value.Trim();
                    if (corps.Length == 0) continue;
                    dernier = corps;
                    break;
                }
            }

            if (dernier is null) return null;

            if (dernier.Length <= LongueurMax) return dernier;

            // Coupé en FIN DE LIGNE quand il y en a une (une valeur coupée en
            // deux serait une valeur fausse) ; sinon au caractère.
            var coupe = dernier[..LongueurMax];
            var finDeLigne = coupe.LastIndexOf('\n');
            if (finDeLigne > 0) coupe = coupe[..finDeLigne];
            return coupe.TrimEnd() + " […]";
        }

        /// <summary>
        /// La phrase du rappel d'arrivée sur ce qui était au tableau : le
        /// contenu exact s'il est connu, sinon la phrase d'avant.
        /// </summary>
        public static string CeQuiYEtait(string? dernierContenu) =>
            dernierContenu is null
                ? "Ce que tu y avais écrit la dernière fois, tu t'en souviens ; lui ne le voit plus."
                : "Ce que tu y avais écrit en dernier, MOT POUR MOT (relu dans l'historique, pas de "
                    + $"mémoire) : « {dernierContenu} ». Lui ne le voit plus. Si tu reprends cet "
                    + "exercice, reprends CES valeurs exactement, sans en changer aucune.";
    }
}
