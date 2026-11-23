using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;
using IdentityServer.Infrastructure.Persistence;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class BindTenantForToken(ISharedAuthorizationState state, TenantRoute route)
    : IOpenIddictServerHandler<ValidateTokenRequestContext>
{
    public async ValueTask HandleAsync(ValidateTokenRequestContext context)
    {
        if (context.EndpointType != OpenIddictServerEndpointType.Token || !context.Request.IsAuthorizationCodeGrantType())
        {
            return;
        }

        var expected = context.Request.Code is { Length: > 0 and < 8192 } code
            ? await state.GetCodeRouteAsync(code)
            : null;

        if (expected is null || await route.BindActiveAsync(expected.TenantId, context.CancellationToken) is null)
        {
            context.Reject(Errors.InvalidGrant, "The authorization code is unavailable.");
            return;
        }

        if (!await state.AllowAttemptAsync("token", expected.TenantId, context.ClientId ?? "", 40, TimeSpan.FromMinutes(1)))
        {
            context.Reject(Errors.TemporarilyUnavailable, "The token service is temporarily unavailable.");
        }
    }
}

internal sealed class IndexIssuedCode(ISharedAuthorizationState state, IHttpContextAccessor accessor, TimeProvider clock)
    : IOpenIddictServerHandler<GenerateTokenContext>
{
    public async ValueTask HandleAsync(GenerateTokenContext context)
    {
        if (context.TokenType != TokenTypeIdentifiers.Private.AuthorizationCode)
        {
            return;
        }

        var request = accessor.HttpContext?.Items[BrowserFlowMiddleware.RequestItem] as BrowserAuthorizationRequest;
        if (request?.TenantId is not { } tenantId || string.IsNullOrWhiteSpace(context.Token))
        {
            throw new InvalidOperationException("Authorization code issuance requires a tenant-bound browser flow.");
        }

        var codeExpiry = clock.GetUtcNow().AddMinutes(2);
        var expiry = request.Expiry < codeExpiry ? request.Expiry : codeExpiry;
        if (!await state.IndexCodeAsync(context.Token, new AuthorizationCodeRoute(request.RequestId, tenantId, expiry)))
        {
            throw new SharedStateUnavailableException();
        }
    }
}
