using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdentityServer.Application.Audit;
using IdentityServer.Domain.Audit;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityServer.Infrastructure.Audit;

public sealed class DurableAuditSink(IServiceScopeFactory scopes, AuditDeliveryOptions options,
    AuditIncidentReporter incidents, TimeProvider clock) : IAuditSink
{
    public async ValueTask<AuditSubmission> SubmitAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));
        var token = deadline.Token;
        var payload = JsonSerializer.Serialize(auditEvent);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            if (options.ConnectionString is { Length: > 0 } connection)
            {
                database.Database.SetConnectionString(connection);
            }

            await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
            var existing = await database.AuditSpool.AsNoTracking()
                .SingleOrDefaultAsync(row => row.EventId == auditEvent.EventId, token);
            if (existing is not null)
            {
                return existing.PayloadDigest == digest ? AuditSubmission.Accepted : AuditSubmission.InvalidEvent;
            }

            if (await database.AuditSpool.CountAsync(row => row.SafePayload != null, token) >= options.Capacity)
            {
                incidents.Report(auditEvent.EventId, "capacity");
                return AuditSubmission.RetryableFailure;
            }

            database.AuditSpool.Add(new()
            {
                EventId = auditEvent.EventId,
                PayloadDigest = digest,
                SafePayload = payload,
                ReceivedAt = clock.GetUtcNow(),
            });
            await database.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return AuditSubmission.Accepted;
        }
        catch (Exception error) when (error is SqlException or DbUpdateException or TimeoutException or OperationCanceledException)
        {
            incidents.Report(auditEvent.EventId, "storage-unavailable");
            return AuditSubmission.RetryableFailure;
        }
    }
}
