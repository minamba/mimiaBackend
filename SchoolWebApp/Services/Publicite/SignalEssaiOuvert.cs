using SchoolWebApp.Domain.Services;

namespace SchoolWebApp.Api.Services.Publicite
{
    /// <summary>
    /// Voir <see cref="ISignalEssaiOuvert"/> : l'essai ouvert par <c>ParentService</c> passe par le MÊME
    /// <see cref="IConversionsMetaService.EssaiOuvertAsync"/> que le repère et <c>/abonnements/essai</c> (repère exigé,
    /// une seule fois par parent grâce à <c>EssaiEnvoyeLe</c>, event_id <c>essai-{id}</c>).
    /// </summary>
    public sealed class SignalEssaiOuvert : ISignalEssaiOuvert
    {
        private readonly IConversionsMetaService _conversions;

        public SignalEssaiOuvert(IConversionsMetaService conversions) => _conversions = conversions;

        public Task EssaiOuvertAsync(int parentId, CancellationToken ct = default) =>
            _conversions.EssaiOuvertAsync(parentId, ct);
    }
}
