using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Paperless.Infrastructure.Persistence;

/// <summary>Wendet ausstehende Migrationen vor Arbeitsbeginn an. Ein unbekanntes oder nicht erreichbares Schema darf nicht stillschweigend übergangen werden.</summary>
public sealed class DatabaseInitializer(PaperlessDbContext database, ILogger<DatabaseInitializer>? logger = null) : IDatabaseInitializer
{
    private readonly ILogger<DatabaseInitializer> _logger = logger ?? NullLogger<DatabaseInitializer>.Instance;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Datenbankschema wird geprüft; ausstehende Migrationen werden angewendet.");
        try
        {
            await database.Database.MigrateAsync(cancellationToken);
            _logger.LogInformation("Datenbank ist bereit; alle ausstehenden Migrationen sind angewendet.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("Datenbankinitialisierung wurde abgebrochen.");
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError("Datenbankinitialisierung fehlgeschlagen ({FailureType}); die Anwendung startet nicht mit ungeprüftem Schema.", exception.GetType().Name);
            throw;
        }
    }
}
