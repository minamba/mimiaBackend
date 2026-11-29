using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// L'EXERCICE TYPE REVIENT AU TABLEAU APRÈS UN RECHARGEMENT (signalement #93 d'Adam, 29/11/2026, bac blanc
    /// Terminale, Yann). Yann écrit un exercice type au tableau ([A]0 = 0,40 mol/L…) et demande la photo du cahier ;
    /// l'élève appuie sur F5 avant de répondre. Le tour de retour était traité comme une vraie arrivée : la gomme
    /// effaçait le tableau, le fait d'arrivée de l'examen blanc disait « repars sur son programme » et celui des
    /// exercices type « propose-lui des exercices type » — Yann saluait (« Content de te retrouver ») et écrivait un
    /// AUTRE exercice ([A]0 = 0,60, k = 0,012).
    ///
    /// Comme la lecture des nombres (#51) : sur un RECHARGEMENT seulement (retour de moins d'une minute après la sortie,
    /// et l'écran ne dit pas « nouvelle séance », voir <see cref="VerdictsDuTour.RouvreLaPreparation"/>), si le dernier
    /// tableau du professeur est un exercice qu'il a donné à faire sur le cahier et dont la photo n'est pas arrivée,
    /// c'est l'APPLICATION qui le remet au tableau, mot pour mot, et le professeur reçoit le fait de la reprise.
    /// </summary>
    public static partial class ExerciceTypeRepris
    {
        /// <summary>Au-delà, on ne remonte plus : un rechargement suit de près l'exercice.</summary>
        public const int MessagesLus = 40;

        // Même lecture que TableauPrecedent : balise en minuscules comprise, bloc non fermé jusqu'à la fin du message.
        [GeneratedRegex(@"\[ARDOISE\](?<corps>[\s\S]*?)(?:\[/ARDOISE\]|$)", RegexOptions.IgnoreCase)]
        private static partial Regex Ardoise();

        [GeneratedRegex(@"\[(?:RAPPORT|FIN_SEANCE)\]", RegexOptions.IgnoreCase)]
        private static partial Regex BaliseDeFinDeSeance();

        // Les messages techniques du départ (worker de départ : [FICHE]…[RAPPORT]…[FIN_SEANCE]), écrits quelques
        // secondes après la sortie : ils ne ferment pas l'exercice sur un rechargement (même règle que #51).
        [GeneratedRegex(@"^\s*\[(?:FICHE|RAPPORT|FIN_SEANCE|EVALUATION)\]", RegexOptions.IgnoreCase)]
        private static partial Regex Technique();

        /// <summary>Le début du message d'arrivée quand l'application a remis l'exercice (gomme, puis le tableau).</summary>
        public static string Bloc(string tableau) => "\n[ARDOISE]\n" + tableau + "\n[/ARDOISE]\n";

        /// <summary>
        /// Le tableau à remettre, ou null. <paramref name="messages"/> : la fenêtre d'historique, dans l'ordre, avec pour
        /// chaque message de l'élève s'il portait une photo. <paramref name="enTeteArrivee"/> : la gomme posée en tête
        /// d'un message d'arrivée (pour reconnaître un tableau déjà remis par l'application lors d'un rechargement
        /// précédent, sans exiger que le professeur ait redit « cahier / photo » dans ce message-là).
        /// </summary>
        public static string? TableauARemettre(
            IReadOnlyList<(string? Role, string? Contenu, bool APhoto)> messages, string enTeteArrivee)
        {
            string? tableau = null;
            var demandeCahier = false;
            var lus = 0;

            for (var i = messages.Count - 1; i >= 0 && lus < MessagesLus; i--, lus++)
            {
                var (role, contenu, aPhoto) = messages[i];

                // La photo est arrivée : l'exercice est rendu, il n'y a plus rien à reprendre.
                if (role == "user")
                {
                    if (aPhoto) return null;
                    continue;
                }

                if (role != "assistant" || string.IsNullOrWhiteSpace(contenu) || Technique().IsMatch(contenu)) continue;

                // Une séance conclue par le professeur lui-même : rien ne reprend.
                if (BaliseDeFinDeSeance().IsMatch(contenu)) return null;

                if (Builders.impl.ChatViewModelBuilder.ExerciceTypePose([contenu])) demandeCahier = true;

                var corps = DernierTableau(contenu);
                if (corps is null) continue;

                tableau ??= corps;

                // Ce tableau-là a été remis par l'application à un rechargement précédent : l'exercice vient de plus haut.
                if (contenu.StartsWith(enTeteArrivee + Bloc(corps), StringComparison.Ordinal)) continue;

                // Le message qui a écrit l'exercice : il faut que le professeur ait demandé le cahier, ici ou après.
                return demandeCahier ? tableau : null;
            }

            return null;
        }

        private static string? DernierTableau(string contenu)
        {
            var blocs = Ardoise().Matches(contenu);
            for (var i = blocs.Count - 1; i >= 0; i--)
            {
                var corps = blocs[i].Groups["corps"].Value.Trim();
                if (corps.Length > 0) return corps;
            }
            return null;
        }

        /// <summary>
        /// Le fait du tour d'arrivée quand l'exercice est remis : il remplace la gomme (« le tableau vient d'être
        /// effacé »), la proposition d'exercices type et l'arrivée de l'examen blanc (« repars sur son programme »).
        /// </summary>
        public const string FaitReprise =
            "[LA PAGE VIENT D'ÊTRE RECHARGÉE (quelques secondes) PENDANT UN EXERCICE : la séance CONTINUE, ce n'est pas "
            + "une nouvelle arrivée. L'APPLICATION A REMIS AU TABLEAU, mot pour mot, l'exercice que tu lui avais donné "
            + "à faire sur son cahier ; il l'a sous les yeux. Ne le réécris pas, n'écris AUCUN bloc [ARDOISE], ne "
            + "propose AUCUN autre exercice et ne change aucune valeur. Pas de nouvel accueil (« content de te "
            + "retrouver ») : en une ou deux phrases, dis-lui qu'il retrouve son exercice au tableau et rappelle-lui de "
            + "le faire sur son cahier et de t'envoyer la photo, avec [DEMANDE_DOCUMENT].]";
    }

}
