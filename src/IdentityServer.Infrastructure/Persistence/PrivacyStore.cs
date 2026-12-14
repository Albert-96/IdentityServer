using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed partial class PrivacyStore(TenantDbContext database, TenantBinding binding) : IPrivacyStore, IAccountRestoreTarget
{
    public Task<PrivacyRequest?> ReadRequestAsync(PrivacyOwner owner, CancellationToken cancellationToken) =>
        Requests(owner).AsNoTracking().SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> TryCreateVerifiedAsync(PrivacyRequest request, CancellationToken cancellationToken)
    {
        CheckRoute(request.TenantId);
        if (request.Status != PrivacyRequestStatus.Verified || request.VerifiedAt is null ||
            string.IsNullOrWhiteSpace(request.PolicyRevision))
        {
            return false;
        }

        database.PrivacyRequests.Add(request);
        return await TrySaveAsync(cancellationToken);
    }

    public async Task<PrivacyLease?> TryClaimAsync(PrivacyOwner owner, DateTimeOffset now, TimeSpan lease,
        CancellationToken cancellationToken)
    {
        var deadline = now + lease;
        var claimed = await Requests(owner).Where(request => request.PolicyRevision != null && request.VerifiedAt != null &&
            (request.Status == PrivacyRequestStatus.Verified || request.Status == PrivacyRequestStatus.RetryRequired ||
             request.Status == PrivacyRequestStatus.Processing && (request.LeaseUntil == null || request.LeaseUntil <= now)))
            .ExecuteUpdateAsync(set => set.SetProperty(request => request.LeaseUntil, deadline)
                .SetProperty(request => request.Status, PrivacyRequestStatus.Processing), cancellationToken);
        return claimed == 1 ? new(owner, deadline) : null;
    }

    public async Task<bool> TryProgressAsync(PrivacyLease lease, PrivacyStoreProgress progress, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        await Leased(lease, now).ExecuteUpdateAsync(set => set.SetProperty(request => request.StoreProgress,
            request => request.StoreProgress | progress), cancellationToken) == 1;

    public async Task<bool> TryReleaseAsync(PrivacyLease lease, DateTimeOffset now, CancellationToken cancellationToken) =>
        await Leased(lease, now).ExecuteUpdateAsync(set => set.SetProperty(request => request.LeaseUntil, (DateTimeOffset?)null)
            .SetProperty(request => request.Status, PrivacyRequestStatus.RetryRequired), cancellationToken) == 1;

    public async Task<IReadOnlyList<PrivacyOwner>> ReadPendingAsync(Guid tenantId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await database.PrivacyRequests.AsNoTracking().Where(request => request.TenantId == tenantId &&
            (request.Status == PrivacyRequestStatus.RetryRequired ||
             request.Status == PrivacyRequestStatus.Processing && (request.LeaseUntil == null || request.LeaseUntil <= now)))
            .OrderBy(request => request.VerifiedAt).ThenBy(request => request.RequestId).Take(50)
            .Select(request => new PrivacyOwner(new TenantAccountId(request.TenantId, request.SubjectId), request.RequestId))
            .ToArrayAsync(cancellationToken);

    public async Task<AccountExport?> ReadExportAsync(TenantAccountId account, CancellationToken cancellationToken)
    {
        var profile = await Account(account).Where(user => user.Status == UserStatus.Active)
            .Select(user => new { user.Email, user.DisplayName }).SingleOrDefaultAsync(cancellationToken);
        if (profile is null)
        {
            return null;
        }

        var methods = await database.Authenticators.Where(factor => factor.TenantId == account.TenantId &&
            factor.UserId == account.UserId && factor.Status == AuthenticatorStatus.Enrolled)
            .Select(factor => factor.Method).Distinct().ToArrayAsync(cancellationToken);
        return new(account.UserId, profile.Email, methods, profile.DisplayName);
    }

    public async Task<bool> TryEraseIdentityAsync(PrivacyLease lease, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var account = lease.Owner.Account;
        CheckRoute(account.TenantId);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (await Leased(lease, now).Where(request => request.Operation == PrivacyOperation.Erase)
            .ExecuteUpdateAsync(set => set.SetProperty(request => request.StoreProgress,
                request => request.StoreProgress | PrivacyStoreProgress.Identity), cancellationToken) != 1)
        {
            return false;
        }

        await ProtectErasedAccountAsync(account, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task SuppressErasedAccountAsync(TenantAccountId account, DateTimeOffset now, CancellationToken cancellationToken)
    {
        CheckRoute(account.TenantId);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await ProtectErasedAccountAsync(account, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RequireFreshRecoveryAsync(TenantAccountId account, long cutoff, CancellationToken cancellationToken)
    {
        CheckRoute(account.TenantId);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var changed = await Account(account).Where(user => user.Status == UserStatus.Active && user.AccountKind == AccountKind.Human &&
            user.CredentialVersion <= cutoff && user.CredentialReference != null)
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.Status, UserStatus.RecoveryRequired)
                .SetProperty(user => user.CredentialVersion, cutoff + 1)
                .SetProperty(user => user.CredentialReference, (string?)null)
                .SetProperty(user => user.LockoutUntil, (DateTimeOffset?)null)
                .SetProperty(user => user.FailedCredentialAttempts, 0), cancellationToken);
        if (changed == 1)
        {
            await database.AccountProofs.Where(value => value.TenantId == account.TenantId && value.UserId == account.UserId)
                .ExecuteDeleteAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task ProtectErasedAccountAsync(TenantAccountId account, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // A tombstone keeps the existing Authorization foreign keys compatible with retained metadata.
        var erasedAddress = $"erased-{account.UserId:N}@invalid";
        await Account(account).Where(user => user.Email != erasedAddress || user.Status != UserStatus.Disabled ||
            user.CredentialReference != null || user.DisplayName != null).ExecuteUpdateAsync(set => set.SetProperty(user => user.Status, UserStatus.Disabled)
                .SetProperty(user => user.Email, erasedAddress)
                .SetProperty(user => user.UserName, erasedAddress)
                .SetProperty(user => user.DisplayName, (string?)null)
                .SetProperty(user => user.CredentialReference, (string?)null)
                .SetProperty(user => user.LockoutUntil, (DateTimeOffset?)null)
                .SetProperty(user => user.FailedCredentialAttempts, 0), cancellationToken);
        await EraseIdentityAssociationsAsync(account, cancellationToken);
        var exports = from artifact in database.PrivacyArtifacts
                      join request in database.PrivacyRequests on new { artifact.TenantId, artifact.RequestId }
                          equals new { request.TenantId, request.RequestId }
                      where artifact.TenantId == account.TenantId && request.SubjectId == account.UserId &&
                          artifact.Kind == PrivacyArtifactKind.Export && artifact.ExpiresAt > now
                      select artifact;
        await exports.ExecuteUpdateAsync(set => set.SetProperty(value => value.ExpiresAt, now), cancellationToken);
    }

    private async Task EraseIdentityAssociationsAsync(TenantAccountId account, CancellationToken cancellationToken)
    {
        await database.Invitations.Where(value => value.TenantId == account.TenantId &&
            (value.PendingUserId == account.UserId || value.RedeemedUserId == account.UserId)).ExecuteDeleteAsync(cancellationToken);
        await database.UserLogins.Where(value => value.TenantId == account.TenantId && value.UserId == account.UserId)
            .ExecuteDeleteAsync(cancellationToken);
        await database.Authenticators.Where(value => value.TenantId == account.TenantId && value.UserId == account.UserId)
            .ExecuteDeleteAsync(cancellationToken);
        await database.AccountProofs.Where(value => value.TenantId == account.TenantId && value.UserId == account.UserId)
            .ExecuteDeleteAsync(cancellationToken);
        await database.RecoveryOperations.Where(value => value.TenantId == account.TenantId && value.UserId == account.UserId)
            .ExecuteDeleteAsync(cancellationToken);
        await database.AdminRoleGrants.Where(value => value.TenantScope == account.TenantId && value.PrincipalId == account.UserId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private IQueryable<PrivacyRequest> Requests(PrivacyOwner owner) =>
        database.PrivacyRequests.Where(request => request.TenantId == owner.Account.TenantId &&
            request.SubjectId == owner.Account.UserId && request.RequestId == owner.RequestId);

    private IQueryable<PrivacyRequest> Leased(PrivacyLease lease, DateTimeOffset now) =>
        Requests(lease.Owner).Where(request => request.Status == PrivacyRequestStatus.Processing &&
            request.LeaseUntil == lease.Deadline && request.LeaseUntil > now);

    private IQueryable<TenantUser> Account(TenantAccountId account) =>
        database.Users.Where(user => user.TenantId == account.TenantId && user.UserId == account.UserId);

    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            database.ChangeTracker.Clear();
            return false;
        }
    }

    private void CheckRoute(Guid tenantId)
    {
        if (tenantId == Guid.Empty || binding.TenantId != tenantId)
        {
            throw new UnauthorizedAccessException("The privacy request does not match the resolved tenant.");
        }
    }
}
