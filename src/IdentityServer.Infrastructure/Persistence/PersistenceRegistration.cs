using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IdentityServer.Infrastructure.Persistence;

public static class PersistenceRegistration
{
    public static OpenIddictBuilder AddIdentityServerPersistence(this IServiceCollection services) =>
        services.AddIdentityServerPersistence(provider => provider.GetRequiredService<IConfiguration>().GetConnectionString("Catalog"));

    internal static OpenIddictBuilder AddIdentityServerPersistence(this IServiceCollection services, Func<string?> catalogConnectionString) =>
        services.AddIdentityServerPersistence(_ => catalogConnectionString());

    private static OpenIddictBuilder AddIdentityServerPersistence(this IServiceCollection services, Func<IServiceProvider, string?> catalogConnectionString)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<TenantBinding>();
        services.AddScoped<TenantOperationLease>();
        services.AddScoped<TenantMoveStore>();
        services.AddScoped<TenantProvisioningStore>();
        services.AddScoped<InitialPlatformAdministrators>();
        services.AddScoped<PlatformEmployeeRoles>();
        services.AddScoped<TenantAdministratorRoles>();
        services.AddScoped<TenantSessionBinding>();
        services.AddScoped<TenantFrameworkWrites>();
        services.AddScoped<ITenantCatalog, TenantCatalog>();
        services.AddScoped<TenantRoute>();
        services.AddScoped<ITenantAccounts, TenantAccounts>();
        services.AddScoped<TenantAccountStore>();
        services.AddScoped<IAccountActivationStore>(provider => provider.GetRequiredService<TenantAccountStore>());
        services.AddScoped<IAccountAuthenticationStore>(provider => provider.GetRequiredService<TenantAccountStore>());
        services.AddScoped<IAccountProofStore>(provider => provider.GetRequiredService<TenantAccountStore>());
        services.AddScoped<IAccountUserStore>(provider => provider.GetRequiredService<TenantAccountStore>());
        services.AddScoped<IClientRegistry, ClientRegistry>();
        services.AddScoped<IClientCredentials, ClientCredentialStore>();
        services.AddScoped<IAuthorizationSubjectData, AuthorizationSubjectData>();
        services.AddScoped<IAccountAuthorizationStore, AccountAuthorizationStore>();
        services.AddScoped<PrivacyStore>();
        services.AddScoped<IPrivacyStore>(provider => provider.GetRequiredService<PrivacyStore>());
        services.AddScoped<IAccountRestoreTarget>(provider => provider.GetRequiredService<PrivacyStore>());
        services.AddDbContext<CatalogDbContext>((provider, options) =>
        {
            var connection = catalogConnectionString(provider)
                ?? throw new InvalidOperationException("Configure the catalog database connection.");
            options.UseSqlServer(connection);
        });
        services.AddDbContext<TenantDbContext>((provider, options) =>
        {
            var connection = provider.GetRequiredService<TenantBinding>().ConnectionString
                ?? throw new InvalidOperationException("Resolve the tenant before creating the data context.");
            options.UseSqlServer(connection);
        });

        return services.AddOpenIddict().AddCore(options =>
        {
            options.UseEntityFrameworkCore()
                .UseDbContext<TenantDbContext>()
                .ReplaceDefaultEntities<TenantApplication, TenantGrant, TenantScope, TenantToken, Guid>();

            // The default manager cache uses client identifiers without a tenant key.
            options.DisableEntityCaching()
                .ReplaceApplicationManager<TenantApplication, TenantApplicationManager>()
                .ReplaceAuthorizationStore<TenantGrant, TenantGrantStore>(ServiceLifetime.Scoped)
                .ReplaceTokenStore<TenantToken, TenantTokenStore>(ServiceLifetime.Scoped);
        });
    }
}
