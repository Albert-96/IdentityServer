using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using OpenIddict.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class TenantGrantStore(
    IMemoryCache cache,
    IOpenIddictEntityFrameworkCoreContext context,
    IOptionsMonitor<OpenIddictEntityFrameworkCoreOptions> options,
    TenantBinding binding)
    : OpenIddictEntityFrameworkCoreAuthorizationStore<TenantGrant, TenantApplication, TenantToken, Guid>(cache, context, options)
{
    public override ValueTask<TenantGrant> InstantiateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var tenantId = binding.TenantId ?? throw new InvalidOperationException("Authorization requires a tenant route.");
        return ValueTask.FromResult(new TenantGrant { TenantId = tenantId });
    }

    public override ValueTask CreateAsync(TenantGrant authorization, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(authorization.Subject, out var userId))
        {
            throw new InvalidOperationException("The authorization subject must be a tenant member identifier.");
        }

        authorization.UserId = userId;
        return base.CreateAsync(authorization, cancellationToken);
    }
}

public sealed class TenantTokenStore(
    IMemoryCache cache,
    IOpenIddictEntityFrameworkCoreContext context,
    IOptionsMonitor<OpenIddictEntityFrameworkCoreOptions> options,
    TenantBinding binding)
    : OpenIddictEntityFrameworkCoreTokenStore<TenantToken, TenantApplication, TenantGrant, Guid>(cache, context, options)
{
    public override ValueTask<TenantToken> InstantiateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var tenantId = binding.TenantId ?? throw new InvalidOperationException("Token storage requires a tenant route.");
        return ValueTask.FromResult(new TenantToken { TenantId = tenantId });
    }
}
