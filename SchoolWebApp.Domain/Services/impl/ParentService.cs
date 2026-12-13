using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Domain.Services.impl
{
    public class ParentService : IParentService
    {
        private readonly IParentRepository _parentRepository;
        private readonly IAbonnementRepository? _abonnements;
        private readonly Microsoft.Extensions.Logging.ILogger<ParentService>? _logger;
        private readonly ISignalEssaiOuvert? _signalEssai;

        public ParentService(
            IParentRepository parentRepository,
            IAbonnementRepository? abonnements = null,
            Microsoft.Extensions.Logging.ILogger<ParentService>? logger = null,
            ISignalEssaiOuvert? signalEssai = null)
        {
            _parentRepository = parentRepository ?? throw new ArgumentNullException(nameof(parentRepository));
            _abonnements = abonnements;
            _logger = logger;
            _signalEssai = signalEssai;
        }

        public Task<IEnumerable<Parent>> GetParentsAsync() =>
            _parentRepository.GetParentsAsync();

        public Task<Parent?> GetParentByIdAsync(int id) =>
            _parentRepository.GetParentByIdAsync(id);

        public Task<Parent?> GetParentByMailAsync(string mail) =>
            _parentRepository.GetParentByMailAsync(mail);

        public Task<Parent?> GetParentByIdentityUserIdAsync(string identityUserId) =>
            _parentRepository.GetParentByIdentityUserIdAsync(identityUserId);

        public async Task<Parent> GetOrCreateAsync(
            string identityUserId, string? mail, string? prenom, string? nom,
            bool noterLaVenue = false)
        {
            if (string.IsNullOrWhiteSpace(identityUserId))
            {
                throw new ArgumentException("L'identifiant utilisateur est obligatoire.", nameof(identityUserId));
            }

            var existant = await _parentRepository.GetParentByIdentityUserIdAsync(identityUserId, noterLaVenue);
            if (existant is not null)
            {
                return existant;
            }

            // DEUX APPELS SIMULTANÉS À LA PREMIÈRE CONNEXION (04/12/2026) : celui qui perd la course relit la fiche créée
            // par l'autre (au lieu d'une erreur 500 qui faisait perdre le repère publicitaire), et n'ouvre pas d'essai.
            var (cree, nouvelle) = await _parentRepository.AjouterSiAbsentAsync(new Parent
            {
                IdentityUserId = identityUserId,
                Mail = mail,
                Prenom = prenom,
                Nom = nom,
                DateCreation = DateTime.UtcNow
            });
            if (!nouvelle) return cree;

            // L'ESSAI S'OUVRE AVEC LE COMPTE — Camara, le 16/10/2026 : « quand un
            // parent clique sur Commencer gratuitement et crée un compte, ça ouvre
            // son essai directement ? ». Pas toujours : l'intention voyageait
            // dans l'onglet (`essaiVise`, sessionStorage), et l'inscription
            // passe par un lien de confirmation reçu par courriel — ouvert dans
            // un AUTRE onglet, voire sur le téléphone, où l'intention n'existe
            // pas. Le compte arrivait sans essai.
            //
            // Ouvert ici, à la naissance de la fiche, il ne dépend plus d'aucun
            // onglet. Mêmes gardes que partout (`SouscrireAsync`) : essais fermés
            // dans les Modes, ou adresse qui a déjà eu le sien, et il ne s'ouvre
            // pas. Un parent venu payer une formule le remplace en souscrivant.
            // Un échec ne bloque pas la connexion.
            if (_abonnements is not null)
            {
                try
                {
                    var etat = await _abonnements.OuvrirEssaiAsync(cree.Id);

                    // L'ESSAI REFUSÉ LAISSE UNE TRACE (30/11/2026) : un parent inscrit par Google sans essai, et rien dans
                    // les logs pour dire pourquoi. `docker logs mimia | grep -i essai`.
                    if (etat is null || !etat.EstEssai)
                    {
                        var raison = await _abonnements.RaisonEssaiRefuseAsync(cree.Id);
                        if (raison is not null)
                        {
                            Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(_logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ParentService>.Instance,
                                "Essai non ouvert pour le parent {ParentId} : {Raison}.", cree.Id, raison);
                        }
                    }
                    else
                    {
                        Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(_logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ParentService>.Instance,
                            "Essai ouvert pour le nouveau parent {ParentId}.", cree.Id);
                        await SignalerEssaiAsync(cree.Id);
                    }
                }
                catch (Exception ex)
                {
                    // Le compte existe ; l'essai reste à prendre sur les tarifs.
                    Microsoft.Extensions.Logging.LoggerExtensions.LogError(_logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ParentService>.Instance,
                        ex, "Ouverture de l'essai en echec pour le parent {ParentId}.", cree.Id);
                }
            }

            return cree;
        }

        /// <summary>
        /// COURSE REPÈRE / ESSAI (06/12/2026) : voir <see cref="ISignalEssaiOuvert"/>. L'essai est déjà enregistré ; si le
        /// repère publicitaire l'a précédé, c'est ici que part le StartTrial. Jamais bloquant : la connexion du parent ne
        /// dépend pas de Meta (même un délai dépassé de l'appel Graph est avalé).
        /// </summary>
        private async Task SignalerEssaiAsync(int parentId)
        {
            if (_signalEssai is null) return;
            try
            {
                await _signalEssai.EssaiOuvertAsync(parentId);
            }
            catch (Exception ex)
            {
                Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(_logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ParentService>.Instance,
                    ex, "Signal de l'essai ouvert en echec (parent {ParentId}).", parentId);
            }
        }

        public Task<Parent> AddParentAsync(Parent model) =>
            _parentRepository.AddParentAsync(model);

        public Task MarquerTutorielVuAsync(int parentId, CancellationToken ct = default) =>
            _parentRepository.MarquerTutorielVuAsync(parentId, ct);

        public Task MarquerTutorielFicheVuAsync(int parentId, CancellationToken ct = default) =>
            _parentRepository.MarquerTutorielFicheVuAsync(parentId, ct);

        public Task MarquerTutorielEnfantsVuAsync(int parentId, CancellationToken ct = default) =>
            _parentRepository.MarquerTutorielEnfantsVuAsync(parentId, ct);

        public Task AccepterConditionsAsync(int parentId, string version, DateTime le, CancellationToken ct = default) =>
            _parentRepository.AccepterConditionsAsync(parentId, version, le, ct);

        public Task ConsentirOffresEmailAsync(int parentId, DateTime le, string source, CancellationToken ct = default) =>
            _parentRepository.ConsentirOffresEmailAsync(parentId, le, source, ct);

        public Task<Parent?> UpdateParentAsync(Parent model) =>
            _parentRepository.UpdateParentAsync(model);

        public Task<bool> DefinirAdressesCopieAsync(int parentId, IReadOnlyList<string> adresses, CancellationToken ct = default) =>
            _parentRepository.DefinirAdressesCopieAsync(parentId, adresses, ct);

        public Task<bool> DeleteParentAsync(int id) =>
            _parentRepository.DeleteParentAsync(id);
    }
}
