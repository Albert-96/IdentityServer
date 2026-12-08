using System.Security.Cryptography;
using IdentityServer.SampleClient;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
var settings = builder.Configuration.GetRequiredSection("Sample");
var authority = settings["Issuer"] ?? throw new InvalidOperationException("Configure Sample:Issuer.");
var clientId = settings["ClientId"] ?? throw new InvalidOperationException("Configure Sample:ClientId.");
var secret = settings["ClientSecret"] ?? throw new InvalidOperationException("Configure Sample:ClientSecret.");
var scope = settings["Scope"] ?? throw new InvalidOperationException("Configure Sample:Scope.");
var apiUri = new Uri(settings["Api"] ?? throw new InvalidOperationException("Configure Sample:Api."));
var enableInvalidVerifier = builder.Environment.IsDevelopment() && settings.GetValue<bool>("EnableInvalidVerifierScenario");
builder.Services.AddAuthorization();
builder.Services.AddHttpClient("sample-api", http => http.BaseAddress = apiUri);
builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
}).AddCookie(options =>
{
    options.Cookie.Name = "__Host-IdentitySampleClient";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
}).AddOpenIdConnect(options =>
{
    options.PushedAuthorizationBehavior = PushedAuthorizationBehavior.Disable;
    options.Authority = authority;
    options.ClientId = clientId;
    options.ClientSecret = secret;
    options.ResponseType = OpenIdConnectResponseType.Code;
    options.ResponseMode = OpenIdConnectResponseMode.Query;
    options.UsePkce = true;
    options.SaveTokens = true;
    options.GetClaimsFromUserInfoEndpoint = false;
    options.Scope.Clear();
    options.Scope.Add("openid");
    options.Scope.Add(scope);
    if (settings["TenantHint"] is { Length: > 0 } tenantHint)
    {
        options.Events.OnRedirectToIdentityProvider = context =>
        {
            context.ProtocolMessage.SetParameter("tenant_hint", tenantHint);
            return Task.CompletedTask;
        };
    }

    if (enableInvalidVerifier)
    {
        options.Events.OnAuthorizationCodeReceived = context =>
        {
            if (context.Properties?.Items.ContainsKey("u1-invalid-verifier") == true)
            {
                context.TokenEndpointRequest!.SetParameter("code_verifier", Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32)));
            }

            return Task.CompletedTask;
        };
    }

    options.Events.OnRemoteFailure = async context =>
    {
        context.HandleResponse();
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsync("The sample application could not complete sign-in.", context.HttpContext.RequestAborted);
    };
});
var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapSampleRoutes();
app.Run();
