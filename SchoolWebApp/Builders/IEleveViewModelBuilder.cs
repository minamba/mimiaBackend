using SchoolWebApp.Api.Request;
using SchoolWebApp.Api.ViewModels;

namespace SchoolWebApp.Api.Builders
{
    public interface IEleveViewModelBuilder
    {
        /// <summary>Les profils enfants du parent authentifié.</summary>
        Task<IEnumerable<EleveViewModel>> GetElevesAsync();

        /// <summary>Null si l'élève n'existe pas ou n'appartient pas au parent authentifié.</summary>
        Task<EleveViewModel?> GetEleveByIdAsync(int id);

        /// <summary>
        /// Les matières qui figurent à l emploi du temps de CET élève.
        /// Null si l élève n existe pas ou n appartient pas au parent.
        /// </summary>
        Task<IEnumerable<MatiereViewModel>?> GetMatieresDeLEleveAsync(int id);

        /// <summary>
        /// Crée le profil d'un enfant pour le parent connecté — ou, depuis
        /// l'administration, pour le parent `parentId` (16/10/2026).
        /// Null si le niveau scolaire fourni n'existe pas.
        /// </summary>
        Task<EleveViewModel?> AddEleveAsync(EleveRequest model, int? parentId = null);

        /// <summary>
        /// Modifie le profil d'un enfant du parent connecté — ou, depuis l'administration, d'un enfant du parent
        /// `parentId` (05/12/2026 : « que la modification d'un enfant dans l'admin soit comme dans la vue parent »).
        /// </summary>
        Task<EleveViewModel?> UpdateEleveAsync(EleveRequest model, int? parentId = null);

        /// <summary>
        /// L'ADMINISTRATION : le profil complet d'un enfant, le même que celui que lit son parent (langues, filière,
        /// établissement, besoins). Null si l'enfant n'existe pas.
        /// </summary>
        Task<EleveViewModel?> GetEleveAdminAsync(int id);

        /// <summary>Les profils retirés, restaurables.</summary>
        Task<IEnumerable<EleveViewModel>> GetArchivesAsync();

        /// <summary>Retire le profil des listes et du quota, sans rien effacer.</summary>
        Task<bool> ArchiverEleveAsync(int id);

        /// <summary>Remet un profil retiré parmi les enfants actifs.</summary>
        Task<bool> RestaurerEleveAsync(int id);

        /// <summary>Efface l'identité et tout l'historique. Irréversible.</summary>
        Task<bool> AnonymiserEleveAsync(int id);
    }
}
