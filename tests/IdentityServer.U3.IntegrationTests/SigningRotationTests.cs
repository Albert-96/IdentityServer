using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using IdentityServer.U1.Fixtures;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace IdentityServer.U3.IntegrationTests;

public sealed class SigningRotationTests
{
    [Fact]
    public async Task IssuerPublishesTheNextKeyAndRetainsThePreviousKeyAfterActivation()
    {
        await using var issuer = new LocalIssuer();
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"rotation-{Guid.NewGuid():N}"));
        try
        {
            var now = DateTimeOffset.UtcNow;
            var publication = now.AddMinutes(-10);
            var activation = now.AddMinutes(-1);
            var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            using var previous = NewCertificate("previous", now);
            using var next = NewCertificate("next", now);
            var previousPfx = Write(previous, X509ContentType.Pkcs12, "previous.pfx");
            var previousPublic = Write(previous, X509ContentType.Cert, "previous.cer");
            var nextPfx = Write(next, X509ContentType.Pkcs12, "next.pfx");
            var nextPublic = Write(next, X509ContentType.Cert, "next.cer");
            var previousId = new X509SecurityKey(previous).KeyId;
            var nextId = new X509SecurityKey(next).KeyId;

            await issuer.StartAsync(configuration: new Dictionary<string, string>
            {
                ["IdentityServer__SigningCertificatePath"] = previousPfx,
                ["IdentityServer__SigningCertificatePassword"] = password,
                ["IdentityServer__AdditionalSigningKeys__0__CertificatePath"] = nextPublic,
                ["IdentityServer__AdditionalSigningKeys__0__PublishedAt"] = Format(publication),
            });

            using var first = new IssuerHttp(issuer.BaseUri);
            await AssertKeysAsync(first, previousId, nextId);
            const string adminSession = "/api/u1/admin/session";
            using var login = await first.PostAsync(adminSession,
                new { organization = issuer.Organization, email = issuer.Email, password = issuer.Password },
                await first.GetTokenAsync(adminSession));
            login.EnsureSuccessStatusCode();
            using var registration = await first.PostAsync("/api/u1/admin/clients", new
            {
                clientId = "rotation-service",
                displayName = "Rotation service",
                redirectUris = Array.Empty<string>(),
                postLogoutRedirectUris = Array.Empty<string>(),
                grant = "client_credentials",
                profile = "service",
                scopes = new[] { issuer.Scope },
            }, await first.GetTokenAsync(adminSession));
            using var registered = await IssuerHttp.ReadJsonAsync(registration);
            var secret = registered.RootElement.GetProperty("clientSecret").GetString()!;
            var beforePromotion = await IssueTokenAsync(first, secret, issuer);
            Assert.Equal(previousId, new JsonWebToken(beforePromotion).Kid);

            var promotedAddress = await issuer.StartReplicaAsync(new Dictionary<string, string>
            {
                ["IdentityServer__SigningCertificatePath"] = nextPfx,
                ["IdentityServer__SigningCertificatePublishedAt"] = Format(publication),
                ["IdentityServer__SigningCertificateActivatedAt"] = Format(activation),
                ["IdentityServer__AdditionalSigningKeys__0__CertificatePath"] = previousPublic,
                ["IdentityServer__AdditionalSigningKeys__0__PublishedAt"] = Format(publication),
                ["IdentityServer__AdditionalSigningKeys__0__RetiredAt"] = Format(activation),
                ["IdentityServer__AdditionalSigningKeys__0__RetireAfter"] = Format(now.AddDays(15)),
            });

            using var promoted = new IssuerHttp(promotedAddress, host: new Uri(issuer.BaseUri).Authority);
            await AssertKeysAsync(promoted, previousId, nextId);
            var afterPromotion = await IssueTokenAsync(promoted, secret, issuer);
            Assert.Equal(nextId, new JsonWebToken(afterPromotion).Kid);
            using var introspection = await promoted.PostFormAsync("/connect/introspect", new Dictionary<string, string>
            {
                ["client_id"] = "rotation-service",
                ["client_secret"] = secret,
                ["tenant_hint"] = issuer.Organization,
                ["token"] = beforePromotion,
            });
            using var validated = await IssuerHttp.ReadJsonAsync(introspection);
            Assert.True(validated.RootElement.GetProperty("active").GetBoolean());

            string Write(X509Certificate2 certificate, X509ContentType format, string name)
            {
                var path = Path.Combine(directory.FullName, name);
                var bytes = format == X509ContentType.Pkcs12
                    ? certificate.Export(format, password)
                    : certificate.Export(format);
                File.WriteAllBytes(path, bytes);
                return path;
            }
        }
        finally
        {
            await issuer.DisposeAsync();
            foreach (var file in directory.GetFiles())
            {
                file.Delete();
            }

            directory.Delete();
        }
    }

    private static X509Certificate2 NewCertificate(string name, DateTimeOffset now)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(now.AddDays(-1), now.AddDays(90));
    }

    private static string Format(DateTimeOffset value) => value.ToString("O", CultureInfo.InvariantCulture);

    private static async Task AssertKeysAsync(IssuerHttp http, params string[] expected)
    {
        using var response = await http.GetAsync("/.well-known/jwks");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var jwks = await IssuerHttp.ReadJsonAsync(response);
        var published = jwks.RootElement.GetProperty("keys").EnumerateArray()
            .Where(key => key.TryGetProperty("use", out var purpose) && purpose.GetString() == "sig").ToArray();
        Assert.All(published, key => Assert.False(key.TryGetProperty("d", out _)));
        Assert.Equal(expected.Order(StringComparer.Ordinal), published.Select(key =>
            key.GetProperty("kid").GetString()!).Order(StringComparer.Ordinal));
    }

    private static async Task<string> IssueTokenAsync(IssuerHttp http, string secret, LocalIssuer issuer)
    {
        using var response = await http.PostFormAsync("/connect/token", new Dictionary<string, string>
        {
            ["client_id"] = "rotation-service",
            ["client_secret"] = secret,
            ["tenant_hint"] = issuer.Organization,
            ["scope"] = issuer.Scope,
            ["grant_type"] = "client_credentials",
        });
        using var issued = await IssuerHttp.ReadJsonAsync(response);
        return issued.RootElement.GetProperty("access_token").GetString()!;
    }
}
