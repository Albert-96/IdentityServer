using IdentityServer.Application.Tenants;
using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class AccessTokenFormat(IHttpContextAccessor accessor, IOptionsMonitor<OpenIddictServerOptions> options)
    : IOpenIddictServerHandler<GenerateTokenContext>
{
    internal static readonly object ItemKey = new();
    private static readonly object RequireProofItem = new();

    internal static bool RequiresProof(HttpContext context) => context.Items.ContainsKey(RequireProofItem);

    public ValueTask HandleAsync(GenerateTokenContext context)
    {
        if (context.TokenType != TokenTypeIdentifiers.AccessToken ||
            accessor.HttpContext?.Items[ItemKey] is not OAuthTokenFormat format || format == OAuthTokenFormat.Jwt)
        {
            return default;
        }

        if (format == OAuthTokenFormat.Opaque)
        {
            context.CreateTokenEntry = true;
            context.IsReferenceToken = true;
            context.PersistTokenPayload = true;
        }
        else
        {
            context.CreateTokenEntry = true;
            context.PersistTokenPayload = false;
        }

        context.EncryptionCredentials = options.CurrentValue.EncryptionCredentials.FirstOrDefault()
            ?? throw new InvalidOperationException("The selected access token format requires an issuer encryption key.");
        return default;
    }

    internal static async Task<bool> SetAsync(HttpContext context, Guid tenantId, string[] audiences)
    {
        if (audiences.Length == 0)
        {
            return true;
        }

        var database = context.RequestServices.GetRequiredService<TenantDbContext>();
        var policies = await database.ApiResources.AsNoTracking()
            .Where(resource => resource.TenantId == tenantId && audiences.Contains(resource.Name))
            .Select(resource => new { resource.TokenPolicy, resource.RequireDPoP })
            .ToArrayAsync(context.RequestAborted);
        if (policies.Length != audiences.Length ||
            policies.Select(resource => resource.TokenPolicy).Distinct(StringComparer.Ordinal).ToArray() is not [var policy])
        {
            return false;
        }

        var format = policy switch
        {
            "signed" => OAuthTokenFormat.Jwt,
            "encrypted" => OAuthTokenFormat.EncryptedJwt,
            "opaque" => OAuthTokenFormat.Opaque,
            _ => (OAuthTokenFormat?)null,
        };
        if (!format.HasValue)
        {
            return false;
        }

        if (format == OAuthTokenFormat.EncryptedJwt)
        {
            if (audiences is not [var audience] ||
                context.RequestServices.GetRequiredService<ResourceEncryptionKeys>().Find(tenantId, audience,
                    context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow()) is not { } resourceKey)
            {
                return false;
            }

            context.Items[ResourceEncryptedAccessToken.CredentialsItem] = resourceKey;
        }

        context.Items[ItemKey] = format.Value;
        if (policies.Any(resource => resource.RequireDPoP))
        {
            context.Items[RequireProofItem] = true;
        }

        return true;
    }
}

internal sealed class ValidateIntrospectionSession(
    TenantDbContext database, ISharedAuthorizationState shared, AccountSessions sessions)
    : IOpenIddictServerHandler<HandleIntrospectionRequestContext>
{
    public async ValueTask HandleAsync(HandleIntrospectionRequestContext context)
    {
        var principal = context.GenericTokenPrincipal;
        if (principal is null || !Guid.TryParse(principal.GetClaim(Claims.Subject), out var userId))
        {
            return;
        }

        if (!Guid.TryParse(principal.GetTokenId(), out var tokenId) ||
            !Guid.TryParse(principal.GetClaim(IssuerClaims.Tenant), out var tenantId) ||
            await database.Tokens.AsNoTracking().SingleOrDefaultAsync(token => token.TenantId == tenantId &&
                token.Id == tokenId, context.CancellationToken) is not { SessionId: { } sessionId } token ||
            await shared.GetSessionAsync(tenantId, sessionId) is not { } session || session.UserId != userId ||
            session.CredentialVersion != token.CredentialVersion ||
            !await sessions.IsCurrentAsync(session, context.CancellationToken))
        {
            context.Reject(Errors.InvalidToken);
        }
    }
}

internal sealed class TokenAdministrationRouting(TenantRoute route, TenantDiscovery discovery) :
    IOpenIddictServerHandler<ValidateIntrospectionRequestContext>,
    IOpenIddictServerHandler<ValidateRevocationRequestContext>
{
    public async ValueTask HandleAsync(ValidateIntrospectionRequestContext context)
    {
        if (!await BindAsync(context.Request, context.CancellationToken))
        {
            context.Reject(Errors.InvalidClient);
        }
    }

    public async ValueTask HandleAsync(ValidateRevocationRequestContext context)
    {
        if (!await BindAsync(context.Request, context.CancellationToken))
        {
            context.Reject(Errors.InvalidClient);
        }
    }

    private async Task<bool> BindAsync(OpenIddictRequest request, CancellationToken cancellationToken)
    {
        var hint = (string?)request.GetParameter("tenant_hint");
        return hint is { Length: > 0 and <= 63 } &&
            await discovery.FindActiveSlugAsync(hint, cancellationToken) is { } tenant &&
            await route.BindActiveAsync(tenant.TenantId, cancellationToken) is not null;
    }
}
