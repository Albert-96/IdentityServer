using System.Security.Claims;
using IdentityServer.Host.U1;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace IdentityServer.Host.U4;

internal sealed record SignedAdministrativeToken(string Value, ClaimsPrincipal Principal)
{
    internal static async Task<SignedAdministrativeToken?> ReadAsync(HttpContext http, string audience)
    {
        const string bearer = "Bearer ";
        var authorization = http.Request.Headers.Authorization;
        if (authorization.Count != 1 || authorization[0] is not { Length: > 7 and <= 8192 } credential ||
            !credential.StartsWith(bearer, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var services = http.RequestServices;
        var settings = services.GetRequiredService<IssuerSettings>();
        var clock = services.GetRequiredService<TimeProvider>();
        var keys = services.GetRequiredService<IssuerSigningKeys>();
        var token = credential[bearer.Length..];
        var validated = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = settings.Issuer,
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
            IssuerSigningKeys = keys.AllVerificationKeys(clock.GetUtcNow()),
        });
        return validated.IsValid && validated.ClaimsIdentity is { } identity
            ? new SignedAdministrativeToken(token, new ClaimsPrincipal(identity))
            : null;
    }
}
