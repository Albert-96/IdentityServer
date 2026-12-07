using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Authorization;

public sealed class AccountSessions(ITenantAccounts accounts, ISharedAuthorizationState sessions, IAccountSessionState sessionState,
    IAccountAuthorizationStore authorizations, AccountPolicies policies, TimeProvider clock)
{
    public async Task<bool> IsCurrentAsync(SharedSession session, CancellationToken cancellationToken)
    {
        if (!session.IsUsable(session.TenantId, session.UserId, clock.GetUtcNow()))
        {
            return false;
        }

        var member = await accounts.FindByIdAsync(session.TenantId, session.UserId, cancellationToken);
        return member is { Status: UserStatus.Active, AccountKind: AccountKind.Human } &&
            member.TenantId == session.TenantId && member.UserId == session.UserId && member.CredentialVersion == session.CredentialVersion;
    }

    public async Task<bool> IsSensitiveAccessAsync(SharedSession session, CancellationToken cancellationToken) =>
        Satisfies(session, policies.RequiredAssurance(session.TenantId, null), policies.Resolve(session.TenantId).SensitiveFreshness) &&
        await IsCurrentAsync(session, cancellationToken);

    public bool Satisfies(SharedSession session, AuthenticationAssurance required, TimeSpan? maxAge)
    {
        var now = clock.GetUtcNow();
        if (!session.IsUsable(session.TenantId, session.UserId, now) || session.Assurance < required)
        {
            return false;
        }

        return maxAge is null || session.AuthenticatedAt is { } authenticated && authenticated <= now &&
            now - authenticated <= maxAge;
    }

    public SharedSession Mint(TenantAccountId owner, AuthenticationAssurance assurance, long version)
    {
        var now = clock.GetUtcNow();
        var policy = policies.Resolve(owner.TenantId);
        var absolute = now + policy.AbsoluteWindow;
        var idle = now + (policy.IdleWindow < policy.AbsoluteWindow ? policy.IdleWindow : policy.AbsoluteWindow);
        return new(Guid.NewGuid(), owner.TenantId, owner.UserId, SessionStatus.Active, absolute)
        {
            AuthenticatedAt = now, Assurance = assurance, CredentialVersion = version,
            IdleExpiresAt = idle, AbsoluteExpiresAt = absolute,
        };
    }

    public async Task<AccountSessionPage?> ReadAsync(SharedSession session, string? cursor, CancellationToken cancellationToken)
    {
        if (!await IsCurrentAsync(session, cancellationToken))
        {
            return null;
        }

        var page = await sessionState.ReadSessionsAsync(new(session.TenantId, session.UserId), cursor);
        return page with { Sessions = page.Sessions.Where(value => value.CredentialVersion == session.CredentialVersion).ToArray() };
    }

    public async Task<bool> RevokeAsync(SharedSession session, Guid selectedSessionId, CancellationToken cancellationToken)
    {
        var owner = new TenantAccountId(session.TenantId, session.UserId);
        if (!await IsCurrentAsync(session, cancellationToken) || !await sessionState.TryEndSessionAsync(owner, selectedSessionId))
        {
            return false;
        }

        await authorizations.RevokeSessionRefreshAsync(owner, selectedSessionId, cancellationToken);
        return true;
    }

    public async Task<bool> IsRefreshAllowedAsync(TenantAccountId owner, Guid grantId, Guid sessionId, long version,
        CancellationToken cancellationToken) =>
        await sessions.GetSessionAsync(owner.TenantId, sessionId) is { } session && session.UserId == owner.UserId &&
        session.CredentialVersion == version && await IsCurrentAsync(session, cancellationToken) &&
        await authorizations.IsRefreshBindingActiveAsync(owner, grantId, sessionId, version, cancellationToken);
}
