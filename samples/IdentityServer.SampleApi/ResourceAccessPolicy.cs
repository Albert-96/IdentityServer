using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace IdentityServer.SampleApi;

public static class ResourceAccessPolicy
{
    public static bool Allows(ClaimsPrincipal principal, Guid expectedTenant, string requiredScope) =>
        principal.Identity?.IsAuthenticated == true &&
        !principal.HasClaim(claim => claim.Type == "cnf") &&
        Guid.TryParse(principal.FindFirstValue("tenant_id"), out var tenant) && tenant == expectedTenant &&
        principal.FindAll("scope").Any(claim =>
            claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(requiredScope, StringComparer.Ordinal));

    public static TokenValidationParameters JwtParameters(string issuer, string audience) => new()
    {
        ValidIssuer = new Uri(issuer).AbsoluteUri,
        ValidAudience = audience,
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateIssuerSigningKey = true,
        ValidateLifetime = true,
        RequireSignedTokens = true,
        RequireExpirationTime = true,
        ClockSkew = TimeSpan.Zero,
        ValidTypes = ["at+jwt"],
        ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
    };
}
