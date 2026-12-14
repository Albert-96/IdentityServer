using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace IdentityServer.Infrastructure.Audit;

public sealed class AuditIncidentReporter(AuditDeliveryOptions options, TimeProvider clock,
    ILogger<AuditIncidentReporter> logger)
{
    private int degraded;
    public bool Degraded => Volatile.Read(ref degraded) != 0 || HasPriorIncident();

    private bool HasPriorIncident()
    {
        try
        {
            return Directory.Exists(options.IncidentDirectory) &&
                Directory.EnumerateFiles(options.IncidentDirectory, "audit-*.json").Any();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    public void Report(Guid eventId, string reason)
    {
        Interlocked.Exchange(ref degraded, 1);
        try
        {
            Directory.CreateDirectory(options.IncidentDirectory);
            // Keep a fixed number of durable incident markers during a prolonged outage.
            // The independent operational log still reports each incident.
            var slot = eventId.ToByteArray()[0];
            var path = Path.Combine(options.IncidentDirectory, $"audit-slot-{slot:x2}.json");
            if (!File.Exists(path))
            {
                using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                JsonSerializer.Serialize(output, new { EventId = eventId, Reason = reason, At = clock.GetUtcNow() });
                output.Flush(flushToDisk: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The process health signal remains set even if independent storage is unavailable.
        }

        try
        {
            logger.LogError("Audit delivery incident {AuditEventId}: {AuditIncidentReason}.", eventId, reason);
        }
        catch (AggregateException)
        {
            // Logger failure must not roll back an already authorized business operation.
        }
    }
}
