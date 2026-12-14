using System.Text.Json;
using IdentityServer.Application.Audit;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class AdministrativeAuditDelivery(AuditSubmissionService submission, TimeProvider clock,
    ILogger<AdministrativeAuditDelivery> logger)
{
    public async Task DeliverBatchAsync(DbContext database, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var batch = await database.Set<AdministrativeAuditHandoff>().Where(row =>
            row.DeliveredAt == null && (row.RetryAfter == null || row.RetryAfter <= now))
            .OrderBy(row => row.CreatedAt).Take(25).ToListAsync(cancellationToken);
        foreach (var row in batch)
        {
            row.Attempts++;
            row.RetryAfter = now.AddMinutes(2);
            try
            {
                await database.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                database.Entry(row).State = EntityState.Detached;
                continue;
            }

            AuditEvent? entry;
            try
            {
                entry = JsonSerializer.Deserialize<AuditEvent>(row.SafePayload);
            }
            catch (JsonException)
            {
                entry = null;
            }

            if (entry is not null && entry.EventId == row.EventId &&
                await submission.SubmitAsync(entry, cancellationToken) == AuditSubmission.Accepted)
            {
                row.DeliveredAt = clock.GetUtcNow();
                row.RetryAfter = null;
            }
            else
            {
                row.RetryAfter = clock.GetUtcNow().AddMinutes(Math.Min(60, row.Attempts * 2));
                logger.LogWarning("Administrative audit handoff has not been accepted. Event {AuditEventId}, attempt {Attempt}.",
                    row.EventId, row.Attempts);
            }

            try
            {
                await database.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                database.Entry(row).State = EntityState.Detached;
            }
        }
    }
}
