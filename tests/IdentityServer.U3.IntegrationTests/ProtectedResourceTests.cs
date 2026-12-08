using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdentityServer.U1.Fixtures;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;

namespace IdentityServer.U3.IntegrationTests;

public sealed class ProtectedResourceTests : IAsyncLifetime
{
    private readonly LocalIssuer issuer = new();

    public Task InitializeAsync() => issuer.StartAsync();
    public Task DisposeAsync() => issuer.DisposeAsync().AsTask();

    [Theory]
    [InlineData("signed", "jwt")]
    [InlineData("encrypted", "jwe")]
    [InlineData("opaque", "introspection")]
    public async Task ResourceValidatesTokenFormatProofReplayAndSubjectKind(string format, string mode)
    {
        const string adminSession = "/api/u1/admin/session";
        const string clientId = "protected-resource-service";
        using var admin = new IssuerHttp(issuer.BaseUri);
        using var login = await admin.PostAsync(adminSession,
            new { organization = issuer.Organization, email = issuer.Email, password = issuer.Password },
            await admin.GetTokenAsync(adminSession));
        login.EnsureSuccessStatusCode();
        using var registration = await admin.PostAsync("/api/u1/admin/clients", new
        {
            clientId,
            displayName = "Protected resource service",
            redirectUris = Array.Empty<string>(),
            postLogoutRedirectUris = Array.Empty<string>(),
            grant = "client_credentials",
            profile = "service",
            scopes = new[] { issuer.Scope },
        }, await admin.GetTokenAsync(adminSession));
        using var registered = await IssuerHttp.ReadJsonAsync(registration);
        var clientSecret = registered.RootElement.GetProperty("clientSecret").GetString()!;
        string? resourceSecret = null;
        if (mode == "introspection")
        {
            using var resource = await admin.PostAsync("/api/u1/admin/clients", new
            {
                clientId = issuer.Audience,
                displayName = "Sample resource introspection",
                redirectUris = Array.Empty<string>(),
                postLogoutRedirectUris = Array.Empty<string>(),
                grant = "client_credentials",
                profile = "service",
                scopes = new[] { issuer.Scope },
            }, await admin.GetTokenAsync(adminSession));
            using var resourceRegistration = await IssuerHttp.ReadJsonAsync(resource);
            resourceSecret = resourceRegistration.RootElement.GetProperty("clientSecret").GetString()!;
        }
        await using (var database = issuer.TenantDatabase())
        {
            await database.ApiResources.Where(resource => resource.Name == issuer.Audience)
                .ExecuteUpdateAsync(set => set.SetProperty(resource => resource.TokenPolicy, format)
                    .SetProperty(resource => resource.RequireDPoP, true));
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var tokenClient = new HttpClient { BaseAddress = new Uri(issuer.BaseUri) };
        var parameters = new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["client_secret"] = clientSecret,
            ["tenant_hint"] = issuer.Organization,
            ["scope"] = issuer.Scope,
            ["grant_type"] = "client_credentials",
        };
        using var unbound = new FormUrlEncodedContent(parameters);
        using var missingProof = await tokenClient.PostAsync("/connect/token", unbound);
        Assert.Equal(HttpStatusCode.BadRequest, missingProof.StatusCode);
        Assert.Contains("invalid_dpop_proof", await missingProof.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, "/connect/token")
        {
            Content = new FormUrlEncodedContent(parameters),
        };
        tokenRequest.Headers.Add("DPoP", Proof(key, tokenRequest.Method, new Uri(tokenClient.BaseAddress, "/connect/token")));
        using var issued = await tokenClient.SendAsync(tokenRequest);
        Assert.True(issued.IsSuccessStatusCode, (await issued.Content.ReadAsStringAsync()) + issuer.Diagnostics);
        using var response = await IssuerHttp.ReadJsonAsync(issued);
        var token = response.RootElement.GetProperty("access_token").GetString()!;
        Assert.Equal("DPoP", response.RootElement.GetProperty("token_type").GetString());
        if (format == "signed")
        {
            var jwt = new JsonWebToken(token);
            Assert.True(jwt.TryGetPayloadValue<JsonElement>("cnf", out var confirmation) &&
                confirmation.ValueKind == JsonValueKind.Object && confirmation.TryGetProperty("jkt", out _),
                $"The signed token did not serialize a confirmation object. Claim types: {string.Join(", ", jwt.Claims.Select(claim => claim.Type))}");
        }
        else if (format == "encrypted")
        {
            var encrypted = new JsonWebToken(token);
            Assert.True(encrypted.IsEncrypted,
                "The issuer selected encrypted resource policy but did not issue JWE.");
            Assert.Equal(issuer.ResourceEncryptionKeyId, encrypted.Kid);
            await using var database = issuer.TenantDatabase();
            var stored = await database.Tokens.AsNoTracking().SingleAsync();
            Assert.NotEqual(token, stored.Payload);
            Assert.NotEqual(token, stored.ReferenceId);
            var validationCopy = new JsonWebToken(stored.Payload!);
            Assert.True(validationCopy.IsEncrypted);
            Assert.NotEqual(encrypted.Kid, validationCopy.Kid);
        }
        else
        {
            using var introspection = await admin.PostFormAsync("/connect/introspect", new Dictionary<string, string>
            {
                ["client_id"] = issuer.Audience,
                ["client_secret"] = resourceSecret!,
                ["tenant_hint"] = issuer.Organization,
                ["token"] = token,
            });
            using var metadata = await IssuerHttp.ReadJsonAsync(introspection);
            var shape = metadata.RootElement;
            Assert.True(shape.TryGetProperty("scope", out var introspectedScope),
                $"No scope in introspection. Fields: {string.Join(", ", shape.EnumerateObject().Select(field => field.Name))}");
            Assert.True(introspectedScope.ValueKind == JsonValueKind.String && introspectedScope.GetString()!.Split(' ').Contains(issuer.Scope),
                $"Introspection scope is {introspectedScope.ValueKind}.");
            Assert.Equal("service", shape.GetProperty("subject_kind").GetString());
            Assert.Equal(issuer.TenantId.ToString(), shape.GetProperty("tenant_id").GetString());
            Assert.StartsWith("client:", shape.GetProperty("sub").GetString());
            Assert.True(shape.TryGetProperty("aud", out var introspectedAudience) &&
                (introspectedAudience.ValueKind == JsonValueKind.Array
                    ? introspectedAudience.EnumerateArray().Any(value => value.GetString() == issuer.Audience)
                    : introspectedAudience.ValueKind == JsonValueKind.String && introspectedAudience.GetString() == issuer.Audience),
                $"No expected audience in introspection. Fields: {string.Join(", ", shape.EnumerateObject().Select(field => field.Name))}");
            Assert.True(shape.TryGetProperty("cnf", out var confirmation) && confirmation.ValueKind == JsonValueKind.Object &&
                confirmation.TryGetProperty("jkt", out _),
                $"The introspected token did not carry a confirmation object. Fields: {string.Join(", ", shape.EnumerateObject().Select(field => field.Name))}");
        }

        await issuer.StartSampleResourceAsync(mode, issuer.Audience, resourceSecret, requireProof: true);
        using var api = new HttpClient { BaseAddress = new Uri(issuer.ApiUri) };
        using var wrongScheme = await SendAsync("/resource/service", "Bearer", null);
        Assert.True(wrongScheme.StatusCode == HttpStatusCode.Forbidden,
            $"Bearer downgrade returned {(int)wrongScheme.StatusCode}. {issuer.Diagnostics}");
        var proof = Proof(key, HttpMethod.Get, new Uri(api.BaseAddress, "/resource/service"), token);
        using var accepted = await SendAsync("/resource/service", "DPoP", proof);
        Assert.True(accepted.IsSuccessStatusCode,
            $"DPoP resource response {(int)accepted.StatusCode}. {(await accepted.Content.ReadAsStringAsync())}{issuer.Diagnostics}");
        using var duplicates = await SendAsync("/resource/service", "DPoP", proof);
        Assert.Equal(HttpStatusCode.Forbidden, duplicates.StatusCode);
        using var wrongSubject = await SendAsync("/resource", "DPoP",
            Proof(key, HttpMethod.Get, new Uri(api.BaseAddress, "/resource"), token));
        Assert.Equal(HttpStatusCode.Forbidden, wrongSubject.StatusCode);

        async Task<HttpResponseMessage> SendAsync(string path, string scheme, string? dpop)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue(scheme, token);
            if (dpop is not null)
            {
                request.Headers.Add("DPoP", dpop);
            }

            return await api.SendAsync(request);
        }
    }

    internal static string Proof(ECDsa key, HttpMethod method, Uri target, string? accessToken = null)
    {
        var point = key.ExportParameters(false).Q;
        var header = Encode(new
        {
            typ = "dpop+jwt",
            alg = "ES256",
            jwk = new { kty = "EC", crv = "P-256", x = WebEncoders.Base64UrlEncode(point.X!), y = WebEncoders.Base64UrlEncode(point.Y!) },
        });
        var claims = new Dictionary<string, object>
        {
            ["htm"] = method.Method,
            ["htu"] = target.AbsoluteUri,
            ["iat"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["jti"] = Guid.NewGuid().ToString("N"),
        };
        if (accessToken is not null)
        {
            claims["ath"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(accessToken)));
        }

        var data = $"{header}.{Encode(claims)}";
        var signature = key.SignData(Encoding.ASCII.GetBytes(data), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"{data}.{WebEncoders.Base64UrlEncode(signature)}";
    }

    private static string Encode<T>(T value) => WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(value));
}
