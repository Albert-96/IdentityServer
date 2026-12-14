using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using IdentityServer.Domain.Audit;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Host.U4;

internal sealed class TenantCatalogMutation(HttpContext http, TenantApiAccess.Administrator actor, string collection)
{
    private readonly IServiceProvider services = http.RequestServices;
    private CancellationToken CancellationToken => http.RequestAborted;
    internal TenantDbContext Database => services.GetRequiredService<TenantDbContext>();
    internal Guid Tenant => actor.TenantId;

    internal async Task<IResult> CreateAsync<T>(object input, AuditObjectType type, Func<Task<Mutation<T>>> create,
        Func<string, Task<bool>>? afterCommit = null) where T : class
    {
        var keys = http.Request.Headers["Idempotency-Key"];
        if (keys.Count != 1 || keys[0] is not { Length: > 0 and <= 128 } key ||
            !key.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'))
        {
            return TenantApiAccess.Problem(400, "invalid_idempotency_key");
        }

        var operation = Digest(new { Tenant, actor.Session.UserId, actor.ClientId, collection, key });
        var request = Digest(input);
        var protector = services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("IdentityServer.TenantManagement.Replay", Tenant.ToString("D"), operation);
        string? deferredWork = null;
        var response = await InTransactionAsync(async () =>
        {
            var replay = await Database.TenantApiReplays.AsNoTracking()
                .SingleOrDefaultAsync(row => row.TenantId == Tenant && row.OperationKey == operation, CancellationToken);
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
            if (replay is not null)
            {
                if (replay.RequestDigest != request || replay.ExpiresAt <= now)
                {
                    return TenantApiAccess.Problem(409, "idempotency_key_conflict");
                }
                try
                {
                    if (JsonSerializer.Deserialize<Mutation<T>>(protector.Unprotect(replay.ProtectedResponse)) is not { Value: not null } prior)
                        return TenantApiAccess.Problem(503, "idempotency_reconciliation_required");
                    deferredWork = prior.DeferredWork;
                    return Write(prior, true);
                }
                catch (Exception error) when (error is CryptographicException or JsonException)
                {
                    return TenantApiAccess.Problem(503, "idempotency_reconciliation_required");
                }
            }

            var result = await create();
            if (result.Error is not null) return Write(result, false);
            Database.TenantApiReplays.Add(new()
            {
                TenantId = Tenant, OperationKey = operation, RequestDigest = request,
                ProtectedResponse = protector.Protect(JsonSerializer.Serialize(result)), ExpiresAt = now.AddMinutes(15),
            });
            Audit(result.Id, type, AuditAction.Create);
            deferredWork = result.DeferredWork;
            return Write(result, true);
        });
        if (response is IStatusCodeHttpResult { StatusCode: 201 } && deferredWork is not null &&
            (afterCommit is null || !await afterCommit(deferredWork)))
        {
            http.Response.Headers.Remove("ETag");
            return TenantApiAccess.Problem(503, "invitation_delivery_unavailable");
        }
        return response;
    }

    internal Task<IResult> ChangeAsync<T>(Guid id, AuditObjectType type, AuditAction action,
        Func<string, Task<Mutation<T>>> change) where T : class
    {
        var headers = http.Request.Headers.IfMatch;
        if (headers.Count == 0) return Task.FromResult(TenantApiAccess.Problem(428, "version_required"));
        if (headers.Count != 1 || headers[0] is not { Length: > 2 and <= 132 } tag || tag[0] != '"' || tag[^1] != '"')
        {
            return Task.FromResult(TenantApiAccess.Problem(400, "invalid_version"));
        }
        return InTransactionAsync(async () =>
        {
            var result = await change(tag[1..^1]);
            if (result.Error is null) Audit(id, type, action);
            return Write(result, false);
        });
    }

    internal IResult Write<T>(Mutation<T> row, bool created) where T : class
    {
        if (row.Error is not null) return TenantApiAccess.Problem(row.Status, row.Error);
        if (row.Version is not null) http.Response.Headers.ETag = $"\"{row.Version}\"";
        if (created) return Results.Created($"/api/v1/{collection}/{row.Id:D}", row.Value);
        return row.Value is null ? Results.NoContent() : Results.Ok(row.Value);
    }

    private async Task<IResult> InTransactionAsync(Func<Task<IResult>> work)
    {
        try
        {
            await using var transaction = await Database.Database.BeginTransactionAsync(IsolationLevel.Serializable, CancellationToken);
            var result = await work();
            if (result is IStatusCodeHttpResult { StatusCode: >= 400 }) return result;
            await Database.SaveChangesAsync(CancellationToken);
            await transaction.CommitAsync(CancellationToken);
            return result;
        }
        catch (Exception error) when (error is DbUpdateConcurrencyException ||
            SqlError(error) is 547 or 1205 or 2601 or 2627)
        {
            Database.ChangeTracker.Clear();
            http.Response.Headers.Remove("ETag");
            return TenantApiAccess.Problem(409, "resource_state_conflict");
        }
    }

    private void Audit(Guid id, AuditObjectType type, AuditAction action)
    {
        var time = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var eventType = type is AuditObjectType.Account or AuditObjectType.IdentityProvider
            ? AuditEventType.AccountAdministration : AuditEventType.PlatformAdministration;
        var evidence = new AuditEvent(Guid.NewGuid(), AuditScope.Tenant, eventType,
            AuditOutcome.Succeeded, time, BrowserResponses.TraceId(), Tenant, actor.Session.UserId, id,
            null, null, action, type);
        Database.AdministrativeAudit.Add(new()
        {
            TenantId = Tenant, EventId = evidence.EventId, CreatedAt = time, SafePayload = JsonSerializer.Serialize(evidence),
        });
    }

    internal static string Digest<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private static int? SqlError(Exception error) => (error as SqlException ?? error.InnerException as SqlException)?.Number;

    internal sealed record Mutation<T>(Guid Id = default, T? Value = null, string? Version = null, int Status = 200,
        string? Error = null, string? DeferredWork = null)
        where T : class;
}
