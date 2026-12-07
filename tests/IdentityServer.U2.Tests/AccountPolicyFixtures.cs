using System.Security.Cryptography;
using System.Text;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using Microsoft.AspNetCore.DataProtection;

namespace IdentityServer.U2.Tests;

internal sealed class PolicyFixture : ITenantAccounts
{
    public PolicyFixture()
    {
        Account = new(Guid.NewGuid(), Guid.NewGuid(), "member@example.test", "MEMBER@EXAMPLE.TEST",
            UserStatus.Active, AccountKind.Human, "boundary-verifier");
        Proofs = new(new EphemeralDataProtectionProvider(), Clock);
    }

    public TenantUser Account { get; set; }
    public TenantAccountId Owner => new(Account.TenantId, Account.UserId);
    public PolicyClock Clock { get; } = new();
    public AccountProofProtection Proofs { get; }
    public AccountPolicies Policies { get; } = new(AccountPolicy.Default, new Dictionary<Guid, AccountPolicy>(),
        new Dictionary<(Guid, Guid), AuthenticationAssurance>(), new HashSet<string> { PasswordDigest("known leaked credential") });
    public AccountAuthFixture Shared { get; } = new();
    public AccountSessions Sessions => new(this, Shared, Shared, Shared, Policies, Clock);

    public Task<TenantUser?> FindByNameAsync(Guid tenantId, string normalizedName, CancellationToken cancellationToken) =>
        Task.FromResult<TenantUser?>(normalizedName == Account.UserName ? Account : null);

    public Task<TenantUser?> FindByIdAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<TenantUser?>(userId == Account.UserId ? Account : null);

    public Task<bool> HasRegistrationPermissionAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(false);

    private static string PasswordDigest(string password) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
}

internal sealed class PolicyClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.Parse("2030-03-01T10:00:00Z");
    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class AccountAuthFixture : ISharedAuthorizationState, IAccountSessionState, IAccountAuthorizationStore
{
    private readonly HashSet<(string Operation, Guid Tenant, string Identity)> used = [];
    public Dictionary<Guid, SharedSession> Sessions { get; } = [];
    public List<AccountConsent> Consent { get; } = [];
    public List<Guid> SessionRevocations { get; } = [];

    public Task<SharedSession?> GetSessionAsync(Guid tenantId, Guid sessionId) =>
        Task.FromResult(Sessions.GetValueOrDefault(sessionId) is { } record && record.TenantId == tenantId ? record : null);
    public Task StoreSessionAsync(SharedSession session) { Sessions.Add(session.SessionId, session); return Task.CompletedTask; }
    public Task<bool> AllowAttemptAsync(string operation, Guid tenantId, string identity, int limit, TimeSpan window) =>
        Task.FromResult(used.Add((operation, tenantId, identity)));
    public Task<bool> CreateRequestAsync(BrowserAuthorizationRequest request) => throw new NotSupportedException();
    public Task<BrowserAuthorizationRequest?> GetRequestAsync(Guid requestId) => throw new NotSupportedException();
    public Task<bool> ReplaceRequestAsync(BrowserAuthorizationRequest existing, BrowserAuthorizationRequest replacement) =>
        throw new NotSupportedException();
    public Task<bool> IndexCodeAsync(string code, AuthorizationCodeRoute route) => throw new NotSupportedException();
    public Task<AuthorizationCodeRoute?> GetCodeRouteAsync(string code) => throw new NotSupportedException();

    public Task<AccountSessionPage> ReadSessionsAsync(TenantAccountId owner, string? cursor) =>
        Task.FromResult(new AccountSessionPage(Sessions.Values.Where(value => value.TenantId == owner.TenantId &&
            value.UserId == owner.UserId && value.Status == SessionStatus.Active).ToArray(), null));
    public Task<bool> TryEndSessionAsync(TenantAccountId owner, Guid sessionId)
    {
        if (!Sessions.TryGetValue(sessionId, out var current) || current.TenantId != owner.TenantId || current.UserId != owner.UserId)
        {
            return Task.FromResult(false);
        }

        Sessions[sessionId] = current with { Status = SessionStatus.Revoked };
        return Task.FromResult(true);
    }

    public Task<SharedSession?> RenewIdleAsync(SharedSession session, TimeSpan idleWindow) => throw new NotSupportedException();

    public Task<bool> TryRecordConsentAsync(AccountConsent consent, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Consent.Add(consent);
        return Task.FromResult(true);
    }

    public Task<bool> IsGrantActiveAsync(AccountConsent consent, CancellationToken cancellationToken) =>
        Task.FromResult(Consent.Contains(consent));

    public Task<AccountGrantPage> ReadGrantsAsync(TenantAccountId owner, Guid? cursor, CancellationToken cancellationToken) =>
        Task.FromResult(new AccountGrantPage(Consent.Where(value => value.Owner == owner)
            .Select(value => new AccountGrant(value.OperationId, value.ApplicationId, "fixture", null, value.Scopes, false)).ToArray(), null));

    public Task<bool> RevokeGrantAsync(TenantAccountId owner, Guid grantId, CancellationToken cancellationToken) =>
        Task.FromResult(Consent.RemoveAll(value => value.Owner == owner && value.OperationId == grantId) > 0);

    public Task RevokeSessionRefreshAsync(TenantAccountId owner, Guid sessionId, CancellationToken cancellationToken)
    {
        SessionRevocations.Add(sessionId);
        return Task.CompletedTask;
    }

    public Task<bool> IsRefreshBindingActiveAsync(TenantAccountId owner, Guid grantId, Guid sessionId,
        long credentialVersion, CancellationToken cancellationToken) =>
        Task.FromResult(Consent.Any(value => value.Owner == owner && value.OperationId == grantId));
}
