using IdentityServer.Application.ClientRegistry;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.Application.Authorization;

public sealed class BrowserAuthorization(IClientRegistry clients, TimeProvider clock)
{
    public async Task<ClientPolicy?> MatchClientAsync(
        Guid tenantId, BrowserAuthorizationRequest request, CancellationToken cancellationToken)
    {
        if (request.Status is not (BrowserRequestStatus.Pending or BrowserRequestStatus.CodeIssued) ||
            request.Expiry <= clock.GetUtcNow() ||
            (request.TenantId is { } fixedTenant && fixedTenant != tenantId))
        {
            return null;
        }

        var client = await clients.FindAsync(tenantId, request.ClientId, cancellationToken);
        if (request.DeviceVerification is { TransactionId: var transactionId })
        {
            return transactionId != Guid.Empty && request.Status == BrowserRequestStatus.Pending &&
                request.TenantId == tenantId && client?.TenantId == tenantId && request.ApplicationId == client.ApplicationId &&
                client.Grants.Contains("urn:ietf:params:oauth:grant-type:device_code", StringComparer.Ordinal) &&
                request.Scopes.All(scope => scope == "openid" || client.Scopes.Contains(scope, StringComparer.Ordinal))
                ? client
                : null;
        }

        if (client?.TenantId != tenantId ||
            !IsS256Challenge(request.CodeChallenge) ||
            !client.RedirectUris.Contains(request.RedirectUri, StringComparer.Ordinal) ||
            !client.Grants.Contains("authorization_code", StringComparer.Ordinal) ||
            request.Scopes.Any(scope => scope != "openid" && !client.Scopes.Contains(scope, StringComparer.Ordinal)))
        {
            return null;
        }

        return client.FirstParty && await clients.RequiresScopeConsentAsync(tenantId, request.Scopes, cancellationToken)
            ? client with { ScopeConsentRequired = true } : client;
    }

    public static bool IsS256Challenge(string? value) =>
        value is { Length: 43 } && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    public static bool IsConsentExempt(ClientPolicy client, IReadOnlySet<string> explicitlyExemptClients) =>
        client.FirstParty && !client.ScopeConsentRequired && explicitlyExemptClients.Contains(client.ClientId);

    public static bool IsBoundToSession(BrowserAuthorizationRequest request, SharedSession session, DateTimeOffset now) =>
        request.TenantId == session.TenantId && request.UserId == session.UserId &&
        request.SessionId == session.SessionId && session.IsUsable(session.TenantId, session.UserId, now) &&
        request.Expiry > now;
}
