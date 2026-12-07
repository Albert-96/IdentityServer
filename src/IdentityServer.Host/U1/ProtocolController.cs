using System.Security.Claims;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Host.U2;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;
using Microsoft.AspNetCore.Mvc;

namespace IdentityServer.Host.U1;

[ApiController]
[Route("connect")]
public sealed class ProtocolController : ControllerBase
{
    [HttpGet("authorize")]
    public async Task<IResult> AuthorizeAsync(
        [FromServices] ISharedAuthorizationState state,
        [FromServices] TimeProvider clock,
        [FromServices] BrowserAuthorization authorization,
        [FromServices] IClientRegistry clients)
    {
        var context = HttpContext;
        if (context.Items[BrowserFlowMiddleware.RequestItem] is not BrowserAuthorizationRequest request ||
            request.TenantId is not { } tenantId || request.UserId is not { } user || request.SessionId is not { } sessionId ||
            await state.GetSessionAsync(tenantId, sessionId) is not { } session ||
            !await AllowsAuthorizationAsync(context, request, session) ||
            request.MaximumAge is { } allowedAge && allowedAge > TimeSpan.Zero &&
                !context.RequestServices.GetRequiredService<AccountSessions>().Satisfies(session, request.RequestedAssurance, allowedAge) ||
            await authorization.MatchClientAsync(tenantId, request, context.RequestAborted) is not { } client ||
            client.ApplicationId != request.ApplicationId)
        {
            return Reject(Errors.AccessDenied);
        }

        if (!await ConsentActiveAsync(context, request, session, client))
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
        if (session.AuthenticatedAt is { } authenticatedAt)
        {
            identity.AddClaim(new Claim(Claims.AuthenticationTime, authenticatedAt.ToUnixTimeSeconds()
                .ToString(System.Globalization.CultureInfo.InvariantCulture), ClaimValueTypes.Integer64));
        }

        var principal = new ClaimsPrincipal(identity)
            .SetScopes(request.Scopes)
            .SetResources(audiences.Values.Distinct(StringComparer.Ordinal))
            .SetDestinations(claim => claim.Type switch
            {
                IssuerClaims.Tenant => [Destinations.AccessToken, Destinations.IdentityToken],
                IssuerClaims.Session or Claims.AuthenticationTime => [Destinations.IdentityToken],
                _ => [],
            });
        if (!AccountBrowserSignIn.IsExempt(request, client, context.RequestServices.GetRequiredService<IssuerSettings>()))
        {
            principal.SetAuthorizationId(request.RequestId.ToString());
        }

        context.RequestServices.GetRequiredService<TenantSessionBinding>().Bind(session);

        return Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    [HttpPost("token")]
    public async Task<IResult> ExchangeAsync(
        [FromServices] ISharedAuthorizationState state,
        [FromServices] TimeProvider clock,
        [FromServices] BrowserAuthorization authorization,
        [FromServices] IClientRegistry clients)
    {
        var context = HttpContext;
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
            !await AllowsAuthorizationAsync(context, request, session))
        {
            return Reject(Errors.InvalidGrant);
        }

        if (await authorization.MatchClientAsync(tenantId, request, context.RequestAborted) is not { } client ||
            request.ApplicationId != client.ApplicationId || !await ConsentActiveAsync(context, request, session, client))
        {
            return Reject(Errors.InvalidGrant);
        }

        var requestedScopes = request.Scopes.Where(scope => scope != Scopes.OpenId).ToArray();
        var audiences = await clients.ReadScopeAudiencesAsync(tenantId, requestedScopes, context.RequestAborted);
        if (requestedScopes.Any(scope => !audiences.ContainsKey(scope)))
        {
            return Reject(Errors.InvalidGrant);
        }

        context.RequestServices.GetRequiredService<TenantSessionBinding>().Bind(session);
        principal.SetResources(audiences.Values.Distinct(StringComparer.Ordinal));
        return Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static async Task<bool> AllowsAuthorizationAsync(HttpContext context, BrowserAuthorizationRequest request, SharedSession session)
    {
        var services = context.RequestServices;
        var sessions = services.GetRequiredService<AccountSessions>();
        return BrowserAuthorization.IsBoundToSession(request, session, services.GetRequiredService<TimeProvider>().GetUtcNow()) &&
            sessions.Satisfies(session, AccountBrowserSignIn.Required(services.GetRequiredService<AccountPolicies>(), request), null) &&
            await sessions.IsCurrentAsync(session, context.RequestAborted);
    }

    private static Task<bool> ConsentActiveAsync(HttpContext context, BrowserAuthorizationRequest request,
        SharedSession session, ClientPolicy client)
    {
        var services = context.RequestServices;
        return AccountBrowserSignIn.IsExempt(request, client, services.GetRequiredService<IssuerSettings>())
            ? Task.FromResult(true)
            : services.GetRequiredService<IAccountAuthorizationStore>().IsGrantActiveAsync(new(new(session.TenantId, session.UserId),
                client.ApplicationId, request.RequestId, request.Scopes), context.RequestAborted);
    }

    private static IResult Reject(string error) =>
        Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
        }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
}
