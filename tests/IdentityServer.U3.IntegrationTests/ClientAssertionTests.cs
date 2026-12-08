using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using IdentityServer.U1.Fixtures;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace IdentityServer.U3.IntegrationTests;

public sealed class ClientAssertionTests : IAsyncLifetime
{
    private const string ClientId = "u3-assertion-service";
    private const string KeyId = "fixture-key-1";
    private readonly LocalIssuer issuer = new();

    public Task InitializeAsync() => issuer.StartAsync();
    public Task DisposeAsync() => issuer.DisposeAsync().AsTask();

    [Fact]
    public async Task OnlyTheRegisteredKeyAndSingleUseEndpointAssertionAuthenticateTheClient()
    {
        using var signing = RSA.Create(2048);
        using var wrongKey = RSA.Create(2048);
        var publicKey = signing.ExportParameters(false);
        const string adminSession = "/api/u1/admin/session";
        using var admin = new IssuerHttp(issuer.BaseUri);
        using var login = await admin.PostAsync(adminSession,
            new { organization = issuer.Organization, email = issuer.Email, password = issuer.Password },
            await admin.GetTokenAsync(adminSession));
        login.EnsureSuccessStatusCode();
        using var registration = await admin.PostAsync("/api/u1/admin/clients", new
        {
            clientId = ClientId,
            displayName = "Private key test client",
            redirectUris = Array.Empty<string>(),
            postLogoutRedirectUris = Array.Empty<string>(),
            grant = "client_credentials",
            profile = "service",
            scopes = new[] { issuer.Scope },
            assertionKey = new
            {
                keyId = KeyId,
                modulus = WebEncoders.Base64UrlEncode(publicKey.Modulus!),
                exponent = WebEncoders.Base64UrlEncode(publicKey.Exponent!),
            },
        }, await admin.GetTokenAsync(adminSession));
        Assert.True(registration.IsSuccessStatusCode, (await registration.Content.ReadAsStringAsync()) + issuer.Diagnostics);
        using var registered = await IssuerHttp.ReadJsonAsync(registration);
        Assert.Equal(JsonValueKind.Null, registered.RootElement.GetProperty("clientSecret").ValueKind);

        var endpoint = new Uri(new Uri(issuer.BaseUri), "/connect/token").AbsoluteUri;
        using var client = new IssuerHttp(issuer.BaseUri);
        var assertion = CreateAssertion(signing, endpoint);
        var competing = await Task.WhenAll(SendAsync(assertion), SendAsync(assertion));
        using var first = competing[0];
        using var second = competing[1];
        Assert.True(competing.Count(response => response.IsSuccessStatusCode) == 1,
            $"Expected one successful use, got {(int)first.StatusCode} and {(int)second.StatusCode}. {issuer.Diagnostics}");
        using var returned = await IssuerHttp.ReadJsonAsync(competing.Single(response => response.IsSuccessStatusCode));
        Assert.True(returned.RootElement.TryGetProperty("access_token", out _));

        using var wrongSignature = await SendAsync(CreateAssertion(wrongKey, endpoint));
        using var wrongEndpoint = await SendAsync(CreateAssertion(signing, new Uri(new Uri(issuer.BaseUri), "/connect/revoke").AbsoluteUri));
        using var wrongKid = await SendAsync(CreateAssertion(signing, endpoint, keyId: "unregistered"));
        using var noReplayIdentity = await SendAsync(CreateAssertion(signing, endpoint, includeId: false));
        using var expired = await SendAsync(CreateAssertion(signing, endpoint, expired: true));
        using var wrongTenant = await SendAsync(CreateAssertion(signing, endpoint), "u1-second");
        var denied = new (string Scenario, HttpResponseMessage Response)[]
        {
            ("wrong signature", wrongSignature), ("wrong endpoint", wrongEndpoint), ("unregistered key ID", wrongKid),
            ("missing replay identifier", noReplayIdentity), ("expired assertion", expired), ("wrong tenant", wrongTenant),
        };
        Assert.All(denied, result => Assert.False(result.Response.IsSuccessStatusCode,
            $"The endpoint accepted {result.Scenario}."));

        async Task<HttpResponseMessage> SendAsync(string signed, string? tenant = null)
        {
            return await client.PostFormAsync("/connect/token", new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = ClientId,
                ["scope"] = issuer.Scope,
                ["tenant_hint"] = tenant ?? issuer.Organization,
                ["client_assertion_type"] = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer",
                ["client_assertion"] = signed,
            });
        }
    }

    private static string CreateAssertion(RSA key, string audience, bool includeId = true, string keyId = KeyId, bool expired = false)
    {
        var now = DateTime.UtcNow;
        var issuedAt = expired ? now.AddMinutes(-2) : now.AddSeconds(-1);
        var claims = new List<Claim> { new("sub", ClientId) };
        if (includeId)
        {
            claims.Add(new("jti", Guid.NewGuid().ToString("N")));
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = ClientId,
            Audience = audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = issuedAt,
            NotBefore = issuedAt,
            Expires = issuedAt.AddSeconds(45),
            SigningCredentials = new SigningCredentials(new RsaSecurityKey(key) { KeyId = keyId }, SecurityAlgorithms.RsaSha256),
            TokenType = "client-authentication+jwt",
        });
    }
}
