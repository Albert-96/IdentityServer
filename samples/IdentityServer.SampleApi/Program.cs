using IdentityServer.SampleApi;
using System.Security.Cryptography.X509Certificates;
using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;
using IdentityServer.Infrastructure.SharedState;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
var settings = builder.Configuration.GetRequiredSection("Sample");
var issuer = ReadHttpsOrigin(settings["Issuer"], "Issuer");
var audience = settings["Audience"] ?? throw new InvalidOperationException("Configure Sample:Audience.");
var requiredScope = settings["Scope"] ?? throw new InvalidOperationException("Configure Sample:Scope.");
var tenant = Guid.Parse(settings["TenantId"] ?? throw new InvalidOperationException("Configure Sample:TenantId."));
var otherTenant = Guid.Parse(settings["OtherTenantId"] ?? throw new InvalidOperationException("Configure Sample:OtherTenantId."));
if (tenant == Guid.Empty || otherTenant == Guid.Empty || tenant == otherTenant)
{
    throw new InvalidOperationException("Configure two distinct sample resource tenants.");
}

var mode = settings["ValidationMode"] ?? "jwt";
if (mode is not ("jwt" or "jwe" or "introspection"))
{
    throw new InvalidOperationException("Choose jwt, jwe, or introspection as Sample:ValidationMode.");
}

var publicOrigin = settings["PublicOrigin"] is { } origin ? ReadHttpsOrigin(origin, "PublicOrigin") : null;
var requireDPoP = settings.GetValue<bool>("RequireDPoP");
builder.Services.AddSingleton(TimeProvider.System);
if (settings["ReplayRedis"] is { Length: > 0 } redis && settings["ReplayNamespace"] is { Length: > 0 } deployment)
{
    builder.Services.AddDataProtection();
    builder.Services.AddSingleton(Options.Create(new RedisAuthorizationOptions { Namespace = deployment }));
    builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    {
        var connection = ConfigurationOptions.Parse(redis);
        connection.AbortOnConnectFail = false;
        connection.BacklogPolicy = BacklogPolicy.FailFast;
        return ConnectionMultiplexer.Connect(connection);
    });
    builder.Services.AddSingleton<IDPoPReplayStore, RedisAuthorizationState>();
}
else
{
    builder.Services.AddSingleton<IDPoPReplayStore, UnavailableReplayStore>();
}

builder.Services.AddSingleton<DPoPProofValidator>();
builder.Services.AddSingleton<ResourceTokenAuthorization>();
using var decrypt = mode == "jwe" ? X509CertificateLoader.LoadPkcs12FromFile(
    Required("DecryptionCertificatePath"), Required("DecryptionCertificatePassword")) : null;
if (mode == "introspection")
{
    var clientId = Required("IntrospectionClientId");
    if (!string.Equals(clientId, audience, StringComparison.Ordinal))
    {
        throw new InvalidOperationException("The introspection client must be the configured resource audience.");
    }

    builder.Services.AddSingleton(new ResourceIntrospectionSettings(
        issuer, clientId, Required("IntrospectionClientSecret"), Required("TenantHint")));
    builder.Services.AddHttpClient<ResourceIntrospection>(client => client.Timeout = TimeSpan.FromSeconds(3))
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
}
else
{
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
    {
        options.Authority = issuer.AbsoluteUri;
        options.Audience = audience;
        options.MapInboundClaims = false;
        options.IncludeErrorDetails = false;
        options.TokenValidationParameters = ResourceAccessPolicy.JwtParameters(issuer.AbsoluteUri, audience);
        if (decrypt is not null)
        {
            options.TokenValidationParameters.TokenDecryptionKey = new X509SecurityKey(decrypt);
            // IdentityModel runs the same validator for JWE content encryption and
            // the inner JWS signature. Pin each algorithm to its own operation.
            options.TokenValidationParameters.AlgorithmValidator = static (algorithm, _, token, _) =>
                token is JsonWebToken jwt && (jwt.IsEncrypted
                    ? algorithm == SecurityAlgorithms.Aes256CbcHmacSha512 && jwt.Alg == SecurityAlgorithms.RsaOAEP
                    : algorithm == SecurityAlgorithms.RsaSha256);
        }

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (ResourceCredential.Read(context.Request) is { } credential)
                {
                    context.Token = credential.Token;
                }
                else
                {
                    context.NoResult();
                }

                return Task.CompletedTask;
            },
            OnAuthenticationFailed = context =>
            {
                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Sample.TokenValidation")
                    .LogWarning("Access token validation failed ({FailureType}).", context.Exception.GetType().Name);
                return Task.CompletedTask;
            },
        };
    });
}

var app = builder.Build();
app.MapGet("/resource", (Delegate)((HttpContext context) => AuthorizeAsync(context, tenant, OAuthSubjectKind.User)));
app.MapGet("/resource/other-tenant", (Delegate)((HttpContext context) => AuthorizeAsync(context, otherTenant, OAuthSubjectKind.User)));
app.MapGet("/resource/service", (Delegate)((HttpContext context) => AuthorizeAsync(context, tenant, OAuthSubjectKind.Service)));
app.Run();

async Task<IResult> AuthorizeAsync(HttpContext context, Guid expectedTenant, OAuthSubjectKind subjectKind)
{
    if (ResourceCredential.Read(context.Request) is not { } credential ||
        mode == "jwe" && credential.Token.Count(character => character == '.') != 4)
    {
        return Results.Unauthorized();
    }

    var requestAborted = context.RequestAborted;
    var principal = mode == "introspection"
        ? await context.RequestServices.GetRequiredService<ResourceIntrospection>().AuthenticateAsync(credential.Token, requestAborted)
        : (await context.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme)).Principal;
    if (principal is null)
    {
        return Results.Unauthorized();
    }

    var proofs = context.Request.Headers["DPoP"];
    var proof = proofs.Count == 1 ? proofs[0] : null;
    var target = publicOrigin is null ? null :
        new Uri(publicOrigin.GetLeftPart(UriPartial.Authority) + context.Request.Path.ToUriComponent());
    var policy = new ResourceTokenPolicy(expectedTenant, audience, requiredScope, subjectKind, requireDPoP);
    var authorization = context.RequestServices.GetRequiredService<ResourceTokenAuthorization>();
    return await authorization.AllowsAsync(principal, policy, credential.Scheme, credential.Token, proof,
        context.Request.Method, target, requestAborted)
        ? Results.Ok(new { authorized = true })
        : Results.StatusCode(StatusCodes.Status403Forbidden);
}

string Required(string key) => settings[key] is { Length: > 0 } value ? value
    : throw new InvalidOperationException($"Configure Sample:{key}.");

static Uri ReadHttpsOrigin(string? value, string key) =>
    Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
    uri.AbsolutePath == "/" && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) &&
    string.IsNullOrEmpty(uri.UserInfo)
        ? uri
        : throw new InvalidOperationException($"Configure Sample:{key} as a fixed HTTPS origin.");

internal sealed class UnavailableReplayStore : IDPoPReplayStore
{
    public Task<bool> TryReserveAsync(string proofKey, string proofId, TimeSpan lifetime, CancellationToken cancellationToken) =>
        Task.FromResult(false);
}
