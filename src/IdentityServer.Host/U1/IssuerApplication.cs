using System.Security.Cryptography.X509Certificates;
using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;
using IdentityServer.Infrastructure.Persistence;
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
        services.AddHttpContextAccessor();
        services.AddScoped<DPoPProofValidator>();
        services.AddScoped<ResourceTokenAuthorization>();
        services.AddScoped<UserIdentityClaimPolicy>();
        services.AddScoped<DeviceAuthorizationStore>();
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
                .SetUserInfoEndpointUris("/connect/userinfo")
                .SetIntrospectionEndpointUris("/connect/introspect")
                .SetRevocationEndpointUris("/connect/revoke")
                .SetDeviceAuthorizationEndpointUris("/connect/device")
                .SetPushedAuthorizationEndpointUris("/connect/par")
                .SetEndUserVerificationEndpointUris("/connect/device/verify")
                .SetConfigurationEndpointUris("/.well-known/openid-configuration")
                .SetJsonWebKeySetEndpointUris("/.well-known/jwks")
                .AllowAuthorizationCodeFlow()
                .AllowClientCredentialsFlow()
                .AllowRefreshTokenFlow()
                .AllowDeviceAuthorizationFlow()
                .AllowTokenExchangeFlow()
                .SetDeviceCodeLifetime(DeviceProtocolRouting.Lifetime)
                .SetUserCodeLifetime(DeviceProtocolRouting.Lifetime)
                .RequireProofKeyForCodeExchange()
                .RegisterScopes(Scopes.OpenId)
                .SetAuthorizationCodeLifetime(TimeSpan.FromMinutes(2))
                .SetAccessTokenLifetime(TimeSpan.FromMinutes(10))
                .SetIdentityTokenLifetime(TimeSpan.FromMinutes(10))
                .SetRefreshTokenLifetime(RefreshTokenWindow.Sliding)
                .SetRefreshTokenReuseLeeway(TimeSpan.FromSeconds(10))
                .AddSigningCertificate(signingCertificate)
                .AddEncryptionCertificate(encryptionCertificate)
                .DisableAccessTokenEncryption();

            options.AddEventHandler<ValidateTokenRequestContext>(handler => handler.UseScopedHandler<BindTenantForToken>()
                .SetOrder(OpenIddictServerHandlers.Exchange.ValidateScopes.Descriptor.Order - 100));
            options.AddEventHandler<ValidateTokenContext>(handler => handler.UseScopedHandler<ClientAssertionAuthentication>()
                .SetOrder(OpenIddictServerHandlers.Protection.ResolveTokenValidationParameters.Descriptor.Order + 200));
            options.AddEventHandler<ProcessAuthenticationContext>(handler => handler.UseScopedHandler<ClientAssertionAuthentication>()
                .SetOrder(OpenIddictServerHandlers.ValidateClientAssertionIssuer.Descriptor.Order + 100));
            options.AddEventHandler<ApplyTokenResponseContext>(handler => handler.UseScopedHandler<DPoPTokenType>()
                .SetOrder(int.MinValue + 100));
            options.AddEventHandler<GenerateTokenContext>(handler => handler.UseScopedHandler<DPoPTokenType>()
                .SetOrder(OpenIddictServerHandlers.Protection.AttachTokenSubject.Descriptor.Order - 100));
            options.Configure(configuration => configuration.SubjectTokenTypes.Add(TokenTypeIdentifiers.AccessToken));
            options.RemoveEventHandler(OpenIddictServerHandlers.Exchange.ValidateAudiences.Descriptor);
            options.RemoveEventHandler(OpenIddictServerHandlers.Exchange.ValidateResources.Descriptor);
            options.AddEventHandler<ValidateTokenRequestContext>(handler => handler.UseScopedHandler<ValidateExchangeTargets>()
                .SetOrder(OpenIddictServerHandlers.Exchange.ValidateAudiences.Descriptor.Order));
            options.AddEventHandler<HandleTokenRequestContext>(handler => handler.UseScopedHandler<TokenExchangeRouting>()
                .SetOrder(OpenIddictServerHandlers.Exchange.AttachPrincipal.Descriptor.Order + 100));
            options.AddEventHandler<ApplyTokenResponseContext>(handler => handler.UseScopedHandler<TokenExchangeRouting>()
                .SetOrder(int.MinValue + 101));
            options.AddEventHandler<ValidateDeviceAuthorizationRequestContext>(handler => handler.UseScopedHandler<DeviceProtocolRouting>()
                .SetOrder(int.MinValue + 100));
            options.AddEventHandler<ValidatePushedAuthorizationRequestContext>(handler => handler.UseScopedHandler<PushedAuthorizationRouting>()
                .SetOrder(int.MinValue + 100));
            options.AddEventHandler<ApplyPushedAuthorizationResponseContext>(handler => handler.UseScopedHandler<PushedAuthorizationRouting>()
                .SetOrder(int.MinValue + 100));
            options.AddEventHandler<ValidateEndUserVerificationRequestContext>(handler => handler.UseScopedHandler<DeviceProtocolRouting>()
                .SetOrder(int.MinValue + 100));
            options.AddEventHandler<HandleDeviceAuthorizationRequestContext>(handler => handler.UseScopedHandler<DeviceProtocolRouting>()
                .SetOrder(int.MaxValue - 100));
            options.RemoveEventHandler(OpenIddictServerHandlers.AttachAuthorization.Descriptor);
            options.AddEventHandler<ProcessSignInContext>(handler => handler.UseScopedHandler<AttachUserAuthorization>()
                .AddFilter<OpenIddictServerHandlerFilters.RequireAuthorizationStorageEnabled>()
                .AddFilter<OpenIddictServerHandlerFilters.RequireDegradedModeDisabled>()
                .SetOrder(OpenIddictServerHandlers.AttachAuthorization.Descriptor.Order));
            options.AddEventHandler<ApplyDeviceAuthorizationResponseContext>(handler => handler.UseScopedHandler<DeviceProtocolRouting>()
                .SetOrder(int.MinValue + 100));
            options.AddEventHandler<ValidateIntrospectionRequestContext>(handler => handler.UseScopedHandler<TokenAdministrationRouting>()
                .SetOrder(OpenIddictServerHandlers.Introspection.ValidateAuthentication.Descriptor.Order - 100));
            options.AddEventHandler<ValidateRevocationRequestContext>(handler => handler.UseScopedHandler<TokenAdministrationRouting>()
                .SetOrder(OpenIddictServerHandlers.Revocation.ValidateAuthentication.Descriptor.Order - 100));
            options.RemoveEventHandler(OpenIddictServerHandlers.Revocation.RevokeToken.Descriptor);
            options.AddEventHandler<HandleRevocationRequestContext>(handler => handler.UseScopedHandler<ClientTokenRevocation>()
                .SetOrder(OpenIddictServerHandlers.Revocation.RevokeToken.Descriptor.Order));
            options.AddEventHandler<HandleIntrospectionRequestContext>(handler => handler.UseScopedHandler<ValidateIntrospectionSession>()
                .SetOrder(OpenIddictServerHandlers.Introspection.AttachPrincipal.Descriptor.Order + 100));
            options.AddEventHandler<GenerateTokenContext>(handler => handler.UseScopedHandler<AccessTokenFormat>()
                .SetOrder(OpenIddictServerHandlers.Protection.AttachSecurityCredentials.Descriptor.Order + 100));
            options.AddEventHandler<GenerateTokenContext>(handler => handler.UseScopedHandler<RefreshTokenExpiration>()
                .SetOrder(OpenIddictServerHandlers.Protection.CreateTokenEntry.Descriptor.Order - 100));
            options.AddEventHandler<GenerateTokenContext>(handler => handler.UseScopedHandler<ResourceEncryptedAccessToken>()
                .SetOrder(OpenIddictServerHandlers.Protection.GenerateIdentityModelToken.Descriptor.Order + 100));
            options.AddEventHandler<ValidateTokenContext>(handler => handler.UseScopedHandler<ResourceEncryptedAccessToken>()
                .SetOrder(OpenIddictServerHandlers.Protection.ValidateReferenceTokenIdentifier.Descriptor.Order - 100));
            options.AddEventHandler<GenerateTokenContext>(handler => handler.UseScopedHandler<IndexIssuedCode>()
                .SetOrder(OpenIddictServerHandlers.Protection.AttachTokenPayload.Descriptor.Order + 100));
            options.AddEventHandler<GenerateTokenContext>(handler => handler.UseScopedHandler<IndexIssuedRefresh>()
                .SetOrder(OpenIddictServerHandlers.Protection.AttachTokenPayload.Descriptor.Order + 101));
            options.AddEventHandler<ValidateUserInfoRequestContext>(handler => handler.UseScopedHandler<UserInfoProtocol>()
                .SetOrder(int.MinValue + 100));
            options.RemoveEventHandler(OpenIddictServerHandlers.UserInfo.AttachClaims.Descriptor);
            options.AddEventHandler<HandleUserInfoRequestContext>(handler => handler.UseScopedHandler<UserInfoProtocol>()
                .SetOrder(OpenIddictServerHandlers.UserInfo.AttachClaims.Descriptor.Order + 100));
            options.AddEventHandler<ValidateTokenContext>(handler => handler.UseScopedHandler<UserInfoProtocol>()
                .SetOrder(OpenIddictServerHandlers.Protection.ValidateProofOfPossession.Descriptor.Order - 100));
            options.AddEventHandler<GenerateTokenContext>(handler => handler.UseScopedHandler<UserInfoProtocol>()
                .SetOrder(OpenIddictServerHandlers.Protection.AttachTokenPayload.Descriptor.Order + 102));
            options.AddEventHandler<HandleJsonWebKeySetRequestContext>(handler => handler.UseScopedHandler<PublishIssuerSigningKeys>()
                .SetOrder(OpenIddictServerHandlers.Discovery.AttachSigningKeys.Descriptor.Order + 100));
            options.AddEventHandler<ValidateTokenContext>(handler => handler.UseScopedHandler<PublishIssuerSigningKeys>()
                .SetOrder(OpenIddictServerHandlers.Protection.ResolveTokenValidationParameters.Descriptor.Order + 100));
            options.AddEventHandler<HandleConfigurationRequestContext>(handler => handler.UseInlineHandler(context =>
            {
                context.EndSessionEndpoint = new Uri(new Uri(settings.Issuer), "/connect/logout");
                return default;
            }).SetOrder(int.MaxValue - 100));

            options.UseAspNetCore()
                .EnableAuthorizationEndpointPassthrough()
                .EnableEndUserVerificationEndpointPassthrough()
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
