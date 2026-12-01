using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Workers
{
    /// <summary>
    /// LES REPÈRES PUBLICITAIRES NE TRAÎNENT PAS (01/12/2026) — voir <see cref="ConversionsMeta"/>. Un parent qui ne s'est
    /// pas abonné dans les 90 jours : son repère est effacé. Balayage quotidien.
    /// </summary>
    public class PurgeReperesMetaWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<PurgeReperesMetaWorker> _logger;

        public PurgeReperesMetaWorker(IServiceScopeFactory scopes, ILogger<PurgeReperesMetaWorker> logger)
        {
            _scopes = scopes;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(7), ct);

                while (!ct.IsCancellationRequested)
                {
                    await BalayerAsync(ct);
                    await Task.Delay(TimeSpan.FromDays(1), ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
            }
        }

        private async Task BalayerAsync(CancellationToken ct)
        {
            try
            {
                using var portee = _scopes.CreateScope();
                var effaces = await portee.ServiceProvider.GetRequiredService<IRepereMetaRepository>()
                    .PurgerAsync(DateTime.UtcNow - ConversionsMeta.DureeConservation, ct);

                if (effaces > 0) _logger.LogInformation("{Nombre} repere(s) publicitaire(s) de plus de 90 jours efface(s).", effaces);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Purge des reperes publicitaires interrompue.");
            }
        }
    }
}
