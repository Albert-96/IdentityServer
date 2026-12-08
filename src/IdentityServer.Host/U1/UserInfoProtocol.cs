using System.Net.Http.Headers;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class UserInfoProtocol(
    IHttpContextAccessor accessor, IServiceProvider services, IUserInfoTokenRoutes routes, TenantRoute route,
    TenantDiscovery discovery, TenantBinding binding, TenantSessionBinding issuanceSession)
    : IOpenIddictServerHandler<ValidateUserInfoRequestContext>,
      IOpenIddictServerHandler<HandleUserInfoRequestContext>,
      IOpenIddictServerHandler<GenerateTokenContext>,
      IOpenIddictServerHandler<ValidateTokenContext>
{
    private static readonly object PresentationItem = new();

    public async ValueTask HandleAsync(ValidateUserInfoRequestContext context)
    {
        if (accessor.HttpContext is not { } http || http.Request.Headers.Authorization.Count != 1 ||
            !AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization[0], out var authorization) ||
            !string.Equals(authorization.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(authorization.Scheme, "DPoP", StringComparison.OrdinalIgnoreCase) ||
            authorization.Parameter is not { Length: > 0 and <= 16384 } token ||
            http.Request.Query.ContainsKey(Parameters.AccessToken))
        {
            context.Reject(Errors.InvalidToken);
            return;
        }

        var tenantId = await routes.FindTenantAsync(token) ?? ReadLegacySignedTenant(token);
        if (tenantId is null && (string?)context.Request.GetParameter("tenant_hint") is { Length: > 0 and <= 63 } hint)
        {
            tenantId = (await discovery.FindActiveSlugAsync(hint, context.CancellationToken))?.TenantId;
        }

        if (tenantId is not { } tenant || await route.BindActiveAsync(tenant, context.CancellationToken) is null)
        {
            context.Reject(Errors.InvalidToken);
            return;
        }

        http.Items[PresentationItem] = new Presentation(authorization.Scheme, token);
        context.Request.AccessToken = token;
    }

    public async ValueTask HandleAsync(HandleUserInfoRequestContext context)
    {
        var principal = context.AccessTokenPrincipal;
        if (principal is null ||
            !Guid.TryParse(principal.GetClaim(IssuerClaims.Tenant), out var tenantId) || binding.TenantId != tenantId ||
            !Guid.TryParse(principal.GetClaim(Claims.Subject), out var userId) ||
            principal.GetClaim("subject_kind") is not (null or "user") ||
            !principal.GetScopes().Contains(Scopes.OpenId, StringComparer.Ordinal) ||
            !Guid.TryParse(principal.GetTokenId(), out var tokenId) ||
            accessor.HttpContext is not { } http || http.Items[PresentationItem] is not Presentation presentation)
        {
            context.Reject(Errors.InvalidToken);
            return;
        }

        var database = services.GetRequiredService<TenantDbContext>();
        var shared = services.GetRequiredService<ISharedAuthorizationState>();
        var sessions = services.GetRequiredService<AccountSessions>();
        var entry = await database.Tokens.AsNoTracking().SingleOrDefaultAsync(token =>
            token.TenantId == tenantId && token.Id == tokenId, context.CancellationToken);
        if (entry?.SessionId is not { } sessionId || await shared.GetSessionAsync(tenantId, sessionId) is not { } session ||
            session.UserId != userId || session.CredentialVersion != entry.CredentialVersion ||
            !await sessions.IsCurrentAsync(session, context.CancellationToken))
        {
            context.Reject(Errors.InvalidToken);
            return;
        }

        var proof = http.Request.Headers["DPoP"];
        var issuer = new Uri(services.GetRequiredService<IssuerSettings>().Issuer);
        if (!await services.GetRequiredService<ResourceTokenAuthorization>().AllowsPresentationAsync(principal,
            false, presentation.Scheme, presentation.Token, proof.Count == 1 ? proof[0] : null, http.Request.Method,
            new Uri(issuer, "/connect/userinfo"), context.CancellationToken))
        {
            context.Reject(Errors.InvalidToken);
            return;
        }

        var user = await database.Users.AsNoTracking().SingleOrDefaultAsync(account =>
            account.TenantId == tenantId && account.UserId == userId && account.AccountKind == AccountKind.Human &&
            account.Status == UserStatus.Active && account.CredentialVersion == session.CredentialVersion,
            context.CancellationToken);
        if (user is null)
        {
            context.Reject(Errors.InvalidToken);
            return;
        }

        var claims = await services.GetRequiredService<UserIdentityClaimPolicy>()
            .ReadAsync(user, principal.GetScopes().ToArray(), context.CancellationToken);
        context.Subject = userId.ToString();
        context.PreferredUsername = claims.PreferredUsername;
        context.Email = claims.Email;
        context.EmailVerified = null;
        http.Response.Headers.CacheControl = "no-store";
    }

    public async ValueTask HandleAsync(GenerateTokenContext context)
    {
        if (context.TokenType != TokenTypeIdentifiers.AccessToken || issuanceSession.Session is not { } session ||
            !context.Principal.GetScopes().Contains(Scopes.OpenId, StringComparer.Ordinal))
        {
            return;
        }

        if (context.Token is not { Length: > 0 } token || context.Principal.GetExpirationDate() is not { } expiry ||
            !await routes.IndexAsync(token, session.TenantId, expiry))
        {
            throw new SharedStateUnavailableException();
        }
    }

    public ValueTask HandleAsync(ValidateTokenContext context)
    {
        if (context.EndpointType == OpenIddictServerEndpointType.UserInfo)
        {
            // OpenIddict 7.9 only handles certificate confirmation here.
            // UserInfo always validates presentation itself before returning claims.
            context.DisableProofOfPossessionValidation = true;
        }

        return default;
    }

    // A legacy unencrypted JWT can supply a routing hint only. The native handler validates
    // its signature, and the UserInfo handler then compares the authenticated tenant.
    private static Guid? ReadLegacySignedTenant(string token)
    {
        if (token.Count(character => character == '.') != 2)
        {
            return null;
        }

        try
        {
            return new JsonWebToken(token).TryGetPayloadValue<string>(IssuerClaims.Tenant, out var tenant) &&
                Guid.TryParse(tenant, out var id) && id != Guid.Empty ? id : null;
        }
        catch (Exception error) when (error is ArgumentException or SecurityTokenException)
        {
            return null;
        }
    }

    private sealed record Presentation(string Scheme, string Token);
}
