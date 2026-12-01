using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Domain.Repositories
{
    /// <summary>LES REPÈRES PUBLICITAIRES DES PARENTS (01/12/2026) — voir <see cref="ConversionsMeta"/>.</summary>
    public interface IRepereMetaRepository
    {
        /// <summary>Enregistre (ou remplace) le repère du parent : le plus récent compte.</summary>
        Task EnregistrerAsync(int parentId, string fbp, string? fbc, string navigateur, CancellationToken ct = default);

        Task<RepereMeta?> GetAsync(int parentId, CancellationToken ct = default);

        /// <summary>L'essai a été signalé : il ne le sera plus.</summary>
        Task MarquerEssaiEnvoyeAsync(int parentId, CancellationToken ct = default);

        /// <summary>L'abonnement a été signalé : le repère ne sert plus, il est effacé.</summary>
        Task SupprimerAsync(int parentId, CancellationToken ct = default);

        /// <summary>Efface les repères relevés avant cette date. Rend le nombre effacé.</summary>
        Task<int> PurgerAsync(DateTime releveAvantUtc, CancellationToken ct = default);
    }
}
