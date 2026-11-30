using System.Text.RegularExpressions;

namespace SchoolWebApp.Domain.Models
{
    /// <summary>
    /// « CHOISIR MON CHAPITRE » — Camara, le 30/11/2026 : dans les cours classiques, un bouton ouvre la liste des notions du
    /// programme de sa classe (comme la carte), avec un bouton « Choisir » ; le professeur passe DIRECTEMENT au chapitre
    /// choisi, sans poser de question. Si l'enfant travaillait déjà sur quelque chose, c'est la FENÊTRE qui lui demande
    /// confirmation, pas le professeur : une fois confirmé, le professeur n'a pas son mot à dire.
    ///
    /// LE MESSAGE ENVOYÉ PAR LA FENÊTRE est une demande de changement reconnue par <c>ChangementDExercice</c> (« change
    /// de chapitre ») : l'exercice tenu par le code est coupé, le fait et le rappel des tours suivants partent comme pour
    /// toute demande. Ce fichier y ajoute le chapitre EXACT, lu dans le même message.
    ///
    /// Pas pendant un contrôle noté (le bouton est grisé, et le serveur l'écarte), ni hors des cours classiques.
    /// </summary>
    public static partial class ChoixDuChapitre
    {
        /// <summary>Éteint par défaut : Camara l'allume dans Admin › Modes.</summary>
        public const string Reglage = "CHOIX_CHAPITRE";

        public const bool ActifParDefaut = false;

        /// <summary>Le début du message que la fenêtre envoie (le front a son jumeau : lib/choixDuChapitre.js).</summary>
        public const string Debut = "Je change de chapitre : je veux travailler sur « ";

        /// <summary>Le message envoyé pour ce chapitre.</summary>
        public static string Message(string chapitre) => $"{Debut}{chapitre.Trim()} ».";

        [GeneratedRegex(@"^\s*Je change de chapitre\s*:\s*je veux travailler sur\s*«\s*(?<chapitre>[^»]{2,200}?)\s*»", RegexOptions.IgnoreCase)]
        private static partial Regex Motif();

        /// <summary>Le chapitre choisi dans la fenêtre, ou null si ce message n'en vient pas.</summary>
        public static string? Lire(string? message)
        {
            var m = Motif().Match(message ?? string.Empty);
            return m.Success ? m.Groups["chapitre"].Value.Trim() : null;
        }

        /// <summary>
        /// Le fait du tour : passer au chapitre, maintenant, sans question. « Une règle de prompt ne vaut pas un fait » :
        /// la consigne seule perdrait contre ce qui était en cours.
        /// </summary>
        public static string Fait(string chapitre) =>
            $"[CHAPITRE CHOISI PAR L'ÉLÈVE DANS LA LISTE DU PROGRAMME : « {chapitre} ». Il a déjà confirmé à l'écran : "
            + "dans CE message, passe directement à ce chapitre — une phrase pour l'annoncer, puis tu commences (une "
            + "explication courte ou une première question, selon ce qu'il sait déjà). Ne lui demande PAS s'il est sûr, "
            + "ne lui propose pas de finir ce qu'il faisait, et ne reviens pas de toi-même à l'ancien sujet.]";
    }
}
