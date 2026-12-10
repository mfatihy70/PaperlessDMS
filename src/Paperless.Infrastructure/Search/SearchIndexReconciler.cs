using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Paperless.Application.Abstractions;

namespace Paperless.Infrastructure.Search;

/// <summary>Erkennt einen verlorenen oder neu angelegten Suchindex und plant den Wiederaufbau aus PostgreSQL; fehlgeschlagene Zugriffe werden später erneut geprüft.</summary>
public sealed class SearchIndexReconciler(IServiceScopeFactory scopes, IOptions<SearchOptions> options, ILogger<SearchIndexReconciler> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Prüfung des Suchindex-Wiederanlaufs gestartet; Intervall {IntervalSeconds} Sekunden.", options.Value.ReconcileIntervalSeconds);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var identity = await scope.ServiceProvider.GetRequiredService<ISearchIndex>().GetIdentityAsync(stoppingToken);
                var repository = scope.ServiceProvider.GetRequiredService<ISearchRepository>();
                await repository.ReindexAsync(identity, stoppingToken);
                await repository.RecoverUnavailableAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { logger.LogWarning("Suchindex-Wiederanlauf konnte nicht geprüft werden ({FailureType}); die Prüfung wird wiederholt.", exception.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(options.Value.ReconcileIntervalSeconds), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
        logger.LogInformation("Prüfung des Suchindex-Wiederanlaufs beendet.");
    }
}
