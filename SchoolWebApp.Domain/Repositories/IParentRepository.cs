using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Domain.Repositories
{
    public interface IParentRepository
    {
        Task<IEnumerable<Parent>> GetParentsAsync();

        /// <summary>
        /// Les adresses de TOUS les parents, pour une diffusion.
        ///
        /// Seulement les adresses : charger les comptes entiers pour n'en lire
        /// qu'un champ ferait transiter les fiches de toutes les familles.
        /// </summary>
        Task<IReadOnlyList<string>> GetAdressesParentsAsync(CancellationToken ct = default);

        Task<Parent?> GetParentByIdAsync(int id);

        /// <summary>Sert à l'admin, qui pense en adresse et non en identifiant.</summary>
        Task<Parent?> GetParentByMailAsync(string mail);

        /// <summary>
        /// Retrouve le parent à partir du claim `sub` du JWT.
        /// Point d'entrée de toute requête authentifiée.
        /// </summary>
        /// <param name="noterLaVenue">
        /// Vrai seulement quand c'est LE PARENT qui appelle : le jeton d'un
        /// enfant porte le même « sub », et noter sa venue ferait passer le
        /// parent pour présent chaque fois que son enfant travaille.
        /// </param>
        Task<Parent?> GetParentByIdentityUserIdAsync(
            string identityUserId, bool noterLaVenue = false);

        Task<Parent> AddParentAsync(Parent model);

        /// <summary>
        /// CRÉE LA FICHE SI ELLE N'EXISTE PAS, MÊME SI DEUX REQUÊTES ARRIVENT EN MÊME TEMPS (04/12/2026). Juste après la
        /// première connexion, le front envoie plusieurs appels à la fois (repère publicitaire, espace parent…) : tous
        /// cherchent la fiche, ne la trouvent pas, et tentent de la créer. L'index unique sur l'identifiant n'en laisse
        /// passer qu'un ; les autres relisent la fiche créée au lieu de tomber en erreur 500.
        /// <c>Cree</c> = vrai seulement pour l'appel qui a réellement créé la fiche.
        /// </summary>
        Task<(Parent Parent, bool Cree)> AjouterSiAbsentAsync(Parent model);

        Task<Parent?> UpdateParentAsync(Parent model);

        /// <summary>Les adresses en copie (13/12/2026), déjà validées ; faux si le parent n'existe pas.</summary>
        Task<bool> DefinirAdressesCopieAsync(int parentId, IReadOnlyList<string> adresses, CancellationToken ct = default);

        /// <summary>
        /// Les adresses en copie des comptes dont l'adresse est dans la liste (13/12/2026), par adresse du compte EN
        /// MINUSCULES. Seuls les comptes qui en ont figurent dans la réponse.
        /// </summary>
        Task<IReadOnlyDictionary<string, string[]>> GetAdressesCopieParMailAsync(
            IReadOnlyCollection<string> mails, CancellationToken ct = default);

        Task<bool> DeleteParentAsync(int id);

        /// <summary>
        /// Efface le compte et tout ce qui s'y rattache — enfants, cours,
        /// évaluations, comptes rendus, abonnement. Sans retour possible.
        ///
        /// N'efface PAS le compte d'identité, qui vit dans une autre base :
        /// c'est au serveur d'identité de le faire, et l'appelant doit le lui
        /// demander ensuite.
        /// </summary>
        Task<bool> SupprimerCompteAsync(int parentId, CancellationToken ct = default);

        /// <summary>Note que ce parent a vu le tutoriel. La première date reste.</summary>
        Task MarquerTutorielVuAsync(int parentId, CancellationToken ct = default);

        /// <summary>Note que ce parent a vu le tutoriel de la fiche. La première date reste.</summary>
        Task MarquerTutorielFicheVuAsync(int parentId, CancellationToken ct = default);
        Task MarquerTutorielEnfantsVuAsync(int parentId, CancellationToken ct = default);

        /// <summary>Note la version des conditions générales que ce parent accepte, et quand.</summary>
        Task AccepterConditionsAsync(int parentId, string version, DateTime le, CancellationToken ct = default);

        /// <summary>Note que ce parent consent, de lui-même, à recevoir les offres par email. Un consentement déjà donné garde sa date.</summary>
        Task ConsentirOffresEmailAsync(int parentId, DateTime le, string source, CancellationToken ct = default);

        /// <summary>
        /// Retient le client Stripe créé pour ce parent, à sa première visite
        /// de la caisse.
        /// </summary>
        Task EnregistrerClientStripeAsync(
            int parentId, string clientId, CancellationToken ct = default);

        /// <summary>
        /// Le parent derrière un client Stripe. C'est le chemin de retour des
        /// webhooks : un événement Stripe ne cite que ses propres identifiants.
        /// </summary>
        Task<Parent?> GetParentParClientStripeAsync(
            string clientId, CancellationToken ct = default);
    }
}
