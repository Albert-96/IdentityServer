using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.Application.Authorization;

public sealed class AccountConsentService(IAccountAuthorizationStore grants, AccountSessions sessions, TimeProvider clock)
{
    public async Task<bool> ApproveAsync(SharedSession session, ClientPolicy client, BrowserAuthorizationRequest request,
        CancellationToken cancellationToken) =>
        request.ApplicationId == client.ApplicationId && client.TenantId == session.TenantId &&
        string.Equals(request.ClientId, client.ClientId, StringComparison.Ordinal) &&
        request.Scopes.All(scope => scope == "openid" || client.Scopes.Contains(scope, StringComparer.Ordinal)) &&
        BrowserAuthorization.IsBoundToSession(request, session, clock.GetUtcNow()) &&
        await sessions.IsCurrentAsync(session, cancellationToken) &&
        await grants.TryRecordConsentAsync(new(new(session.TenantId, session.UserId), client.ApplicationId,
            request.RequestId, request.Scopes, session.CredentialVersion), clock.GetUtcNow(), cancellationToken);

    public async Task<AccountGrantPage?> ReadAsync(SharedSession session, Guid? cursor, CancellationToken cancellationToken) =>
        await sessions.IsCurrentAsync(session, cancellationToken)
            ? await grants.ReadGrantsAsync(new(session.TenantId, session.UserId), cursor, cancellationToken) : null;

    public async Task<bool> RevokeAsync(SharedSession session, Guid grantId, CancellationToken cancellationToken) =>
        await sessions.IsCurrentAsync(session, cancellationToken) &&
        await grants.RevokeGrantAsync(new(session.TenantId, session.UserId), grantId, cancellationToken);
}
