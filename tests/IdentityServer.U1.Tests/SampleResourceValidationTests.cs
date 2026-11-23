using System.Security.Claims;
using System.Security.Cryptography;
using IdentityServer.SampleApi;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace IdentityServer.U1.Tests;

public sealed class SampleResourceValidationTests
{
    private const string Issuer = "https://localhost:7443/";
    private const string Audience = "sample-api";
    private const string Scope = "sample.read";
    private static readonly Guid TenantId = Guid.NewGuid();

    [Theory]
    [InlineData("valid", true)]
    [InlineData("another-tenant", false)]
    [InlineData("wrong-audience", false)]
    [InlineData("missing-scope", false)]
    [InlineData("expired", false)]
    [InlineData("id-token", false)]
    public async Task OnlyAValidSignedAccessTokenWithTheExpectedTenantAndScopeIsAccepted(string scenario, bool allowed)
    {
        using var rsa = RSA.Create(2048);
        var key = new RsaSecurityKey(rsa);
        var handler = new JsonWebTokenHandler();
        var now = DateTime.UtcNow;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = scenario == "wrong-audience" ? "another-api" : Audience,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", Guid.NewGuid().ToString()),
                new Claim("tenant_id", (scenario == "another-tenant" ? Guid.NewGuid() : TenantId).ToString()),
                new Claim("scope", scenario == "missing-scope" ? "different.scope" : Scope),
            ]),
            IssuedAt = now.AddMinutes(-10),
            NotBefore = now.AddMinutes(-10),
            Expires = now.AddMinutes(scenario == "expired" ? -1 : 5),
            TokenType = scenario == "id-token" ? "JWT" : "at+jwt",
        };
        var parameters = ResourceAccessPolicy.JwtParameters(Issuer, Audience);
        parameters.IssuerSigningKey = key;
        var result = await handler.ValidateTokenAsync(handler.CreateToken(descriptor), parameters);
        Assert.Equal(allowed, result.IsValid && ResourceAccessPolicy.Allows(new ClaimsPrincipal(result.ClaimsIdentity), TenantId, Scope));
    }
}
