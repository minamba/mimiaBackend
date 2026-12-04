namespace SchoolWebApp.Api.Services.Voix
{
    /// <summary>
    /// UNE RÉPONSE DITE PENDANT QUE LE PROFESSEUR RÉPONDAIT — retour d'une maman, conversation 67 (espagnol, 29/11/2026).
    ///
    /// « Lucía pose une question, l'enfant répond, Lucía enchaîne sur une autre question, l'enfant répond, puis Lucía
    /// REVIENT sur la 1re question, comme avec un tour de retard. » Relevé en base : l'enfant répond en plusieurs
    /// morceaux séparés de quelques secondes. Le 1er morceau part, le professeur y répond en 2 à 3 s (souvent par une
    /// NOUVELLE question), et le morceau suivant arrive 1 à 5 s plus tard : il a commencé AVANT que la réponse existe.
    /// Sa voix a même coupé celle du professeur (`couperLaParole` du navigateur). Le modèle, lui, le prenait pour une
    /// réponse à sa nouvelle question : décalage d'un tour, puis « je te réécris la question ».
    ///
    /// LE SERVEUR LE SAIT, LE MODÈLE NON : l'heure de la dernière réponse et la longueur de ce qui vient d'être dit
    /// suffisent. Personne ne peut dire N caractères, être transcrit et envoyé en moins de temps qu'il n'en faut
    /// pour les prononcer. Un FAIT posé au tour (pas une règle du socle) : seulement dans ce cas, ~110 jetons.
    /// </summary>
    public static class SuiteDiteAvantLaReponse
    {
        /// <summary>
        /// Débit de parole HAUT (caractères par seconde) : le surestimer raccourcit la durée de parole estimée, donc
        /// la fenêtre — en cas de doute, le fait n'est PAS posé. Un enfant parle plutôt à 10-12 caractères/s.
        /// </summary>
        public const double CaracteresParSeconde = 15.0;

        /// <summary>
        /// Ce qu'il faut au minimum, une fois la parole finie, pour qu'elle arrive au serveur (fin de tour détectée,
        /// transcription, délai d'assemblage, réseau), plus une demi-seconde de réaction. En deçà, l'élève parlait
        /// déjà quand la réponse s'est terminée.
        /// </summary>
        public static readonly TimeSpan Marge = TimeSpan.FromSeconds(1.5);

        /// <summary>Au-delà, ce n'est jamais une suite : il a eu le temps d'entendre.</summary>
        public static readonly TimeSpan Plafond = TimeSpan.FromSeconds(20);

        /// <summary>
        /// Le message de l'élève a-t-il commencé AVANT que la dernière réponse du professeur soit finie ?
        /// </summary>
        /// <param name="contenu">ce que l'élève vient de dire (transcription).</param>
        /// <param name="dernierProfLe">heure (UTC) d'enregistrement de la dernière réponse du professeur.</param>
        /// <param name="maintenant">heure (UTC) d'arrivée du message.</param>
        public static bool CommenceAvantLaReponse(string? contenu, DateTime dernierProfLe, DateTime maintenant)
        {
            var texte = (contenu ?? string.Empty).Trim();
            if (texte.Length == 0) return false;

            var ecart = maintenant - dernierProfLe;
            if (ecart < TimeSpan.Zero || ecart > Plafond) return false;

            var parole = TimeSpan.FromSeconds(texte.Length / CaracteresParSeconde);
            return ecart < parole + Marge;
        }

        /// <summary>
        /// Le fait à poser au tour, ou null.
        /// </summary>
        /// <param name="ditAuMicro">le message vient de la reconnaissance vocale (un texte tapé prend du temps : jamais concerné).</param>
        /// <param name="historique">l'historique AVANT le message de l'élève (rôle, contenu, date UTC), dans l'ordre.</param>
        /// <param name="contenu">le message de l'élève.</param>
        /// <param name="maintenant">heure (UTC) d'arrivée du message.</param>
        public static string? Fait(
            bool ditAuMicro,
            IReadOnlyList<(string Role, string? Contenu, DateTime Le)> historique,
            string? contenu,
            DateTime maintenant)
        {
            if (!ditAuMicro || historique.Count < 2) return null;

            var dernier = historique[^1];
            if (dernier.Role != "assistant") return null;
            if (!CommenceAvantLaReponse(contenu, dernier.Le, maintenant)) return null;

            // Le morceau d'avant : le dernier message de l'élève, juste avant cette réponse.
            var avant = historique[^2];
            if (avant.Role != "user" || string.IsNullOrWhiteSpace(avant.Contenu)) return null;

            var secondes = Math.Max(0, (int)Math.Round((maintenant - dernier.Le).TotalSeconds));

            return $"[DIT PENDANT QUE TU RÉPONDAIS : ce message est arrivé {secondes} s après ta dernière réponse. "
                + "L'élève avait commencé à parler AVANT de pouvoir l'entendre (sa voix a pu couper la tienne). "
                + $"C'est la SUITE de son message précédent (« {Extrait(avant.Contenu)} »), pas une réponse à ta "
                + "dernière question. Réponds à ses deux messages pris ensemble ; si ta dernière question tient "
                + "toujours, repose-la en une phrase, sans lui reprocher de t'avoir coupé la parole.]";
        }

        private static string Extrait(string? texte)
        {
            var propre = (texte ?? string.Empty).Replace('\n', ' ').Trim();
            return propre.Length <= 80 ? propre : propre[..80].TrimEnd() + "…";
        }
    }
}
