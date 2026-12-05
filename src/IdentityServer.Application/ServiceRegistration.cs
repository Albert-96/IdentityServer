using IdentityServer.Application.AdminPermissions;
using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityServer.Application;

public static class ServiceRegistration
{
    public static IServiceCollection AddServices(this IServiceCollection services)
    {
        services.AddScoped<TenantDiscovery>();
        services.AddScoped<LocalCredentials>();
        services.AddScoped<RegistrationPermission>();
        services.AddScoped<RegisterClient>();
        services.AddScoped<BrowserAuthorization>();
        services.AddScoped<AuditSubmissionService>();
        return services;
    }
}
