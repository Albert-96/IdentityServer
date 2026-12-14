using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using IdentityServer.Domain.Audit;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Audit;

public sealed class AuditSpoolDelivery(CatalogDbContext database, AuditDeliveryOptions options,
    AuditIncidentReporter incidents, TimeProvider clock, HttpClient client)
{
    public async Task DispatchAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (options.SettledEvidenceRetentionDays is { } days)
        {
            var cutoff = now.AddDays(-Math.Min(days, (now - DateTimeOffset.MinValue).TotalDays));
            var completed = await database.AuditSpool.Where(row =>
                    row.State == AuditSpoolState.Accepted && row.AttemptedAt < cutoff ||
                    row.State == AuditSpoolState.Reconciled && row.ReconciledAt < cutoff)
                .OrderBy(row => row.ReceivedAt).ThenBy(row => row.EventId)
                .Select(row => row.EventId).Take(100).ToListAsync(cancellationToken);
            await database.AuditSpool.Where(row => completed.Contains(row.EventId)).ExecuteDeleteAsync(cancellationToken);
        }

        var abandonedBefore = now.AddMinutes(-2);
        var abandoned = await database.AuditSpool.Where(row => row.State == AuditSpoolState.Sending &&
                row.AttemptedAt < abandonedBefore).OrderBy(row => row.AttemptedAt).Select(row => row.BatchId)
            .Take(25).ToListAsync(cancellationToken);
        foreach (var batch in abandoned.OfType<Guid>().Distinct())
        {
            await SetOutcomeAsync(batch, AuditSpoolState.Uncertain, null, null, cancellationToken);
            incidents.Report(batch, "uncertain-response");
        }

        var retryBefore = now.AddSeconds(-15);
        var ids = await database.AuditSpool.Where(row => row.State == AuditSpoolState.Pending &&
                (row.AttemptedAt == null || row.AttemptedAt <= retryBefore))
            .OrderBy(row => row.ReceivedAt).ThenBy(row => row.EventId).Select(row => row.EventId)
            .Take(25).ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return;
        }

        var batchId = Guid.NewGuid();
        await database.AuditSpool.Where(row => ids.Contains(row.EventId) && row.State == AuditSpoolState.Pending &&
            (row.AttemptedAt == null || row.AttemptedAt <= retryBefore)).ExecuteUpdateAsync(set => set
                .SetProperty(row => row.BatchId, batchId)
                .SetProperty(row => row.State, AuditSpoolState.Sending)
                .SetProperty(row => row.AttemptedAt, now), cancellationToken);
        var payloads = await database.AuditSpool.Where(row => row.BatchId == batchId)
            .OrderBy(row => row.EventId).Select(row => row.SafePayload).ToListAsync(cancellationToken);
        if (payloads.Count == 0)
        {
            return;
        }

        var (state, accepted, rejected) = await SendAsync(payloads, cancellationToken);
        await SetOutcomeAsync(batchId, state, accepted, rejected, cancellationToken);
        if (state is AuditSpoolState.Partial or AuditSpoolState.Uncertain or AuditSpoolState.Rejected)
        {
            incidents.Report(batchId, state switch
            {
                AuditSpoolState.Partial => "partial-response",
                AuditSpoolState.Rejected => "permanent-rejection",
                _ => "uncertain-response",
            });
        }
    }

    public static async Task<int> ReconcileAsync(CatalogDbContext database, Guid batchId, Guid operatorId, string disposition,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (batchId == Guid.Empty || operatorId == Guid.Empty || disposition is not ("stored" or "lost" or "closed"))
        {
            return 0;
        }

        return await database.AuditSpool.Where(row => row.BatchId == batchId &&
                (row.State == AuditSpoolState.Partial || row.State == AuditSpoolState.Uncertain ||
                    row.State == AuditSpoolState.Rejected))
            .ExecuteUpdateAsync(set => set
                .SetProperty(row => row.State, AuditSpoolState.Reconciled)
                .SetProperty(row => row.ReconciledBy, operatorId)
                .SetProperty(row => row.ReconciledAt, now)
                .SetProperty(row => row.Disposition, disposition)
                .SetProperty(row => row.SafePayload, (string?)null), cancellationToken);
    }

    private Task<int> SetOutcomeAsync(Guid batch, AuditSpoolState state, int? accepted, int? rejected,
        CancellationToken cancellationToken) =>
        database.AuditSpool.Where(row => row.BatchId == batch && row.State == AuditSpoolState.Sending)
            .ExecuteUpdateAsync(set => set
                .SetProperty(row => row.State, state)
                .SetProperty(row => row.AcceptedCount, accepted)
                .SetProperty(row => row.RejectedCount, rejected)
                .SetProperty(row => row.SafePayload, row => state == AuditSpoolState.Accepted ? null : row.SafePayload),
                cancellationToken);

    private async Task<(AuditSpoolState State, int? Accepted, int? Rejected)> SendAsync(
        List<string?> payloads, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            var entries = payloads.Select(payload => JsonSerializer.Deserialize<AuditEvent>(payload!)!).ToArray();
            var scopeLog = new
            {
                scope = new { name = "IdentityServer.Audit.Tier2" },
                logRecords = entries.Select(LogRecord),
            };
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint)
            {
                Content = JsonContent.Create(new
                {
                    resourceLogs = new[] { new { scopeLogs = new[] { scopeLog } } },
                }),
            };
            if (options.BearerToken is { Length: > 0 } token)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            using var response = await client.SendAsync(request, deadline.Token);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                return (AuditSpoolState.Pending, null, null);
            }

            if (!response.IsSuccessStatusCode)
            {
                return ((int)response.StatusCode is >= 400 and < 500
                    ? AuditSpoolState.Rejected : AuditSpoolState.Uncertain, null, null);
            }

            var body = await response.Content.ReadAsStringAsync(deadline.Token);
            if (response.StatusCode != HttpStatusCode.OK ||
                !string.Equals(response.Content.Headers.ContentType?.MediaType, "application/json",
                    StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(body))
            {
                return (AuditSpoolState.Uncertain, null, null);
            }

            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (AuditSpoolState.Uncertain, null, null);
            }

            var properties = document.RootElement.EnumerateObject().ToArray();
            if (properties.Length == 0)
            {
                return (AuditSpoolState.Accepted, entries.Length, 0);
            }

            if (properties is not [var result] || !result.NameEquals("partialSuccess") ||
                result.Value.ValueKind != JsonValueKind.Object)
            {
                return (AuditSpoolState.Uncertain, null, null);
            }

            var partial = result.Value;
            if (!partial.TryGetProperty("rejectedLogRecords", out var count))
            {
                return (AuditSpoolState.Partial, entries.Length, 0);
            }

            if (!int.TryParse(count.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var rejected) ||
                rejected < 0 || rejected > entries.Length)
            {
                return (AuditSpoolState.Uncertain, null, null);
            }

            return (AuditSpoolState.Partial, entries.Length - rejected, rejected);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or JsonException)
        {
            return (AuditSpoolState.Uncertain, null, null);
        }
    }

    private static object LogRecord(AuditEvent entry)
    {
        var fields = JsonSerializer.SerializeToElement(entry);
        return new
        {
            timeUnixNano = ((entry.Timestamp.UtcTicks - DateTime.UnixEpoch.Ticks) * 100)
                .ToString(CultureInfo.InvariantCulture),
            traceId = entry.TraceId,
            severityNumber = 9,
            body = new { stringValue = "IdentityServer audit" },
            attributes = fields.EnumerateObject().Where(field => field.Value.ValueKind != JsonValueKind.Null)
                .Select(field => new { key = field.Name, value = new { stringValue = field.Value.ToString() } }),
        };
    }
}
