using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public interface IAccountAuthenticationStore
{
    Task<bool> RecordPasswordAttemptAsync(TenantUser observed, DateTimeOffset now, bool succeeded,
        int maximumFailures, TimeSpan lockoutDuration, CancellationToken cancellationToken);
    Task<IReadOnlyList<Authenticator>> ReadFactorsAsync(TenantAccountId account, CancellationToken cancellationToken);
    Task<Authenticator?> ReadPasskeyAsync(Guid tenantId, byte[] credentialId, CancellationToken cancellationToken);
    Task<bool> TryAddFactorAsync(TenantAccountId account, long credentialVersion, Authenticator factor,
        CancellationToken cancellationToken);
    Task<bool> TryAdvanceFactorAsync(Authenticator observed, long acceptedStep, string? protectedMaterial,
        CancellationToken cancellationToken);
    Task<bool> TryConsumeCodeAsync(Authenticator observed, CancellationToken cancellationToken);
    Task<bool> TryReplaceRecoveryCodesAsync(TenantAccountId account, long credentialVersion,
        IReadOnlyList<Authenticator> factors, CancellationToken cancellationToken);
    Task<bool> TryRemoveFactorAsync(TenantAccountId account, long credentialVersion, Guid factorId,
        bool requireSecondFactor, CancellationToken cancellationToken);
}
