using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Domain.Repositories
{
    /// <summary>Codes promo et parrainage — Camara, le 05/12/2026.</summary>
    public interface ICodesPromoRepository
    {
        // ---- Codes promo -------------------------------------------------

        Task<IReadOnlyList<CodePromoInfo>> ListerAsync(CancellationToken ct = default);

        /// <summary>Le code tel que tapé (casse et espaces ignorés), ou null.</summary>
        Task<CodePromoInfo?> TrouverAsync(string code, CancellationToken ct = default);

        Task<CodePromoInfo?> GetAsync(int id, CancellationToken ct = default);

        /// <summary>Null si le texte du code est déjà pris (par un autre code promo).</summary>
        Task<CodePromoInfo?> EnregistrerAsync(CodePromoInfo code, CancellationToken ct = default);

        Task<bool> SupprimerAsync(int id, CancellationToken ct = default);

        Task<bool> DejaUtiliseAsync(int codePromoId, int parentId, CancellationToken ct = default);

        /// <summary>Le parent est-il en essai : un essai ouvert, aucune formule payante en cours (groupe « essai »).</summary>
        Task<bool> EstEnEssaiAsync(int parentId, CancellationToken ct = default);

        /// <summary>Idempotente : faux si l'utilisation était déjà inscrite.</summary>
        Task<bool> InscrireUtilisationAsync(int codePromoId, int parentId, CancellationToken ct = default);

        // ---- Parrainage --------------------------------------------------

        /// <summary>Le code de parrainage du parent, créé à la première demande.</summary>
        Task<string> CodeDeParrainageAsync(int parentId, string prenom, CancellationToken ct = default);

        /// <summary>Le code de parrainage du parent s'il existe déjà, sinon null — ne crée RIEN (« Voir comme le parent »).</summary>
        Task<string?> CodeDeParrainageExistantAsync(int parentId, CancellationToken ct = default);

        /// <summary>Le parent qui porte ce code de parrainage, ou null.</summary>
        Task<int?> ParrainDuCodeAsync(string code, CancellationToken ct = default);

        /// <summary>Vrai si un texte est déjà un code de parrainage (un code promo ne peut pas le prendre).</summary>
        Task<bool> EstUnCodeDeParrainageAsync(string code, CancellationToken ct = default);

        Task<bool> EstDejaParraineAsync(int filleulId, CancellationToken ct = default);

        /// <summary>Null si ce filleul avait déjà un parrainage (rejeu du webhook).</summary>
        Task<ParrainageInfo?> CreerParrainageAsync(
            int parrainId, int filleulId, int pourcentageFilleul, int pourcentageParrain, DateTime maintenant,
            CancellationToken ct = default);

        /// <summary>Les parrainages dont la remise n'est pas encore entièrement posée, du plus ancien au plus récent.</summary>
        Task<IReadOnlyList<ParrainageInfo>> ReductionsEnAttenteAsync(int parrainId, CancellationToken ct = default);

        /// <summary>Retire <paramref name="pourcentage"/> points des remises en attente, les plus anciennes d'abord.</summary>
        Task ConsommerAsync(int parrainId, int pourcentage, CancellationToken ct = default);

        /// <summary>
        /// Remet <paramref name="points"/> points EN ATTENTE (inverse de <see cref="ConsommerAsync"/>), les parrainages
        /// les plus récents d'abord, sans dépasser le pourcentage d'origine de chaque ligne. Rend les points qui n'ont
        /// trouvé aucune place (0 dans le cas normal).
        /// </summary>
        Task<int> RendreAsync(int parrainId, int points, CancellationToken ct = default);

        Task<IReadOnlyList<ParrainageInfo>> ParrainagesDuParrainAsync(int parrainId, CancellationToken ct = default);

        Task<IReadOnlyList<ParrainageInfo>> TousLesParrainagesAsync(CancellationToken ct = default);
    }
}
