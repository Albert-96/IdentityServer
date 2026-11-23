using IdentityServer.SampleApi;
using Microsoft.AspNetCore.Authentication.JwtBearer;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
var settings = builder.Configuration.GetRequiredSection("Sample");
var issuer = settings["Issuer"] ?? throw new InvalidOperationException("Configure Sample:Issuer.");
var audience = settings["Audience"] ?? throw new InvalidOperationException("Configure Sample:Audience.");
var requiredScope = settings["Scope"] ?? throw new InvalidOperationException("Configure Sample:Scope.");
var tenant = Guid.Parse(settings["TenantId"] ?? throw new InvalidOperationException("Configure Sample:TenantId."));
var otherTenant = Guid.Parse(settings["OtherTenantId"] ?? throw new InvalidOperationException("Configure Sample:OtherTenantId."));
if (tenant == Guid.Empty || otherTenant == Guid.Empty || tenant == otherTenant)
{
    throw new InvalidOperationException("Configure two distinct sample resource tenants.");
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.Authority = issuer;
    options.Audience = audience;
    options.MapInboundClaims = false;
    options.IncludeErrorDetails = false;
    options.TokenValidationParameters = ResourceAccessPolicy.JwtParameters(issuer, audience);
});
builder.Services.AddAuthorization();
var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/resource", (HttpContext context) => Authorize(context, tenant)).RequireAuthorization();
app.MapGet("/resource/other-tenant", (HttpContext context) => Authorize(context, otherTenant)).RequireAuthorization();
app.Run();

IResult Authorize(HttpContext context, Guid expectedTenant) =>
    ResourceAccessPolicy.Allows(context.User, expectedTenant, requiredScope)
        ? Results.Ok(new { authorized = true })
        : Results.StatusCode(StatusCodes.Status403Forbidden);
