namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// Ce que le CODE sait d'une dictée reprise, et que le professeur se trompait à deviner — retest KO #58 d'Adam,
    /// le 22/11/2026 (reprise d'une dictée en attente) :
    /// - « on reprend ta dictée d'avant-hier » pour une dictée faite le jour même : le rappel ne donnait que
    ///   « depuis le 22/11 », et le modèle a calculé l'écart de tête ;
    /// - « Regarde l'erreur numéro 1 au tableau » devant un tableau qui ne numérotait rien : quand la copie est trop
    ///   loin du texte, <see cref="EcartsDictee.Marqueur"/> ne rend aucune liste, mais rien ne le lui disait.
    /// Même leçon que les verdicts : un fait calculé au tour vaut mieux qu'un calcul laissé au modèle.
    /// </summary>
    public static class RappelDictee
    {
        /// <summary>
        /// Quand la dictée a été faite, dit comme on le dit à un enfant, en heure de France : « aujourd'hui, plus tôt
        /// dans la journée », « hier », « avant-hier », sinon « le JJ/MM ».
        /// </summary>
        public static string Quand(DateTime creationUtc, DateTime maintenantUtc)
        {
            var jours = (HeureFrance.Locale(maintenantUtc).Date - HeureFrance.Locale(creationUtc).Date).Days;

            return jours switch
            {
                <= 0 => "aujourd'hui, plus tôt dans la journée",
                1 => "hier",
                2 => "avant-hier",
                _ => $"le {HeureFrance.Locale(creationUtc):dd/MM}",
            };
        }

        /// <summary>La phrase du rappel qui donne la date, avec ce qu'il doit en dire.</summary>
        public static string FaitDeDate(DateTime creationUtc, DateTime maintenantUtc)
        {
            var quand = Quand(creationUtc, maintenantUtc);
            return $"[Cette dictée a été faite {quand} (le {HeureFrance.Locale(creationUtc):dd/MM}), calculé par "
                + $"l'application. Si tu dis quand elle a eu lieu, dis « {quand} » — jamais un autre jour.]";
        }

        /// <summary>
        /// Le fait quand le tableau ne numérote AUCUNE erreur : sans lui, le professeur cite « l'erreur numéro 1 »
        /// (la consigne de la copie au clavier le lui demande) devant un tableau sans numéro.
        /// </summary>
        public static bool TableauSansNumeros(string? dicte, string? copie) =>
            !string.IsNullOrWhiteSpace(dicte) && !string.IsNullOrWhiteSpace(copie)
            // null = copie pas comparable (moins de 30 % des mots dictés retrouvés, même seuil que le front
            // `comparerDictee`) ; une liste VIDE = copie juste, rien à numéroter mais rien d'« éloigné » non plus.
            && EcartsDictee.Calculer(dicte, copie) is null;

        public const string SansNumeros =
            "[Vérifié par l'application : le tableau NE NUMÉROTE AUCUNE ERREUR pour cette dictée (sa copie est trop "
            + "éloignée du texte pour être comparée mot à mot). Ne parle d'aucun numéro — pas d'« erreur numéro 1 » — : "
            + "désigne chaque mot par lui-même.]";
    }
}
