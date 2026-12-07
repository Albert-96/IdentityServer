using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed partial class TenantAccountStore
{
    public async Task<bool> RecordPasswordAttemptAsync(TenantUser observed, DateTimeOffset now, bool succeeded,
        int maximumFailures, TimeSpan lockoutDuration, CancellationToken cancellationToken)
    {
        CheckRoute(observed.TenantId);
        var account = new TenantAccountId(observed.TenantId, observed.UserId);
        var query = CurrentAccount(account, observed.CredentialVersion)
            .Where(user => user.CredentialReference != null && user.CredentialReference == observed.CredentialReference &&
                (user.LockoutUntil == null || user.LockoutUntil <= now));
        if (succeeded)
        {
            return await query.ExecuteUpdateAsync(set => set.SetProperty(user => user.FailedCredentialAttempts, 0)
                .SetProperty(user => user.LockoutUntil, (DateTimeOffset?)null), cancellationToken) == 1;
        }

        return await query.ExecuteUpdateAsync(set => set
            .SetProperty(user => user.FailedCredentialAttempts, user =>
                user.LockoutUntil == null ? user.FailedCredentialAttempts + 1 : 1)
            .SetProperty(user => user.LockoutUntil, user =>
                (user.LockoutUntil == null ? user.FailedCredentialAttempts + 1 : 1) >= maximumFailures
                    ? now + lockoutDuration : (DateTimeOffset?)null), cancellationToken) == 1;
    }

    public async Task<IReadOnlyList<Authenticator>> ReadFactorsAsync(TenantAccountId account,
        CancellationToken cancellationToken) =>
        await Factors(account).AsNoTracking().Where(factor => factor.Status == AuthenticatorStatus.Enrolled)
            .OrderBy(factor => factor.AuthenticatorId).Take(64).ToArrayAsync(cancellationToken);

    public Task<Authenticator?> ReadPasskeyAsync(Guid tenantId, byte[] credentialId, CancellationToken cancellationToken) =>
        database.Authenticators.AsNoTracking().SingleOrDefaultAsync(factor => factor.TenantId == tenantId &&
            factor.Method == AuthenticatorMethod.Passkey && factor.Status == AuthenticatorStatus.Enrolled &&
            factor.CredentialId == credentialId, cancellationToken);

    public async Task<bool> TryAddFactorAsync(TenantAccountId account, long credentialVersion, Authenticator factor,
        CancellationToken cancellationToken)
    {
        CheckRoute(account.TenantId);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (factor.TenantId != account.TenantId || factor.UserId != account.UserId ||
            await LockAccountAsync(account, credentialVersion, cancellationToken) != 1 ||
            await Factors(account).CountAsync(item => item.Status == AuthenticatorStatus.Enrolled, cancellationToken) >= 50)
        {
            return false;
        }

        database.Authenticators.Add(factor);
        if (!await TrySaveAsync(cancellationToken))
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> TryAdvanceFactorAsync(Authenticator observed, long acceptedStep, string? protectedMaterial,
        CancellationToken cancellationToken)
    {
        var exact = MatchingFactor(observed).Where(factor => factor.Method != AuthenticatorMethod.RecoveryCode &&
            factor.LastAcceptedStep == observed.LastAcceptedStep && factor.ProtectedMaterial == observed.ProtectedMaterial);
        return await exact.ExecuteUpdateAsync(set => set.SetProperty(factor => factor.LastAcceptedStep, acceptedStep)
            .SetProperty(factor => factor.ProtectedMaterial, factor => protectedMaterial ?? factor.ProtectedMaterial),
            cancellationToken) == 1;
    }

    public async Task<bool> TryConsumeCodeAsync(Authenticator observed, CancellationToken cancellationToken) =>
        await MatchingFactor(observed).Where(factor => factor.Method == AuthenticatorMethod.RecoveryCode &&
            factor.ProtectedMaterial == observed.ProtectedMaterial)
            .ExecuteUpdateAsync(set => set.SetProperty(factor => factor.Status, AuthenticatorStatus.Consumed),
                cancellationToken) == 1;

    public async Task<bool> TryReplaceRecoveryCodesAsync(TenantAccountId account, long credentialVersion,
        IReadOnlyList<Authenticator> factors, CancellationToken cancellationToken)
    {
        CheckRoute(account.TenantId);
        if (factors.Count is < 1 or > 10 || factors.Any(factor => factor.TenantId != account.TenantId ||
            factor.UserId != account.UserId || factor.Method != AuthenticatorMethod.RecoveryCode ||
            factor.Status != AuthenticatorStatus.Enrolled))
        {
            return false;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (await LockAccountAsync(account, credentialVersion, cancellationToken) != 1)
        {
            return false;
        }

        await Factors(account).Where(factor => factor.Method == AuthenticatorMethod.RecoveryCode)
            .ExecuteDeleteAsync(cancellationToken);
        database.Authenticators.AddRange(factors);
        if (!await TrySaveAsync(cancellationToken))
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> TryRemoveFactorAsync(TenantAccountId account, long credentialVersion, Guid factorId,
        bool requireSecondFactor, CancellationToken cancellationToken)
    {
        CheckRoute(account.TenantId);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (await LockAccountAsync(account, credentialVersion, cancellationToken) != 1)
        {
            return false;
        }

        var active = Factors(account).Where(factor => factor.Status == AuthenticatorStatus.Enrolled);
        if (requireSecondFactor && !await active.AnyAsync(factor => factor.AuthenticatorId != factorId &&
            factor.Method != AuthenticatorMethod.RecoveryCode, cancellationToken))
        {
            return false;
        }

        var updated = await active.Where(factor => factor.AuthenticatorId == factorId)
            .ExecuteUpdateAsync(set => set.SetProperty(factor => factor.Status, AuthenticatorStatus.Revoked), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return updated == 1;
    }

    private IQueryable<Authenticator> Factors(TenantAccountId account) =>
        database.Authenticators.Where(factor => factor.TenantId == account.TenantId && factor.UserId == account.UserId);

    private IQueryable<Authenticator> MatchingFactor(Authenticator observed) =>
        Factors(new(observed.TenantId, observed.UserId)).Where(factor =>
            factor.AuthenticatorId == observed.AuthenticatorId && factor.Status == AuthenticatorStatus.Enrolled &&
            factor.Method == observed.Method);
}
