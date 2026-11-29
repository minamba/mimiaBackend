namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// PAS DE VERDICT SUR UNE PRÉPARATION OÙ L'ENFANT N'A RIEN RÉPONDU.
    ///
    /// Retest #54 d'Adam (21/11/2026, scénario 3), reproduit sur master le
    /// 22/11 : l'enfant prépare un contrôle de sciences (les plantes), sort,
    /// ouvre la préparation d'un AUTRE contrôle de sciences avec son cours
    /// (les animaux), puis sort sans avoir rien répondu. La carte du nouveau
    /// contrôle affiche 60 % « Pas encore prêt » : 60 %, c'est une notion
    /// jugée « en cours » par le professeur (`PretControle.PourcentEtat`).
    /// Deux écrivains l'avaient posé, chacun sur un travail qui n'avait pas eu
    /// lieu :
    /// <list type="bullet">
    /// <item>la conclusion de départ (tour <c>DepartAnticipe</c> du builder),
    /// à qui l'on demande un verdict pour le contrôle de la séance ;</item>
    /// <item>le filet de l'observateur (<c>ConclurePreparationAsync</c>), dont la
    /// « séance » regroupe tous les messages pas encore observés — donc aussi
    /// ceux de la préparation des plantes, quand les deux ont tenu en moins de
    /// dix minutes.</item>
    /// </list>
    /// Et dès le tour d'arrivée, les notions lues dans le cours étaient posées
    /// « travaillées » (25 %, « en cours ») avant toute réponse.
    ///
    /// LA RÈGLE, TENUE PAR LE CODE : une préparation commence à son ouverture
    /// (`DernierePreparationLe`, posée à chaque arrivée par le bouton). Tant que
    /// l'enfant n'a envoyé aucun message depuis, aucun verdict ne s'écrit et
    /// aucune notion n'est « travaillée » ; ce qui a été dit avant appartient à
    /// une autre séance. La consigne de conclusion disait déjà « s'il n'a RIEN
    /// produit, n'écris pas de verdict » : le modèle ne l'a pas tenue.
    ///
    /// PORTÉE GÉNÉRIQUE : tous les professeurs, contrôles ([CONTROLE_PRET],
    /// [CONTROLE_NOTIONS]) et épreuves d'examen ([EXAMEN_PRET], au tour
    /// d'arrivée).
    /// </summary>
    public static class VerdictsDuTour
    {
        /// <summary>
        /// L'enfant a-t-il répondu dans cette préparation ?
        /// </summary>
        /// <param name="tourDArrivee">Le professeur parle en premier : personne n'a encore rien dit.</param>
        /// <param name="tourDeLEleve">Ce tour répond à un message que l'enfant vient d'envoyer.</param>
        /// <param name="preparationOuverteLe">
        /// L'ouverture de la préparation, ou null si on ne la connaît pas — on
        /// ne bloque alors rien (comportement d'avant).
        /// </param>
        /// <param name="messages">Les messages déjà enregistrés (rôle, date).</param>
        public static bool EnfantARepondu(
            bool tourDArrivee, bool tourDeLEleve, DateTime? preparationOuverteLe,
            IEnumerable<(string? Role, DateTime Date)> messages)
        {
            if (tourDArrivee) return false;
            if (tourDeLEleve) return true;
            if (preparationOuverteLe is not DateTime ouverture) return true;

            return messages.Any(m => string.Equals(m.Role, "user", StringComparison.Ordinal) && m.Date >= ouverture);
        }

        /// <summary>
        /// L'ARRIVÉE ROUVRE-T-ELLE LA PRÉPARATION (`DernierePreparationLe`,
        /// `NombrePreparations`) ?
        ///
        /// Un rechargement de page ne la rouvre pas : sa conclusion de départ
        /// arrive après le nouvel accueil et aurait écarté le verdict du travail
        /// fait juste avant. Le serveur reconnaît un rechargement à un retour
        /// moins d'une minute après la sortie (`LectureDesNombres.EstUnRechargement`)
        /// — mais « Quitter » puis « Continuer la préparation » tient aussi dans
        /// cette minute. Signalement #74 v2, conversation 56 : les séances 5 à 9
        /// (retours en 10 à 60 s) n'ont rien rouvert, l'ouverture est restée à
        /// 11:38:10, la séance 9 sans réponse comptait les réponses des séances
        /// d'avant, et le mot de la séance 8 passait pour un mot du jour.
        ///
        /// L'écran, lui, sait : « Quitter » efface le départ de séance qu'il
        /// garde, un rechargement le garde. Quand il dit « nouvelle séance »,
        /// on rouvre toujours ; sans ce mot (ancien écran), règle d'avant.
        /// </summary>
        public static bool RouvreLaPreparation(
            bool memeSujet, TypeAccueil typeAccueil, TimeSpan? absenceApresSortie, bool nouvelleSeanceSelonLEcran) =>
            nouvelleSeanceSelonLEcran
            || !(memeSujet && Voix.LectureDesNombres.EstUnRechargement(typeAccueil, absenceApresSortie));

        /// <summary>
        /// LE FAIT DU TOUR DE CONCLUSION QUAND L'ENFANT N'A RIEN RÉPONDU DANS
        /// CETTE PRÉPARATION (signalement #74 d'Adam, 23/11/2026).
        ///
        /// Séance « Test · 1 minute » où l'élève n'écrit rien : l'au revoir
        /// disait qu'il « a redonné la formule correctement dès le début de la
        /// séance ». Le tour de conclusion recevait le programme et « TON
        /// VERDICT EST DÛ DANS CE MESSAGE » : le modèle résumait donc une séance
        /// qui n'avait pas eu lieu, avec ce qu'il lisait plus haut dans
        /// l'historique — des séances d'avant, sans date ni frontière.
        ///
        /// Le serveur, lui, sait qu'il n'y a eu aucune réponse (même règle que
        /// le refus du verdict, <see cref="EnfantARepondu"/>) : il le DIT au
        /// lieu de demander un bilan. Vrai par construction, puisqu'il ne part
        /// que dans ce cas.
        /// </summary>
        public const string FaitSeanceSansReponse =
            "[DANS CETTE SÉANCE-CI, L'ÉLÈVE N'A ENCORE RIEN ÉCRIT NI DIT : tout ce que tu lis plus haut "
            + "date de séances précédentes. Ne lui attribue AUCUNE réponse ni AUCUNE réussite "
            + "d'aujourd'hui, et ne fais pas le bilan de la séance. Dis-lui simplement au revoir, avec ce "
            + "que vous ferez la prochaine fois. N'écris ni [RAPPORT], ni [FICHE], ni [CONTROLE_PRET] : "
            + "son dernier verdict reste.]";

        /// <summary>
        /// Les messages qui appartiennent à la préparation ouverte à
        /// <paramref name="preparationOuverteLe"/> — ceux d'avant viennent
        /// d'une autre séance (un autre contrôle, un cours ordinaire). Tous si
        /// la date est inconnue.
        /// </summary>
        public static List<T> DeLaPreparation<T>(
            IEnumerable<T> messages, Func<T, DateTime> date, DateTime? preparationOuverteLe) =>
            preparationOuverteLe is DateTime ouverture
                ? messages.Where(m => date(m) >= ouverture).ToList()
                : messages.ToList();
    }
}
