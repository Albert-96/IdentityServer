using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Infrastructure.Persistence;

public sealed partial class TenantAccountStore
{
    public async Task<bool> TryCreateProofsAsync(TenantAccountId account, long credentialVersion,
        IReadOnlyList<AccountProof> proofs, CancellationToken cancellationToken)
    {
        CheckRoute(account.TenantId);
        if (proofs.Count is < 1 or > 2 || proofs.Any(proof => proof.TenantId != account.TenantId || proof.UserId != account.UserId))
        {
            return false;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var resetOnly = proofs.Count == 1 && proofs[0].Purpose == AccountProofPurpose.ResetPassword;
        var locked = resetOnly ? await LockRecoveryAccountAsync(account, credentialVersion, cancellationToken) :
            await LockAccountAsync(account, credentialVersion, cancellationToken);
        if (locked != 1)
        {
            return false;
        }

        var purposes = proofs.Select(proof => proof.Purpose).ToArray();
        await Proofs(account).Where(proof => purposes.Contains(proof.Purpose) &&
            proof.Status != AccountProofStatus.Superseded)
            .ExecuteUpdateAsync(set => set.SetProperty(proof => proof.Status, AccountProofStatus.Superseded), cancellationToken);
        database.AccountProofs.AddRange(proofs);
        if (!await TrySaveAsync(cancellationToken))
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<AccountProof?> ReadProofAsync(TenantAccountId account, Guid operationId, AccountProofPurpose purpose,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        Proofs(account).AsNoTracking().SingleOrDefaultAsync(proof => proof.OperationId == operationId &&
            proof.Purpose == purpose && proof.ExpiresAt > now && proof.Status == AccountProofStatus.Pending, cancellationToken);

    public async Task<IReadOnlyList<AccountProof>> ReadEmailProofsAsync(TenantAccountId account, Guid operationId,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        await Proofs(account).AsNoTracking().Where(proof => proof.OperationId == operationId && proof.ExpiresAt > now &&
            (proof.Purpose == AccountProofPurpose.ConfirmOldEmail || proof.Purpose == AccountProofPurpose.ConfirmNewEmail) &&
            (proof.Status == AccountProofStatus.Pending || proof.Status == AccountProofStatus.Consumed))
            .ToArrayAsync(cancellationToken);

    public async Task<RecoveryOperation?> TryOpenRecoveryAsync(AccountProof proof, RecoveryOperation operation,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        CheckRoute(proof.TenantId);
        if (proof.TenantId != operation.TenantId || proof.OperationId != operation.OperationId ||
            proof.UserId != operation.UserId || proof.Purpose != AccountProofPurpose.ResetPassword || operation.ExpiresAt <= now)
        {
            return null;
        }

        var account = new TenantAccountId(proof.TenantId, proof.UserId);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (await LockRecoveryAccountAsync(account, operation.CredentialVersionCutoff, cancellationToken) != 1 ||
            !await MatchPendingProof(proof, now).AnyAsync(cancellationToken))
        {
            return null;
        }

        var existing = await ReadRecoveryAsync(operation.TenantId, operation.OperationId, now, cancellationToken);
        if (existing is null)
        {
            database.RecoveryOperations.Add(operation);
            if (!await TrySaveAsync(cancellationToken))
            {
                return null;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return existing ?? operation;
    }

    public Task<RecoveryOperation?> ReadRecoveryAsync(Guid tenantId, Guid operationId, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        Recovery(tenantId, operationId).AsNoTracking().SingleOrDefaultAsync(item => item.ExpiresAt > now, cancellationToken);

    public async Task<IReadOnlyList<RecoveryOperation>> ReadPendingRevocationsAsync(Guid tenantId, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        await database.RecoveryOperations.AsNoTracking().Where(item => item.TenantId == tenantId &&
            item.Status == RecoveryOperationStatus.RevocationPending && (item.LeaseUntil == null || item.LeaseUntil <= now))
            .OrderBy(item => item.ExpiresAt).ThenBy(item => item.OperationId).Take(50).ToArrayAsync(cancellationToken);

    public async Task<bool> TryCommitPasswordResetAsync(RecoveryOperation operation, string currentEmail, string passwordVerifier,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        CheckRoute(operation.TenantId);
        if (operation.CredentialVersionCutoff == long.MaxValue)
        {
            return false;
        }

        var account = new TenantAccountId(operation.TenantId, operation.UserId);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var changed = await RecoveryAccount(account, operation.CredentialVersionCutoff)
            .Where(user => user.Email == currentEmail)
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.CredentialVersion, user => user.CredentialVersion + 1)
                .SetProperty(user => user.CredentialReference, passwordVerifier)
                .SetProperty(user => user.Status, UserStatus.Active)
                .SetProperty(user => user.LockoutUntil, (DateTimeOffset?)null)
                .SetProperty(user => user.FailedCredentialAttempts, 0), cancellationToken);
        if (changed != 1 || await ClaimResetProofAsync(operation, now, cancellationToken) != 1)
        {
            return false;
        }

        var committed = await MatchRecovery(operation).Where(item => item.Status == RecoveryOperationStatus.Verified &&
            item.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, RecoveryOperationStatus.RevocationPending)
                .SetProperty(item => item.CredentialVersionCutoff, item => item.CredentialVersionCutoff + 1), cancellationToken);
        if (committed != 1)
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> TryCompleteRevocationAsync(RecoveryOperation operation, DateTimeOffset now, TimeSpan lease,
        CancellationToken cancellationToken)
    {
        CheckRoute(operation.TenantId);
        var pending = MatchRecovery(operation).Where(item => item.Status == RecoveryOperationStatus.RevocationPending &&
            (item.LeaseUntil == null || item.LeaseUntil <= now));
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var acquired = await pending.ExecuteUpdateAsync(set => set.SetProperty(item => item.LeaseUntil, now + lease), cancellationToken);
        if (acquired != 1)
        {
            return await MatchRecovery(operation).AnyAsync(item => item.Status == RecoveryOperationStatus.Complete, cancellationToken);
        }

        var subject = operation.UserId.ToString();
        var concurrency = Guid.NewGuid().ToString("N");
        await database.Tokens.Where(token => token.TenantId == operation.TenantId && token.Subject == subject &&
            token.Type == TokenTypeIdentifiers.RefreshToken && token.Status != Statuses.Revoked &&
            (token.CredentialVersion == null || token.CredentialVersion < operation.CredentialVersionCutoff))
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.Status, Statuses.Revoked)
                .SetProperty(token => token.ConcurrencyToken, concurrency), cancellationToken);
        await MatchRecovery(operation).ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, RecoveryOperationStatus.Complete)
            .SetProperty(item => item.LeaseUntil, (DateTimeOffset?)null), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> TryConfirmEmailAsync(AccountProof proof, string expectedEmail, string newEmail,
        string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken)
    {
        CheckRoute(proof.TenantId);
        if (proof.Purpose is not (AccountProofPurpose.ConfirmOldEmail or AccountProofPurpose.ConfirmNewEmail))
        {
            return false;
        }

        var owner = new TenantAccountId(proof.TenantId, proof.UserId);
        var account = User(owner).Where(user => user.Status == UserStatus.Active && user.AccountKind == AccountKind.Human &&
            user.Email == expectedEmail);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (await account.ExecuteUpdateAsync(set => set.SetProperty(user => user.CredentialVersion, user => user.CredentialVersion),
            cancellationToken) != 1 ||
            await MatchPendingProof(proof, now).ExecuteUpdateAsync(set =>
                set.SetProperty(item => item.Status, AccountProofStatus.Consumed), cancellationToken) != 1)
        {
            return false;
        }

        var confirmed = await Proofs(owner).CountAsync(item => item.OperationId == proof.OperationId && item.ExpiresAt > now &&
            item.Status == AccountProofStatus.Consumed &&
            (item.Purpose == AccountProofPurpose.ConfirmOldEmail || item.Purpose == AccountProofPurpose.ConfirmNewEmail), cancellationToken);
        if (confirmed == 2 && !await TryChangeEmailAsync(account, newEmail, normalizedEmail, cancellationToken))
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private Task<int> ClaimResetProofAsync(RecoveryOperation operation, DateTimeOffset now, CancellationToken cancellationToken) =>
        Proofs(new(operation.TenantId, operation.UserId)).Where(proof => proof.OperationId == operation.OperationId &&
            proof.Purpose == AccountProofPurpose.ResetPassword && proof.Status == AccountProofStatus.Pending && proof.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(proof => proof.Status, AccountProofStatus.Consumed), cancellationToken);

    private IQueryable<TenantUser> RecoveryAccount(TenantAccountId account, long credentialVersion) =>
        User(account).Where(user => user.AccountKind == AccountKind.Human && user.CredentialVersion == credentialVersion &&
            (user.Status == UserStatus.Active && user.CredentialReference != null || user.Status == UserStatus.RecoveryRequired));

    private Task<int> LockRecoveryAccountAsync(TenantAccountId account, long credentialVersion, CancellationToken cancellationToken) =>
        RecoveryAccount(account, credentialVersion)
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.CredentialVersion, user => user.CredentialVersion),
                cancellationToken);

    private IQueryable<AccountProof> Proofs(TenantAccountId account) =>
        database.AccountProofs.Where(proof => proof.TenantId == account.TenantId && proof.UserId == account.UserId);

    private IQueryable<AccountProof> MatchPendingProof(AccountProof supplied, DateTimeOffset now) =>
        Proofs(new(supplied.TenantId, supplied.UserId)).Where(proof => proof.OperationId == supplied.OperationId &&
            proof.Purpose == supplied.Purpose && proof.Status == AccountProofStatus.Pending && proof.ExpiresAt > now &&
            proof.ProofVerifier == supplied.ProofVerifier && proof.DestinationBinding == supplied.DestinationBinding);

    private IQueryable<RecoveryOperation> Recovery(Guid tenantId, Guid operationId) =>
        database.RecoveryOperations.Where(item => item.TenantId == tenantId && item.OperationId == operationId);

    private IQueryable<RecoveryOperation> MatchRecovery(RecoveryOperation operation) =>
        Recovery(operation.TenantId, operation.OperationId).Where(item => item.UserId == operation.UserId &&
            item.CredentialVersionCutoff == operation.CredentialVersionCutoff && item.StatusVerifier == operation.StatusVerifier);

    private static async Task<bool> TryChangeEmailAsync(IQueryable<TenantUser> account, string email,
        string normalizedEmail, CancellationToken cancellationToken)
    {
        try
        {
            return await account.ExecuteUpdateAsync(set => set.SetProperty(user => user.Email, email)
                .SetProperty(user => user.UserName, normalizedEmail), cancellationToken) == 1;
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            return false;
        }
    }
}
