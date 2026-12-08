using IdentityServer.Application.Authorization;
using IdentityServer.Application.Tenants;
using IdentityServer.Infrastructure.Persistence;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class PushedAuthorizationRouting(
    TenantRoute route, TenantDiscovery discovery, TenantBinding binding, IPushedAuthorizationRoutes routes,
    ISharedAuthorizationState shared, IHttpContextAccessor accessor, TimeProvider clock)
    : IOpenIddictServerHandler<ValidatePushedAuthorizationRequestContext>,
      IOpenIddictServerHandler<ApplyPushedAuthorizationResponseContext>
{
    internal static readonly object BrowserReference = new();

    public async ValueTask HandleAsync(ValidatePushedAuthorizationRequestContext context)
    {
        if ((string?)context.Request.GetParameter("tenant_hint") is not { Length: > 0 and <= 63 } hint ||
            await discovery.FindActiveSlugAsync(hint, context.CancellationToken) is not { } tenant ||
            await route.BindActiveAsync(tenant.TenantId, context.CancellationToken) is null)
        {
            context.Reject(Errors.InvalidClient);
            return;
        }

        var address = accessor.HttpContext?.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!await shared.AllowAttemptAsync("par", tenant.TenantId, address, 60, TimeSpan.FromMinutes(1)))
        {
            context.Reject(Errors.TemporarilyUnavailable);
        }
    }

    public async ValueTask HandleAsync(ApplyPushedAuthorizationResponseContext context)
    {
        if (context.Response.RequestUri is not { } reference)
        {
            return;
        }

        if (context.Request?.ClientId is not { } clientId || binding.TenantId is not { } tenantId ||
            context.Response.ExpiresIn is not { } lifetime || lifetime <= 0 ||
            !await routes.IndexAsync(reference, new(tenantId, clientId, clock.GetUtcNow().AddSeconds(lifetime))))
        {
            throw new SharedStateUnavailableException();
        }
    }
}
