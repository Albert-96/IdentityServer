using IdentityServer.Application.Authorization;
using System.Security.Claims;
using System.Text.Json;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Authorization;
using IdentityServer.Infrastructure.Persistence;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using Microsoft.IdentityModel.JsonWebTokens;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class DPoPTokenType(IHttpContextAccessor accessor) : IOpenIddictServerHandler<ApplyTokenResponseContext>,
    IOpenIddictServerHandler<GenerateTokenContext>
{
    internal static readonly object ItemKey = new();

    public ValueTask HandleAsync(ApplyTokenResponseContext context)
    {
        if (context.Response.AccessToken is not null && accessor.HttpContext?.Items.ContainsKey(ItemKey) == true)
        {
            context.Response.TokenType = "DPoP";
        }

        return default;
    }

    public ValueTask HandleAsync(GenerateTokenContext context)
    {
        if (context.TokenType == TokenTypeIdentifiers.AccessToken && accessor.HttpContext?.Items[ItemKey] is string key)
        {
            if (context.Principal.Identity is not ClaimsIdentity identity)
            {
                throw new InvalidOperationException("Proof-bound token issuance requires an access token identity.");
            }

            foreach (var claim in identity.FindAll("cnf").ToArray())
            {
                identity.RemoveClaim(claim);
            }

            identity.AddClaim(new Claim("cnf", JsonSerializer.Serialize(new { jkt = key }), JsonClaimValueTypes.Json));
        }

        return default;
    }
}

internal sealed class BindTenantForToken(ISharedAuthorizationState state, TenantRoute route, TenantDiscovery discovery,
    IRefreshTokenRoutes refreshRoutes, IServiceProvider services)
    : IOpenIddictServerHandler<ValidateTokenRequestContext>
{
    public async ValueTask HandleAsync(ValidateTokenRequestContext context)
    {
        if (context.EndpointType != OpenIddictServerEndpointType.Token)
        {
            return;
        }

        Guid? expectedTenantId;
        if (context.Request.IsAuthorizationCodeGrantType())
        {
            expectedTenantId = context.Request.Code is { Length: > 0 and < 8192 } code
                ? (await state.GetCodeRouteAsync(code))?.TenantId
                : null;
        }
        else if (context.Request.IsClientCredentialsGrantType() || context.Request.IsDeviceCodeGrantType() ||
            context.Request.IsTokenExchangeGrantType())
        {
            var hint = (string?)context.Request.GetParameter("tenant_hint");
            expectedTenantId = hint is { Length: > 0 and <= 63 }
                ? (await discovery.FindActiveSlugAsync(hint, context.CancellationToken))?.TenantId
                : null;
        }
        else if (context.Request.IsRefreshTokenGrantType())
        {
            expectedTenantId = context.Request.RefreshToken is { Length: > 0 and < 8192 } token
                ? await refreshRoutes.FindTenantAsync(token)
                : null;
        }
        else
        {
            return;
        }

        if (expectedTenantId is not { } tenantId || await route.BindActiveAsync(tenantId, context.CancellationToken) is null)
        {
            context.Reject(context.Request.IsClientCredentialsGrantType() || context.Request.IsTokenExchangeGrantType()
                ? Errors.InvalidClient : Errors.InvalidGrant);
            return;
        }

        if (!await state.AllowAttemptAsync("token", tenantId, context.ClientId ?? "", 40, TimeSpan.FromMinutes(1)))
        {
            context.Reject(Errors.TemporarilyUnavailable, "The token service is temporarily unavailable.");
        }
        else if (context.Request.IsDeviceCodeGrantType())
        {
            await ValidateDevicePollAsync(context, tenantId);
        }
    }

    private async ValueTask ValidateDevicePollAsync(ValidateTokenRequestContext context, Guid tenantId)
    {
        var cancellationToken = context.CancellationToken;
        var tokens = services.GetRequiredService<IOpenIddictTokenManager>();
        if (context.Request.ClientId is not { Length: > 0 } clientId ||
            context.Request.DeviceCode is not { Length: > 0 and < 8192 } code ||
            await tokens.FindByReferenceIdAsync(code, cancellationToken) is not { } token ||
            !(await tokens.GetPropertiesAsync(token, cancellationToken)).TryGetValue(
                DeviceProtocolRouting.TransactionClaim, out var transaction) ||
            transaction.ValueKind != System.Text.Json.JsonValueKind.String || !transaction.TryGetGuid(out var transactionId))
        {
            context.Reject(Errors.InvalidGrant);
            return;
        }

        var (outcome, approved) = await services.GetRequiredService<DeviceAuthorizationStore>()
            .PollAsync(tenantId, transactionId, clientId, cancellationToken, consumeApproval: false);
        if (outcome == DevicePollOutcome.Approved && approved is not null &&
            services.GetRequiredService<IHttpContextAccessor>().HttpContext is { } http)
        {
            http.Items[DeviceProtocolRouting.ApprovedPollItem] = approved;
        }
        else
        {
            context.Reject(outcome switch
            {
                DevicePollOutcome.SlowDown => Errors.SlowDown,
                DevicePollOutcome.Pending => Errors.AuthorizationPending,
                DevicePollOutcome.Expired => Errors.ExpiredToken,
                DevicePollOutcome.Denied => Errors.AccessDenied,
                _ => Errors.InvalidGrant,
            });
        }
    }
}

internal sealed class IndexIssuedRefresh(IRefreshTokenRoutes routes, TenantSessionBinding session)
    : IOpenIddictServerHandler<GenerateTokenContext>
{
    public async ValueTask HandleAsync(GenerateTokenContext context)
    {
        if (context.TokenType != TokenTypeIdentifiers.RefreshToken)
        {
            return;
        }

        if (session.Session is not { } current || context.Principal.GetExpirationDate() is not { } expiry ||
            string.IsNullOrEmpty(context.Token) || !await routes.IndexAsync(context.Token, current.TenantId, expiry))
        {
            throw new SharedStateUnavailableException();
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
