using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using IdentityServer.Application.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Playwright;

namespace IdentityServer.U2.BrowserTests;

internal sealed class FixtureOidcProvider(Uri callback, string email) : IAsyncDisposable
{
    internal const string ClientId = "u2-federation-fixture";
    private readonly string temporary = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"oidc-{Guid.NewGuid():N}")).FullName;
    private readonly RSA signing = RSA.Create(2048);
    private readonly ConcurrentDictionary<Guid, AuthorizationAttempt> pending = new();
    private readonly ConcurrentDictionary<string, AuthorizationAttempt> issued = new();
    private WebApplication? server;
    private X509Certificate2? tls;
    private X509Certificate2? browserTrustRoot;
    private HttpClient? browserTransport;

    public Guid ProviderId { get; } = Guid.NewGuid();
    public string Password { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
    public string Issuer { get; private set; } = "";
    public string Address { get; private set; } = "";
    public string RootPath => Path.Combine(temporary, "fixture-root.cer");

    public async Task StartAsync()
    {
        var address = NetworkInterface.GetAllNetworkInterfaces()
            .Where(network => network.OperationalStatus == OperationalStatus.Up)
            .SelectMany(network => network.GetIPProperties().UnicastAddresses)
            .Select(entry => entry.Address)
            .FirstOrDefault(IsPrivateV4) ?? throw new InvalidOperationException("The isolated private federation fixture needs a private IPv4 interface.");
        Address = address.ToString();
        tls = CreateTls(address);
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(address, 0, listener => listener.UseHttps(tls)));
        server = builder.Build();
        server.MapGet("/.well-known/openid-configuration", () => Results.Ok(new
        {
            issuer = Issuer, authorization_endpoint = Issuer + "authorize", token_endpoint = Issuer + "token", jwks_uri = Issuer + "jwks",
        }));
        server.MapGet("/jwks", () =>
        {
            var key = signing.ExportParameters(false);
            return Results.Ok(new { keys = new[] { new { kty = "RSA", kid = "u2-fixture", alg = "RS256",
                n = Base64UrlEncoder.Encode(key.Modulus), e = Base64UrlEncoder.Encode(key.Exponent) } } });
        });
        server.MapGet("/authorize", Authorize);
        server.MapPost("/authorize", AuthorizeAsync);
        server.MapPost("/token", ExchangeAsync);
        await server.StartAsync();
        Issuer = server.Urls.Single().TrimEnd('/') + "/";
        await VerifyTlsAsync();
    }

    public async Task RouteBrowserAsync(IBrowserContext browser)
    {
        // Keep the isolated provider origin in Chromium, while the fixture owns private-network routing
        // and verifies the server certificate and name using its per-run trust root.
        browserTrustRoot = X509CertificateLoader.LoadCertificateFromFile(RootPath);
        var transport = CreateTrustedTransport(browserTrustRoot);
        browserTransport = new HttpClient(transport) { Timeout = TimeSpan.FromSeconds(10) };
        await browser.RouteAsync(Issuer + "authorize**", ForwardBrowserRequestAsync);
    }

    private async Task ForwardBrowserRequestAsync(IRoute route)
    {
        using var forwarded = new HttpRequestMessage(new HttpMethod(route.Request.Method), route.Request.Url);
        if (route.Request.PostDataBuffer is { } body)
        {
            forwarded.Content = new ByteArrayContent(body);
            if (route.Request.Headers.TryGetValue("content-type", out var contentType))
            {
                forwarded.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
            }
        }

        using var result = await browserTransport!.SendAsync(forwarded);
        var headers = new Dictionary<string, string>();
        if (result.Content.Headers.ContentType is { } type)
        {
            headers["content-type"] = type.ToString();
        }
        if (result.Headers.Location is { } location)
        {
            headers["location"] = location.OriginalString;
        }

        await route.FulfillAsync(new()
        {
            Status = (int)result.StatusCode,
            Headers = headers,
            BodyBytes = await result.Content.ReadAsByteArrayAsync(),
        });
    }

    public IReadOnlyDictionary<string, string> Configuration(Guid tenantId)
    {
        var path = $"IdentityServer__Accounts__ApprovedProviders__{tenantId:D}__{ProviderId:D}__";
        return new Dictionary<string, string>
        {
            [path + "Issuer"] = Issuer, [path + "AllowedPrivateNetwork"] = Address + "/32",
            [path + "TrustedPrivateRootPath"] = RootPath,
            [path + "Destinations__0"] = Issuer + ".well-known/openid-configuration",
            [path + "Destinations__1"] = Issuer + "authorize",
            [path + "Destinations__2"] = Issuer + "token",
            [path + "Destinations__3"] = Issuer + "jwks",
        };
    }

    private IResult Authorize(HttpRequest request)
    {
        var query = request.Query;
        if (query["client_id"] != ClientId || query["redirect_uri"] != callback.AbsoluteUri ||
            query["response_type"] != "code" || query["code_challenge_method"] != "S256" ||
            query["nonce"].Count != 1 || query["state"].Count != 1 || query["code_challenge"].Count != 1)
        {
            return Results.BadRequest();
        }

        var id = Guid.NewGuid();
        pending[id] = new(query["state"].ToString(), query["nonce"].ToString(), query["code_challenge"].ToString());
        return Results.Content($"""
            <!doctype html><html lang="en"><title>Fixture organization sign-in</title>
            <h1>Fixture organization sign-in</h1>
            <form method="post">
              <input type="hidden" name="attempt" value="{id:D}">
              <label for="external-password">Organization password</label>
              <input id="external-password" type="password" name="password" required>
              <button type="submit">Continue at provider</button>
            </form></html>
            """, "text/html; charset=utf-8");
    }

    private async Task<IResult> AuthorizeAsync(HttpRequest request)
    {
        var form = await request.ReadFormAsync();
        if (form["password"] != Password || !Guid.TryParse(form["attempt"], out var id) || !pending.TryRemove(id, out var attempt))
        {
            return Results.BadRequest();
        }

        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        issued[code] = attempt;
        return Results.Redirect(QueryHelpers.AddQueryString(callback.AbsoluteUri,
            new Dictionary<string, string?> { ["code"] = code, ["state"] = attempt.State }));
    }

    private async Task<IResult> ExchangeAsync(HttpRequest request)
    {
        var form = await request.ReadFormAsync();
        if (form["client_id"] != ClientId || form["redirect_uri"] != callback.AbsoluteUri || form["grant_type"] != "authorization_code" ||
            !issued.TryRemove(form["code"].ToString(), out var attempt) ||
            AccountFederation.CodeChallenge(form["code_verifier"].ToString()) != attempt.Challenge)
        {
            return Results.BadRequest();
        }

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer, Audience = ClientId, IssuedAt = DateTime.UtcNow, Expires = DateTime.UtcNow.AddMinutes(5),
            Subject = new ClaimsIdentity([new Claim("sub", "owned-fixture-account"), new Claim("nonce", attempt.Nonce),
                new Claim("email", email), new Claim("email_verified", "true", ClaimValueTypes.Boolean)]),
            SigningCredentials = new SigningCredentials(new RsaSecurityKey(signing) { KeyId = "u2-fixture" }, SecurityAlgorithms.RsaSha256),
        });
        return Results.Ok(new { id_token = token });
    }

    private X509Certificate2 CreateTls(IPAddress address)
    {
        var now = DateTimeOffset.UtcNow;
        using var rootKey = RSA.Create(2048);
        var certificate = new CertificateRequest("CN=U2 test provider root", rootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        certificate.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        certificate.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        certificate.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(certificate.PublicKey, false));
        using var root = certificate.CreateSelfSigned(now.AddMinutes(-5), now.AddHours(2));
        File.WriteAllBytes(RootPath, root.Export(X509ContentType.Cert));
        using var tlsKey = RSA.Create(2048);
        var request = new CertificateRequest($"CN={address}", tlsKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(address);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        using var leaf = request.Create(root, now.AddMinutes(-4), now.AddHours(1), RandomNumberGenerator.GetBytes(16));
        using var certificateWithKey = leaf.CopyWithPrivateKey(tlsKey);
        var exportPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var container = certificateWithKey.Export(X509ContentType.Pfx, exportPassword);
        try
        {
            return X509CertificateLoader.LoadPkcs12(container, exportPassword);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(container);
        }
    }

    private async Task VerifyTlsAsync()
    {
        using var root = X509CertificateLoader.LoadCertificateFromFile(RootPath);
        string? policyStatus = null;
        using var transport = CreateTrustedTransport(root);
        transport.SslOptions.RemoteCertificateValidationCallback = (_, _, validation, errors) =>
        {
            policyStatus = $"{errors}; {string.Join(", ", validation?.ChainStatus.Select(status => status.Status) ?? [])}";
            return errors == SslPolicyErrors.None;
        };
        using var client = new HttpClient(transport) { Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            using var response = await client.GetAsync(Issuer + ".well-known/openid-configuration");
            response.EnsureSuccessStatusCode();
        }
        catch (HttpRequestException error)
        {
            throw new InvalidOperationException($"OIDC fixture TLS readiness failed ({error.HttpRequestError}): {policyStatus ?? "no chain validation"}.");
        }
    }

    private static SocketsHttpHandler CreateTrustedTransport(X509Certificate2 root)
    {
        var chain = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            DisableCertificateDownloads = true,
            RevocationMode = X509RevocationMode.NoCheck,
        };
        chain.CustomTrustStore.Add(root);
        var transport = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false };
        transport.SslOptions.CertificateChainPolicy = chain;
        return transport;
    }

    private static bool IsPrivateV4(IPAddress address)
    {
        var parts = address.GetAddressBytes();
        return parts.Length == 4 && (parts[0] == 10 || parts[0] == 172 && parts[1] is >= 16 and <= 31 ||
            parts[0] == 192 && parts[1] == 168);
    }

    public async ValueTask DisposeAsync()
    {
        browserTransport?.Dispose();
        browserTrustRoot?.Dispose();
        if (server is not null)
        {
            await server.DisposeAsync();
        }

        tls?.Dispose();
        signing.Dispose();
        Directory.Delete(temporary, recursive: true);
    }

    private sealed record AuthorizationAttempt(string State, string Nonce, string Challenge);
}
