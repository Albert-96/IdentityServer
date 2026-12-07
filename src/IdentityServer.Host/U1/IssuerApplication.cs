using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using OpenTelemetry.Exporter;
using OpenIddict.Server;
using OpenTelemetry.Logs;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal static class IssuerApplication
{
    public static void AddServices(this WebApplicationBuilder builder, OpenIddictBuilder oidc, IssuerSettings settings,
        X509Certificate2 signingCertificate, X509Certificate2 encryptionCertificate)
    {
        var services = builder.Services;
        services.AddSingleton(settings);
        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddHealthChecks();
        services.AddControllers(options => options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true);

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
        oidc.AddServer(options =>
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
            options.AddEventHandler<HandleConfigurationRequestContext>(handler => handler.UseInlineHandler(context =>
            {
                context.EndSessionEndpoint = new Uri(new Uri(settings.Issuer), "/connect/logout");
                return default;
            }).SetOrder(int.MaxValue - 100));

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

        services.AddSingleton<BrowserFlowProtection>();
    }
}
