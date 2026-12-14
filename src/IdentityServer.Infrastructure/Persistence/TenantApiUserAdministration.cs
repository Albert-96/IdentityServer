using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed record ManagedUser(Guid Id, string Email, string Status, bool PasswordResetRequired, string? DisplayName);
public sealed record ManagedUserState(ManagedUser User, string Revision);
public sealed record ManagedUserChange(int Status, string? Error = null, ManagedUserState? Result = null);

public sealed class TenantApiUserAdministration(TenantDbContext database, IAccountUserStore accounts,
    IDataProtectionProvider protection, TimeProvider clock)
{
    private static readonly TimeSpan ReplayWindow = TimeSpan.FromMinutes(15);

    public async Task<ManagedUserState?> ReadAsync(Guid tenant, Guid userId, CancellationToken cancellationToken)
    {
        var account = await VisibleUsers(database, tenant).AsNoTracking().SingleOrDefaultAsync(user =>
            user.UserId == userId, cancellationToken);
        if (account is null)
        {
            return null;
        }

        return DescribeState(account, clock.GetUtcNow());
    }

    public async Task<ManagedUser[]> ListAsync(Guid tenant, Guid after, int limit, CancellationToken cancellationToken)
    {
        var users = VisibleUsers(database, tenant).AsNoTracking();
        if (after != Guid.Empty) users = users.Where(user => user.UserId.CompareTo(after) > 0);
        var page = await users.OrderBy(user => user.UserId).Take(limit).ToArrayAsync(cancellationToken);
        var now = clock.GetUtcNow();
        return page.Select(user => Describe(user, now)).ToArray();
    }

    public static ManagedUserState DescribeState(TenantUser account, DateTimeOffset now)
    {
        var result = Describe(account, now);
        var version = Digest(new { result, account.CredentialVersion, account.LockoutUntil });
        return new(result, $"\"{version}\"");
    }

    public static IQueryable<TenantUser> VisibleUsers(TenantDbContext database, Guid tenant) =>
        database.Users.Where(row => row.TenantId == tenant && row.AccountKind == AccountKind.Human &&
            !database.PrivacyRequests.Any(request => request.TenantId == tenant && request.SubjectId == row.UserId &&
                request.Operation == PrivacyOperation.Erase && (request.StoreProgress & PrivacyStoreProgress.Identity) != 0));

    private static ManagedUser Describe(TenantUser account, DateTimeOffset now)
    {
        var status = account.Status switch
        {
            UserStatus.Active when account.LockoutUntil > now => "locked",
            UserStatus.Active => "active",
            UserStatus.Invited => "invited",
            _ => "disabled",
        };
        return new ManagedUser(account.UserId, account.Email, status, account.Status == UserStatus.RecoveryRequired, account.DisplayName);
    }

    public async Task<ManagedUserChange> ChangeAsync(Guid tenant, AdministrativeActor actor, string clientId,
        Guid userId, AccountUserCommand command, string ifMatch, string idempotencyKey, CancellationToken cancellationToken)
    {
        var operationKey = Digest(new { tenant, actor.EmployeeId, clientId, command, idempotencyKey });
        var request = Digest(new { userId, ifMatch });
        var protector = protection.CreateProtector("IdentityServer.TenantManagement.Replay", tenant.ToString("D"), operationKey);
        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var replay = await database.TenantApiReplays.SingleOrDefaultAsync(row => row.TenantId == tenant &&
                row.OperationKey == operationKey, cancellationToken);
            if (replay is not null)
            {
                if (replay.RequestDigest != request)
                {
                    return new(409, "idempotency_key_conflict");
                }

                if (replay.ExpiresAt <= clock.GetUtcNow())
                {
                    return new(409, "idempotency_window_expired");
                }
                if (!await VisibleUsers(database, tenant).AnyAsync(user => user.UserId == userId, cancellationToken))
                {
                    return new(404, "account_not_found");
                }

                try
                {
                    var prior = JsonSerializer.Deserialize<ManagedUserState>(protector.Unprotect(replay.ProtectedResponse));
                    return prior is null ? new(503, "idempotency_reconciliation_required") : new(200, Result: prior);
                }
                catch (Exception error) when (error is CryptographicException or JsonException)
                {
                    return new(503, "idempotency_reconciliation_required");
                }
            }

            var current = await ReadAsync(tenant, userId, cancellationToken);
            if (current is null)
            {
                return new(404, "account_not_found");
            }

            if (current.Revision != ifMatch)
            {
                return new(412, "stale_version");
            }

            var credentialVersion = await database.Users.Where(user => user.TenantId == tenant && user.UserId == userId)
                .Select(user => user.CredentialVersion).SingleAsync(cancellationToken);
            if (!await accounts.ChangeStateAsync(new(tenant, userId), credentialVersion, command, cancellationToken))
            {
                return new(409, "account_state_conflict");
            }

            var result = await ReadAsync(tenant, userId, cancellationToken)
                ?? throw new InvalidOperationException("A successful account mutation did not preserve the account record.");
            var now = clock.GetUtcNow();
            database.TenantApiReplays.Add(new()
            {
                TenantId = tenant,
                OperationKey = operationKey,
                RequestDigest = request,
                ProtectedResponse = protector.Protect(JsonSerializer.Serialize(result)),
                ExpiresAt = now + ReplayWindow,
            });
            var eventId = Guid.NewGuid();
            var audit = new AuditEvent(eventId, AuditScope.Tenant, AuditEventType.AccountAdministration,
                AuditOutcome.Succeeded, now, actor.TraceId, tenant, actor.EmployeeId, userId,
                null, null, AuditAction.Update, AuditObjectType.Account);
            database.AdministrativeAudit.Add(new() { EventId = eventId, TenantId = tenant,
                SafePayload = JsonSerializer.Serialize(audit), CreatedAt = now });
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(200, Result: result);
        }
        catch (Exception error) when (IsContention(error))
        {
            database.ChangeTracker.Clear();
            return new(409, "idempotency_in_progress");
        }
    }

    private static string Digest<T>(T value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private static bool IsContention(Exception error) => error switch
    {
        SqlException { Number: 1205 or 2601 or 2627 } => true,
        DbUpdateException { InnerException: SqlException { Number: 1205 or 2601 or 2627 } } => true,
        _ => false,
    };
}
