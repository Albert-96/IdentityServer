using System.Security.Claims;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Host.U1;

internal static class ProtocolEndpoints
{
    public static void MapProtocolEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/connect/authorize", AuthorizeAsync);
        endpoints.MapPost("/connect/token", ExchangeAsync);
    }

    private static async Task<IResult> AuthorizeAsync(
        HttpContext context, ISharedAuthorizationState state, TimeProvider clock,
        BrowserAuthorization authorization, ITenantAccounts accounts, IClientRegistry clients)
    {
        if (context.Items[BrowserFlowMiddleware.RequestItem] is not BrowserAuthorizationRequest request ||
            request.TenantId is not { } tenantId || request.UserId is not { } user ||
            !await IsActiveMemberAsync(accounts, tenantId, user, context.RequestAborted) ||
            await authorization.MatchClientAsync(tenantId, request, context.RequestAborted) is not { } client ||
            client.ApplicationId != request.ApplicationId)
        {
            return Reject(Errors.AccessDenied);
        }

        var requestedScopes = request.Scopes.Where(scope => scope != Scopes.OpenId).ToArray();
        var audiences = await clients.ReadScopeAudiencesAsync(tenantId, requestedScopes, context.RequestAborted);
        if (requestedScopes.Any(scope => !audiences.ContainsKey(scope)))
        {
            return Reject(Errors.InvalidScope);
        }

        if (request.Expiry <= clock.GetUtcNow() ||
            !await state.ReplaceRequestAsync(request, request with { Status = BrowserRequestStatus.CodeIssued }))
        {
            return Reject(Errors.AccessDenied);
        }

        var identity = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        identity.AddClaim(new Claim(Claims.Subject, user.ToString()));
        identity.AddClaim(new Claim(IssuerClaims.Tenant, tenantId.ToString()));
        identity.AddClaim(new Claim(IssuerClaims.Session, request.SessionId!.Value.ToString()));
        identity.AddClaim(new Claim(IssuerClaims.Flow, request.RequestId.ToString()));
        var principal = new ClaimsPrincipal(identity)
            .SetScopes(request.Scopes)
            .SetResources(audiences.Values.Distinct(StringComparer.Ordinal))
            .SetDestinations(claim => claim.Type == IssuerClaims.Tenant ? [Destinations.AccessToken, Destinations.IdentityToken] : []);

        return Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static async Task<IResult> ExchangeAsync(
        HttpContext context, ISharedAuthorizationState state, TimeProvider clock,
        BrowserAuthorization authorization, ITenantAccounts accounts, IClientRegistry clients)
    {
        var exchange = context.GetOpenIddictServerRequest();
        var codeAuthentication = await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var principal = codeAuthentication.Principal;
        if (exchange is null || principal is null || !exchange.IsAuthorizationCodeGrantType() ||
            !IssuerClaims.TryReadSession(principal, out var tenantId, out var user, out var sessionId) ||
            !Guid.TryParse(principal.GetClaim(IssuerClaims.Flow), out var flow) ||
            await state.GetRequestAsync(flow) is not { Status: BrowserRequestStatus.CodeIssued } request ||
            await state.GetSessionAsync(tenantId, sessionId) is not { } session ||
            !BrowserAuthorization.IsBoundToSession(request, session, clock.GetUtcNow()) ||
            !string.Equals(request.ClientId, exchange.ClientId, StringComparison.Ordinal) ||
            !await IsActiveMemberAsync(accounts, tenantId, user, context.RequestAborted))
        {
            return Reject(Errors.InvalidGrant);
        }

        if (await authorization.MatchClientAsync(tenantId, request, context.RequestAborted) is not { } client ||
            request.ApplicationId != client.ApplicationId)
        {
            return Reject(Errors.InvalidGrant);
        }

        var requestedScopes = request.Scopes.Where(scope => scope != Scopes.OpenId).ToArray();
        var audiences = await clients.ReadScopeAudiencesAsync(tenantId, requestedScopes, context.RequestAborted);
        if (requestedScopes.Any(scope => !audiences.ContainsKey(scope)))
        {
            return Reject(Errors.InvalidGrant);
        }

        principal.SetResources(audiences.Values.Distinct(StringComparer.Ordinal));
        return Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static async Task<bool> IsActiveMemberAsync(
        ITenantAccounts accounts, Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        await accounts.FindByIdAsync(tenantId, userId, cancellationToken) is
            { Status: UserStatus.Active, AccountKind: AccountKind.Human } user && user.TenantId == tenantId;

    private static IResult Reject(string error) =>
        Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
        }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
}
