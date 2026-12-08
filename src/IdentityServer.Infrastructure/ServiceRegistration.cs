using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Audit;
using IdentityServer.Infrastructure.Persistence;
using IdentityServer.Infrastructure.SharedState;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace IdentityServer.Infrastructure;

public static class ServiceRegistration
{
    public static OpenIddictBuilder AddServices(this IServiceCollection services, Func<string?> catalogConnectionString,
        string redisEndpoint, string deployment)
    {
        services.AddScoped<IPasswordHasher<TenantUser>, PasswordHasher<TenantUser>>();
        services.AddScoped<ICredentialVerifier, IdentityCredentialVerifier>();
        services.AddSingleton<IAuditSink, StructuredAuditSink>();
        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var connection = ConfigurationOptions.Parse(redisEndpoint);
            connection.AbortOnConnectFail = false;
            connection.BacklogPolicy = BacklogPolicy.FailFast;
            return ConnectionMultiplexer.Connect(connection);
        });
        services.AddSingleton(Options.Create(new RedisAuthorizationOptions { Namespace = deployment }));
        services.AddSingleton<RedisAuthorizationState>();
        services.AddSingleton<ISharedAuthorizationState>(provider => provider.GetRequiredService<RedisAuthorizationState>());
        services.AddSingleton<IAccountSessionState>(provider => provider.GetRequiredService<RedisAuthorizationState>());
        services.AddSingleton<IDPoPReplayStore>(provider => provider.GetRequiredService<RedisAuthorizationState>());
        services.AddSingleton<IRefreshTokenRoutes>(provider => provider.GetRequiredService<RedisAuthorizationState>());
        services.AddSingleton<IUserInfoTokenRoutes>(provider => provider.GetRequiredService<RedisAuthorizationState>());
        services.AddSingleton<IPushedAuthorizationRoutes>(provider => provider.GetRequiredService<RedisAuthorizationState>());
        services.AddSingleton<IClientAssertionReplayStore>(provider => provider.GetRequiredService<RedisAuthorizationState>());
        return services.AddIdentityServerPersistence(catalogConnectionString);
    }
}
