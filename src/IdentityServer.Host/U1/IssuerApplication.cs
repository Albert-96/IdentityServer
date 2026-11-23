using System.Security.Cryptography.X509Certificates;
using IdentityServer.Application.AdminPermissions;
using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Audit;
using IdentityServer.Infrastructure.Persistence;
using IdentityServer.Infrastructure.SharedState;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OpenTelemetry.Exporter;
using OpenIddict.Server;
using OpenTelemetry.Logs;
using StackExchange.Redis;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal static class IssuerApplication
{
    public static void AddIssuer(this WebApplicationBuilder builder, IssuerSettings settings,
        X509Certificate2 signingCertificate, X509Certificate2 encryptionCertificate)
    {
        var services = builder.Services;
        services.AddSingleton(settings);
        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddHealthChecks();

        builder.Logging.AddFilter("OpenIddict", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        if (builder.Configuration["IdentityServer:OtlpEndpoint"] is { Length: > 0 } endpoint)
        {
            builder.Logging.AddFilter<OpenTelemetryLoggerProvider>((category, _) => category == "IdentityServer.Audit.Tier2");
            builder.Logging.AddOpenTelemetry(options => options.AddOtlpExporter(exporter =>
            {
                exporter.Endpoint = new Uri(endpoint);
                exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
            }));
        }

        AddBrowserServices(services, settings, encryptionCertificate);
        AddApplicationServices(services);
        services.AddIdentityServerPersistence().AddServer(options =>
        {
            options.SetIssuer(new Uri(settings.Issuer))
                .SetAuthorizationEndpointUris("/connect/authorize")
                .SetTokenEndpointUris("/connect/token")
                .SetConfigurationEndpointUris("/.well-known/openid-configuration")
                .SetJsonWebKeySetEndpointUris("/.well-known/jwks")
                .AllowAuthorizationCodeFlow()
                .RequireProofKeyForCodeExchange()
                .RegisterScopes(Scopes.OpenId)
                .SetAuthorizationCodeLifetime(TimeSpan.FromMinutes(2))
                .SetAccessTokenLifetime(TimeSpan.FromMinutes(10))
                .SetIdentityTokenLifetime(TimeSpan.FromMinutes(10))
                .AddSigningCertificate(signingCertificate)
                .AddEncryptionCertificate(encryptionCertificate)
                .DisableAccessTokenEncryption();

            options.AddEventHandler<ValidateTokenRequestContext>(handler => handler.UseScopedHandler<BindTenantForToken>()
                .SetOrder(OpenIddictServerHandlers.Exchange.ValidateScopes.Descriptor.Order - 100));
            options.AddEventHandler<GenerateTokenContext>(handler => handler.UseScopedHandler<IndexIssuedCode>()
                .SetOrder(OpenIddictServerHandlers.Protection.AttachTokenPayload.Descriptor.Order + 100));

            options.UseAspNetCore()
                .EnableAuthorizationEndpointPassthrough()
                .EnableTokenEndpointPassthrough();
        });
    }

    private static void AddBrowserServices(IServiceCollection services, IssuerSettings settings, X509Certificate2 encryptionCertificate)
    {
        services.AddDataProtection()
            .SetApplicationName(settings.Deployment)
            .PersistKeysToFileSystem(new DirectoryInfo(settings.KeyRingPath))
            .ProtectKeysWithCertificate(encryptionCertificate);

        services.AddAuthentication(IssuerClaims.CookieScheme)
            .AddCookie(IssuerClaims.CookieScheme, cookie =>
            {
                cookie.Cookie.Name = "__Host-IdentityServerSession";
                cookie.Cookie.Path = "/";
                cookie.Cookie.HttpOnly = true;
                cookie.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                cookie.Cookie.SameSite = SameSiteMode.Lax;
                cookie.ExpireTimeSpan = TimeSpan.FromHours(1);
                cookie.SlidingExpiration = false;
            });
        services.AddAuthorization();
        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-Token";
            options.Cookie.Name = "__Host-IdentityServerAntiforgery";
            options.Cookie.Path = "/";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
        });

        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var connection = ConfigurationOptions.Parse(settings.Redis);
            connection.AbortOnConnectFail = false;
            connection.BacklogPolicy = BacklogPolicy.FailFast;
            return ConnectionMultiplexer.Connect(connection);
        });
        services.AddSingleton(Options.Create(new RedisAuthorizationOptions { Namespace = settings.Deployment }));
        services.AddSingleton<ISharedAuthorizationState, RedisAuthorizationState>();
        services.AddSingleton<BrowserFlowProtection>();
    }

    private static void AddApplicationServices(IServiceCollection services)
    {
        services.AddScoped<TenantDiscovery>();
        services.AddScoped<IPasswordHasher<TenantUser>, PasswordHasher<TenantUser>>();
        services.AddScoped<ICredentialVerifier, IdentityCredentialVerifier>();
        services.AddScoped<LocalCredentials>();
        services.AddScoped<RegistrationPermission>();
        services.AddScoped<RegisterClient>();
        services.AddScoped<BrowserAuthorization>();
        services.AddScoped<AuditSubmissionService>();
        services.AddSingleton<IAuditSink, StructuredAuditSink>();
    }
}
