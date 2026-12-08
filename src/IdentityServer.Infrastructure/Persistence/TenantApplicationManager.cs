using IdentityServer.Application.ClientRegistry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Core;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class TenantApplicationManager(
    IOpenIddictApplicationCache<TenantApplication> cache,
    ILogger<OpenIddictApplicationManager<TenantApplication>> logger,
    IOptionsMonitor<OpenIddictCoreOptions> options,
    IOpenIddictApplicationStore<TenantApplication> store,
    IServiceProvider services,
    TimeProvider clock)
    : OpenIddictApplicationManager<TenantApplication>(cache, logger, options, store)
{
    public override async ValueTask<bool> ValidateClientSecretAsync(TenantApplication application, string secret,
        CancellationToken cancellationToken = default)
    {
        if (application.ClientType != ClientTypes.Confidential || application.ClientSecret is not { Length: > 0 } current)
        {
            return await base.ValidateClientSecretAsync(application, secret, cancellationToken);
        }

        if (await ValidateClientSecretAsync(secret, current, cancellationToken))
        {
            return true;
        }

        var database = services.GetRequiredService<TenantDbContext>();
        var now = clock.GetUtcNow();
        var predecessor = await database.ClientCredentials.AsNoTracking().Where(credential =>
            credential.TenantId == application.TenantId && credential.ApplicationId == application.Id &&
            credential.Status == ClientCredentialStatus.Overlap && credential.ExpiresAt > now)
            .Select(credential => credential.VerificationMaterial).SingleOrDefaultAsync(cancellationToken);
        return predecessor is { Length: > 0 }
            && await ValidateClientSecretAsync(secret, predecessor, cancellationToken);
    }
}
