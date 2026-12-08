using IdentityServer.Domain.Authorization;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class DeviceAuthorizationStore(TenantDbContext database, TenantBinding binding, TimeProvider clock)
{
    public async Task CreateAsync(DeviceAuthorizationTransaction transaction, CancellationToken cancellationToken)
    {
        if (transaction.TenantId != binding.TenantId || transaction.Status != DeviceAuthorizationStatus.Pending ||
            transaction.UserId.HasValue || transaction.SessionId.HasValue || transaction.PollIntervalSeconds <= 0 ||
            transaction.ExpiresAt <= clock.GetUtcNow())
        {
            throw new InvalidOperationException("The device transaction is invalid for the resolved tenant.");
        }

        database.DeviceAuthorizations.Add(transaction);
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task<DeviceAuthorizationTransaction?> DecideAsync(Guid tenantId, string userCode,
        Guid userId, Guid sessionId, bool approve, CancellationToken cancellationToken)
    {
        var row = await database.DeviceAuthorizations.SingleOrDefaultAsync(transaction =>
            transaction.TenantId == tenantId && transaction.UserCode == userCode, cancellationToken);
        if (row?.ReadState().Decide(tenantId, userId, sessionId, approve, clock.GetUtcNow()) is not { } updated)
        {
            return null;
        }

        return await ApplyAsync(row, updated, cancellationToken) ? row : null;
    }

    public Task<DeviceAuthorizationTransaction?> FindPendingAsync(Guid tenantId, Guid transactionId, string userCode,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return database.DeviceAuthorizations.AsNoTracking().SingleOrDefaultAsync(transaction =>
            transaction.TenantId == tenantId && transaction.TransactionId == transactionId &&
            transaction.UserCode == userCode && transaction.Status == DeviceAuthorizationStatus.Pending &&
            transaction.ExpiresAt > now, cancellationToken);
    }

    public async Task<bool> TryApproveAsync(Guid tenantId, Guid transactionId, string userCode, Guid userId,
        Guid sessionId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var updated = await database.DeviceAuthorizations.Where(transaction =>
                transaction.TenantId == tenantId && transaction.TransactionId == transactionId &&
                transaction.UserCode == userCode && transaction.Status == DeviceAuthorizationStatus.Pending &&
                transaction.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(transaction => transaction.Status, DeviceAuthorizationStatus.Approved)
                .SetProperty(transaction => transaction.UserId, userId).SetProperty(transaction => transaction.SessionId, sessionId),
                cancellationToken);
        return updated == 1;
    }

    public async Task<bool> TryConsumeAsync(Guid tenantId, Guid transactionId, string clientId, Guid userId,
        Guid sessionId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var updated = await database.DeviceAuthorizations.Where(transaction =>
                transaction.TenantId == tenantId && transaction.TransactionId == transactionId &&
                transaction.ClientId == clientId && transaction.UserId == userId && transaction.SessionId == sessionId &&
                transaction.Status == DeviceAuthorizationStatus.Approved && transaction.ExpiresAt > now && transaction.NextPollAt <= now)
            .ExecuteUpdateAsync(set => set.SetProperty(transaction => transaction.Status, DeviceAuthorizationStatus.Consumed),
                cancellationToken);
        return updated == 1;
    }

    public async Task<(DevicePollOutcome Outcome, DeviceAuthorizationTransaction? Transaction)> PollAsync(
        Guid tenantId, Guid transactionId, string clientId, CancellationToken cancellationToken,
        bool consumeApproval = true)
    {
        var row = await database.DeviceAuthorizations.SingleOrDefaultAsync(transaction =>
            transaction.TenantId == tenantId && transaction.TransactionId == transactionId, cancellationToken);
        if (row is null)
        {
            return (DevicePollOutcome.Invalid, null);
        }

        var previous = row.ReadState();
        var (outcome, updated) = previous.Poll(tenantId, clientId, clock.GetUtcNow());
        if (outcome == DevicePollOutcome.Approved && !consumeApproval)
        {
            return (outcome, row);
        }

        if (previous != updated && !await ApplyAsync(row, updated, cancellationToken))
        {
            return (DevicePollOutcome.Invalid, null);
        }

        return (outcome, outcome == DevicePollOutcome.Approved ? row : null);
    }

    private async Task<bool> ApplyAsync(DeviceAuthorizationTransaction row, DeviceAuthorizationState state,
        CancellationToken cancellationToken)
    {
        row.Apply(state);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            database.Entry(row).State = EntityState.Detached;
            return false;
        }
    }
}
