using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Domain.Repositories
{
    /// <summary>
    /// Qui reçoit les courriels automatiques, ce qui est déjà parti, et qui
    /// s'est désabonné.
    ///
    /// CHAQUE REQUÊTE DE DESTINATAIRES ÉCARTE D'ELLE-MÊME les adresses bannies,
    /// les parents désabonnés de la catégorie et ceux qui ont déjà reçu le
    /// courriel : l'appelant n'a aucun filtre à se rappeler.
    /// </summary>
    public interface IEnvoiAutomatiqueRepository
    {
        /// <summary>
        /// Les essais qui se terminent dans la fenêtre [debut, fin), pas encore
        /// remplacés par une formule payante et pas encore prévenus.
        /// </summary>
        Task<IReadOnlyList<DestinataireAutomatique>> GetEssaisExpirantAsync(
            DateTime debutUtc, DateTime finUtc, DateTime maintenantUtc, int limite, CancellationToken ct = default);

        /// <summary>
        /// LE PARENT À QUI « TEMPS ÉPUISÉ » PEUT PARTIR (Min's, 05/12/2026) : joignable (adresse, pas banni), sans formule
        /// payante en cours, et qui n'a encore reçu ni « temps épuisé » ni « Période d’essai » (un seul courriel de fin
        /// d'essai par parent). Null sinon. `AbonnementId` = son essai.
        /// </summary>
        Task<DestinataireAutomatique?> GetEssaiTempsEpuiseAsync(int parentId, CancellationToken ct = default);

        /// <summary>
        /// LA CIBLE « ESSAI PAS ENCORE COMMENCÉ » (07/12/2026, même définition que `outils/cible.sh`) : parent joignable,
        /// non administrateur, inscrit dans la fenêtre, avec un essai Actif, non expiré, pas en pause ; aucune conversation
        /// pour aucun de ses enfants et pas une seconde consommée ; ni formule payante en cours, ni désabonnement, ni compte
        /// de test (adresse de <paramref name="adressesExclues"/> ou enfant « Test »). Avec, pour chacun, le nombre de
        /// courriels de cette relance déjà reçus (journal des mails, par leurs <paramref name="objets"/>) et le dernier.
        /// </summary>
        Task<IReadOnlyList<CandidatEssaiNonCommence>> GetEssaiNonCommenceAsync(
            DateTime inscritDepuisUtc, DateTime inscritAvantUtc, IReadOnlyCollection<string> objets,
            IReadOnlyCollection<string> adressesExclues, DateTime maintenantUtc, CancellationToken ct = default);

        /// <summary>
        /// LA DEMANDE D'AVIS APRÈS 1 H DE COURS (08/12/2026, voir `DemandeAvis1h`) : parents joignables pour les demandes
        /// d'avis (adresse, pas banni, pas désabonné des avis), non administrateurs, hors comptes de test, dont les enfants
        /// ont consommé ensemble au moins 3 600 s, avec une période en cours, sans avis ni heure offerte, sans trace de cet
        /// envoi au journal (y compris « antérieur ») ni du modèle manuel dans le journal des mails. Les plus anciens d'abord.
        /// </summary>
        Task<IReadOnlyList<DestinataireAutomatique>> GetDemandeAvis1hAsync(
            IReadOnlyCollection<string> adressesExclues, IReadOnlyCollection<int> parentsExclus, DateTime maintenantUtc,
            int limite, CancellationToken ct = default);

        /// <summary>
        /// Les parents inscrits dans la fenêtre donnée, qui ont eu un essai,
        /// n'ont laissé aucun avis et n'ont jamais reçu cette demande.
        /// </summary>
        Task<IReadOnlyList<DestinataireAutomatique>> GetAvisEssaiAsync(
            DateTime inscritApresUtc, DateTime inscritAvantUtc, int limite, CancellationToken ct = default);

        /// <summary>
        /// Les parents abonnés à une formule payante, sans avis, à qui aucune
        /// demande d'avis n'est partie depuis <paramref name="depuisUtc"/>.
        /// </summary>
        Task<IReadOnlyList<DestinataireAutomatique>> GetAvisGeneralAsync(
            DateTime depuisUtc, int limite, CancellationToken ct = default);

        /// <summary>
        /// Les parents d'une OFFRE envoyée à tous (« Offres et promotions ») : ceux qui ont une adresse, non bannie, et
        /// qui ont CONSENTI aux offres par email (19/11/2026). Voir `ModeDiffusion.Offres`.
        /// </summary>
        Task<IReadOnlyList<DestinataireAutomatique>> GetDestinatairesOffresAsync(CancellationToken ct = default);

        /// <summary>
        /// Les parents d'un « Message de diffusion » (information, 20/11/2026) : TOUS ceux qui ont une adresse non
        /// bannie, qu'ils aient consenti aux offres ou non, une adresse comptée une fois. Voir `ModeDiffusion.Information`.
        /// </summary>
        Task<IReadOnlyList<DestinataireAutomatique>> GetDestinatairesInformationAsync(CancellationToken ct = default);

        /// <summary>La liste d'un mode de diffusion (`ModeDiffusion`) : la même pour le décompte de l'écran et pour l'envoi.</summary>
        Task<IReadOnlyList<DestinataireAutomatique>> GetDestinatairesAsync(string mode, CancellationToken ct = default);

        /// <summary>
        /// La liste d'un mode de diffusion RESTREINTE À DES GROUPES (`SegmentDiffusion`, 04/12/2026) : un parent y est
        /// s'il appartient à au moins un groupe. Liste de groupes vide : la même chose que `GetDestinatairesAsync(mode)`.
        /// Un groupe inconnu ne compte personne.
        /// </summary>
        Task<IReadOnlyList<DestinataireAutomatique>> GetDestinatairesAsync(
            string mode, IReadOnlyCollection<string> segments, DateTime maintenantUtc, CancellationToken ct = default);

        /// <summary>
        /// Les parents (joignables) d'au moins un des groupes : sert à restreindre un courriel relié à une règle
        /// (`CodeModeleMail.SeRestreintParGroupes`, 04/12/2026).
        /// </summary>
        Task<HashSet<int>> GetParentsDesGroupesAsync(
            IReadOnlyCollection<string> segments, DateTime maintenantUtc, CancellationToken ct = default);

        /// <summary>Les groupes proposés à l'écran (formules payantes actives, puis les groupes fixes), avec leur décompte pour ce mode.</summary>
        Task<IReadOnlyList<GroupeDiffusion>> GetGroupesDiffusionAsync(
            string mode, DateTime maintenantUtc, CancellationToken ct = default);

        /// <summary>
        /// Les parents d'une cible (`CibleEnvoi`, 17/10/2026), joignables et non
        /// désabonnés de la catégorie (pour les offres : ayant consenti) ; une
        /// adresse sur deux comptes ne compte qu'une fois. Catégorie nulle (un
        /// courriel d'information créé depuis l'écran) : toute la cible joignable.
        /// </summary>
        Task<IReadOnlyList<DestinataireAutomatique>> GetDestinatairesCibleAsync(
            string cible, string? categorie, DateTime maintenantUtc, CancellationToken ct = default);

        /// <summary>
        /// Le parent de cette adresse, s'il est joignable pour la catégorie (pour les offres : s'il a CONSENTI) ; nul
        /// sinon — adresse inconnue, bannie, ou parent non consentant (19/11/2026, envoi individuel d'une offre).
        /// </summary>
        Task<DestinataireAutomatique?> GetDestinataireParMailAsync(
            string mail, string categorie, CancellationToken ct = default);

        /// <summary>
        /// Réserve un envoi AVANT de le faire. Nul si la clé est déjà prise :
        /// ce courriel est déjà parti à ce parent.
        /// </summary>
        Task<int?> ReserverAsync(
            string codeModele, int parentId, string? cle, DateTime occurrenceUtc, CancellationToken ct = default);

        Task MarquerAsync(int id, string statut, CancellationToken ct = default);

        /// <summary>
        /// L'ENVOI A ÉCHOUÉ : la ligne passe en Echec ET rend sa clé (elle sort de l'index unique), pour qu'un nouvel essai
        /// puisse la réserver. Le journal garde la trace de l'échec.
        /// </summary>
        Task LibererApresEchecAsync(int id, CancellationToken ct = default);

        /// <summary>Pour les offres (catégorie commerciale) : vrai tant que le parent n'a pas consenti.</summary>
        Task<bool> EstDesabonneAsync(int parentId, string categorie, CancellationToken ct = default);

        /// <summary>Idempotent : désabonner deux fois ne fait rien de plus. Pour les offres : retire le consentement, daté.</summary>
        /// <param name="source">Où le parent a fait ce geste (`SourceConsentement`) : gardé pour les offres.</param>
        /// <returns>
        /// VRAI SEULEMENT SI CE GESTE A CHANGÉ QUELQUE CHOSE (20/11/2026, revue d'Omar) : pour les offres, un consentement
        /// réellement en vigueur vient d'être retiré ; pour les autres catégories, le parent vient d'être désabonné. Faux
        /// pour un parent qui ne recevait déjà plus rien — c'est ce qui décide du jeton d'annulation.
        /// </returns>
        Task<bool> DesabonnerAsync(int parentId, string categorie, string source, CancellationToken ct = default);

        /// <summary>Pour les offres : donne le consentement, daté (geste du parent lui-même).</summary>
        /// <param name="source">Où le parent a fait ce geste (`SourceConsentement`) : gardé pour les offres.</param>
        Task ReabonnerAsync(int parentId, string categorie, string source, CancellationToken ct = default);

        /// <summary>
        /// L'ACCUEIL (13/12/2026) : les parents créés dans la fenêtre, jamais accueillis, avec leur nombre d'enfants. Avec
        /// `seulParentId`, la même règle relue pour UN parent juste avant l'envoi (null = la condition n'est plus vraie).
        /// </summary>
        Task<IReadOnlyList<CandidatBienvenue>> GetBienvenueAsync(
            DateTime creeDepuisUtc, DateTime creeAvantUtc, IReadOnlyCollection<string> adressesExclues, int limite,
            int? seulParentId = null, CancellationToken ct = default);

        /// <summary>
        /// REVÉRIFICATION JUSTE AVANT L'ENVOI (13/12/2026, oui 7231 point 2) : la règle « essai pas encore commencé » relue
        /// pour UN parent (null = il n'y répond plus : un enfant a fait un cours, il s'est abonné, désinscrit…).
        /// </summary>
        Task<CandidatEssaiNonCommence?> RelireEssaiNonCommenceAsync(
            int parentId, DateTime inscritDepuisUtc, DateTime inscritAvantUtc, IReadOnlyCollection<string> objets,
            IReadOnlyCollection<string> adressesExclues, DateTime maintenantUtc, CancellationToken ct = default);

        /// <summary>La règle de la demande d'avis après 1 h relue pour UN parent juste avant l'envoi.</summary>
        Task<bool> RelireDemandeAvis1hAsync(
            int parentId, IReadOnlyCollection<string> adressesExclues, IReadOnlyCollection<int> parentsExclus,
            DateTime maintenantUtc, CancellationToken ct = default);

        /// <summary>Les courriels reçus par ce parent (fiche ou adresse) depuis cette date, copies exclues : pour le plafond.</summary>
        Task<IReadOnlyList<(DateTime DateEnvoiUtc, string Gabarit, string Sujet)>> GetMailsRecusAsync(
            int parentId, string mail, DateTime depuisUtc, CancellationToken ct = default);

        /// <summary>
        /// Les courriels reçus par ces parents (fiches ou adresses) : ceux depuis `depuisUtc`, et — quelle que soit la date —
        /// ceux dont l'objet commence par `prefixeObjet` (déjà reçu ce modèle). Copies exclues.
        /// </summary>
        Task<IReadOnlyList<MailRecu>> GetMailsRecusParParentsAsync(
            IReadOnlyCollection<int> parentIds, IReadOnlyCollection<string> mails, DateTime depuisUtc, string? prefixeObjet,
            CancellationToken ct = default);
    }
}
