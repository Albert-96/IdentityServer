using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdentityServer.U1.Fixtures;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.U3.IntegrationTests;

public sealed class PublicClientTests : IAsyncLifetime
{
    private readonly LocalIssuer issuer = new();

    public Task InitializeAsync() => issuer.StartAsync();

    public Task DisposeAsync() => issuer.DisposeAsync().AsTask();

    [Theory]
    [InlineData("spa", false, "signed", false, false)]
    [InlineData("mobile", false, "signed", false, false)]
    [InlineData("spa", true, "signed", false, false)]
    [InlineData("spa", false, "encrypted", false, false)]
    [InlineData("spa", false, "opaque", false, false)]
    [InlineData("spa", false, "signed", true, false)]
    [InlineData("spa", false, "signed", false, true)]
    public async Task RegisteredPublicClientUsesAuthorizationCodeWithoutSecret(string profile, bool pushed, string tokenFormat,
        bool proofBound, bool failTokenWrite)
    {
        var clientId = $"u3-{profile}";
        const string adminSession = "/api/u1/admin/session";
        using var administrator = new IssuerHttp(issuer.BaseUri);
        using var login = await administrator.PostAsync(adminSession,
            new { organization = issuer.Organization, email = issuer.Email, password = issuer.Password },
            await administrator.GetTokenAsync(adminSession));
        login.EnsureSuccessStatusCode();
        var scopes = new List<string> { "openid", "offline_access", issuer.Scope };
        await using (var database = issuer.TenantDatabase())
        {
            await database.ApiResources.Where(resource => resource.Name == issuer.Audience)
                .ExecuteUpdateAsync(set => set.SetProperty(resource => resource.TokenPolicy, tokenFormat)
                    .SetProperty(resource => resource.RequireDPoP, proofBound));
            if (proofBound)
            {
                // This variant demonstrates authorized profile claim release too.
                var resourceId = await database.ApiResources.Where(resource => resource.Name == issuer.Audience)
                    .Select(resource => resource.ResourceId).SingleAsync();
                foreach (var scope in new[] { "profile", "email" })
                {
                    database.Scopes.Add(new TenantScope
                    {
                        Id = Guid.NewGuid(), TenantId = issuer.TenantId, Name = scope, ResourceId = resourceId,
                        Resources = JsonSerializer.Serialize(new[] { issuer.Audience }),
                        Claims = scope == "email" ? ["email"] : ["preferred_username"],
                    });
                    scopes.Add(scope);
                }

                await database.SaveChangesAsync();
            }
        }

        using var registration = await administrator.PostAsync("/api/u1/admin/clients", new
        {
            clientId,
            displayName = "U3 public client",
            redirectUris = new[] { issuer.Callback },
            postLogoutRedirectUris = Array.Empty<string>(),
            grant = "authorization_code",
            profile,
            allowPushedAuthorization = pushed,
            scopes,
        }, await administrator.GetTokenAsync(adminSession));
        using var registered = await IssuerHttp.ReadJsonAsync(registration);
        Assert.Equal(JsonValueKind.Null, registered.RootElement.GetProperty("clientSecret").ValueKind);

        using var browser = new IssuerHttp(issuer.BaseUri);
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        using var proofKey = proofBound ? ECDsa.Create(ECCurve.NamedCurves.nistP256) : null;
        var parameters = new Dictionary<string, string>
        {
            ["response_type"] = "code",
            ["client_id"] = clientId,
            ["redirect_uri"] = issuer.Callback,
            ["scope"] = string.Join(' ', scopes),
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
            ["tenant_hint"] = issuer.Organization,
            ["state"] = "u3-state",
        };
        if (proofKey is not null)
        {
            var publicKey = proofKey.ExportParameters(false).Q;
            var jwk = JsonSerializer.SerializeToUtf8Bytes(new
            {
                crv = "P-256",
                kty = "EC",
                x = WebEncoders.Base64UrlEncode(publicKey.X!),
                y = WebEncoders.Base64UrlEncode(publicKey.Y!),
            });
            parameters["dpop_jkt"] = WebEncoders.Base64UrlEncode(SHA256.HashData(jwk));
        }
        var authorization = QueryHelpers.AddQueryString("/connect/authorize",
            parameters.ToDictionary(parameter => parameter.Key, parameter => (string?)parameter.Value));
        if (pushed)
        {
            using var response = await browser.PostFormAsync("/connect/par", parameters);
            Assert.True(response.IsSuccessStatusCode, (await response.Content.ReadAsStringAsync()) + issuer.Diagnostics);
            using var reference = await IssuerHttp.ReadJsonAsync(response);
            var requestUri = reference.RootElement.GetProperty("request_uri").GetString()!;
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var wrongClient = QueryHelpers.AddQueryString("/connect/authorize",
                new Dictionary<string, string?> { ["client_id"] = "wrong-client", ["request_uri"] = requestUri });
            using var rejected = await browser.GetAsync(wrongClient);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            authorization = QueryHelpers.AddQueryString("/connect/authorize",
                new Dictionary<string, string?> { ["client_id"] = clientId, ["request_uri"] = requestUri });
        }
        else
        {
            using var disabled = await browser.PostFormAsync("/connect/par", parameters);
            Assert.Equal(HttpStatusCode.BadRequest, disabled.StatusCode);
        }

        using var begin = await browser.GetAsync(authorization);
        Assert.Equal(HttpStatusCode.Redirect, begin.StatusCode);
        Assert.NotNull(begin.Headers.Location);
        if (pushed)
        {
            using var replay = await browser.GetAsync(authorization);
            Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        }
        var flow = QueryHelpers.ParseQuery(begin.Headers.Location.OriginalString.Split('?')[1])["flow"];
        var interaction = $"/api/u1/signin/{flow}";
        using var credentials = await browser.PostAsync(interaction + "/credentials",
            new { email = issuer.Email, password = issuer.Password }, await browser.GetTokenAsync(interaction));
        credentials.EnsureSuccessStatusCode();
        using var consent = await browser.PostAsync(interaction + "/consent", new { approved = true },
            await browser.GetTokenAsync(interaction));
        using var consentData = await IssuerHttp.ReadJsonAsync(consent);
        using var callback = await browser.GetAsync(consentData.RootElement.GetProperty("next").GetString()!);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.NotNull(callback.Headers.Location);
        var result = QueryHelpers.ParseQuery(callback.Headers.Location.Query);
        Assert.Equal("u3-state", result["state"].ToString());
        Assert.False(string.IsNullOrEmpty(result["code"]));

        using var exchange = new HttpClient { BaseAddress = new Uri(issuer.BaseUri) };
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = clientId,
            ["redirect_uri"] = issuer.Callback,
            ["code"] = result["code"].ToString(),
        };
        using var missingProof = new FormUrlEncodedContent(form);
        using var denied = await exchange.PostAsync("/connect/token", missingProof);
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
        form["code_verifier"] = verifier;
        if (proofBound)
        {
            using var withoutBinding = new FormUrlEncodedContent(form);
            using var proofRequired = await exchange.PostAsync("/connect/token", withoutBinding);
            Assert.Equal(HttpStatusCode.BadRequest, proofRequired.StatusCode);
            Assert.Contains("invalid_dpop_proof", await proofRequired.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        using var allowed = await PostTokenAsync(form);
        Assert.True(allowed.IsSuccessStatusCode, $"Public exchange failed: {(int)allowed.StatusCode}. {issuer.Diagnostics}");
        using var tokens = await IssuerHttp.ReadJsonAsync(allowed);
        var accessToken = tokens.RootElement.GetProperty("access_token").GetString()!;
        if (proofBound)
        {
            using var downgrade = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo");
            downgrade.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var rejected = await exchange.SendAsync(downgrade);
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        }

        using (var userInfo = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo"))
        {
            userInfo.Headers.Authorization = new AuthenticationHeaderValue(proofBound ? "DPoP" : "Bearer", accessToken);
            if (proofKey is not null)
            {
                userInfo.Headers.Add("DPoP", ProtectedResourceTests.Proof(proofKey, HttpMethod.Get,
                    new Uri(exchange.BaseAddress, "/connect/userinfo"), accessToken));
            }
            using var returned = await exchange.SendAsync(userInfo);
            Assert.True(returned.IsSuccessStatusCode, (await returned.Content.ReadAsStringAsync()) + issuer.Diagnostics);
            using var info = await IssuerHttp.ReadJsonAsync(returned);
            Assert.True(Guid.TryParse(info.RootElement.GetProperty("sub").GetString(), out _));
            if (proofBound)
            {
                Assert.Equal(issuer.Email, info.RootElement.GetProperty("email").GetString());
                Assert.Equal(issuer.Email.ToUpperInvariant(), info.RootElement.GetProperty("preferred_username").GetString());
            }
            else
            {
                Assert.False(info.RootElement.TryGetProperty("email", out _));
                Assert.False(info.RootElement.TryGetProperty("preferred_username", out _));
            }

            Assert.False(info.RootElement.TryGetProperty("email_verified", out _));
        }

        using (var wrongType = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo"))
        {
            wrongType.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.RootElement.GetProperty("id_token").GetString());
            using var invalid = await exchange.SendAsync(wrongType);
            Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        }

        var refreshToken = tokens.RootElement.GetProperty("refresh_token").GetString()!;
        var initialRefresh = issuer.ReadIssuerProtectedToken(refreshToken);
        var anchor = initialRefresh.GetClaim("issuer_refresh_absolute_expiry").Value;
        Assert.InRange(initialRefresh.ValidTo - initialRefresh.IssuedAt, TimeSpan.FromDays(14).Add(TimeSpan.FromSeconds(-2)),
            TimeSpan.FromDays(14).Add(TimeSpan.FromSeconds(2)));
        Assert.InRange(DateTimeOffset.FromUnixTimeSeconds(long.Parse(anchor, System.Globalization.CultureInfo.InvariantCulture))
                - new DateTimeOffset(initialRefresh.IssuedAt), TimeSpan.FromDays(90).Add(TimeSpan.FromSeconds(-2)),
            TimeSpan.FromDays(90).Add(TimeSpan.FromSeconds(2)));
        if (tokenFormat == "signed")
        {
            var jwt = new JsonWebToken(accessToken);
            Assert.False(jwt.TryGetClaim("issuer_refresh_absolute_expiry", out _));
            if (proofBound)
            {
                Assert.Equal(issuer.Email, jwt.GetClaim("email").Value);
                Assert.Equal(issuer.Email.ToUpperInvariant(), jwt.GetClaim("preferred_username").Value);
            }
        }

        if (proofKey is not null)
        {
            await using var database = issuer.TenantDatabase();
            var email = await database.Scopes.SingleAsync(scope => scope.Name == "email");
            email.Claims = [];
            await database.SaveChangesAsync();
            using var narrowed = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo");
            narrowed.Headers.Authorization = new AuthenticationHeaderValue("DPoP", accessToken);
            narrowed.Headers.Add("DPoP", ProtectedResourceTests.Proof(proofKey, HttpMethod.Get,
                new Uri(exchange.BaseAddress, "/connect/userinfo"), accessToken));
            using var permitted = await exchange.SendAsync(narrowed);
            using var info = await IssuerHttp.ReadJsonAsync(permitted);
            Assert.False(info.RootElement.TryGetProperty("email", out _));
            Assert.Equal(issuer.Email.ToUpperInvariant(), info.RootElement.GetProperty("preferred_username").GetString());
        }
        if (failTokenWrite)
        {
            await using var database = issuer.TenantDatabase();
            var before = await database.Tokens.AsNoTracking().OrderBy(token => token.Id)
                .Select(token => new { token.Id, token.Status, token.RedemptionDate }).ToListAsync();
            await database.Database.ExecuteSqlRawAsync("""
                ALTER TABLE [OpenIddictTokens] WITH NOCHECK ADD CONSTRAINT [CK_U3_Test_DenyAccessToken]
                CHECK ([Type] <> 'urn:ietf:params:oauth:token-type:access_token')
                """);
            try
            {
                using var failed = await RefreshAsync(refreshToken);
                Assert.False(failed.IsSuccessStatusCode);
                Assert.DoesNotContain("access_token", await failed.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                var unchanged = await database.Tokens.AsNoTracking().OrderBy(token => token.Id)
                    .Select(token => new { token.Id, token.Status, token.RedemptionDate }).ToListAsync();
                Assert.Equal(before, unchanged);
            }
            finally
            {
                await database.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE [OpenIddictTokens] DROP CONSTRAINT [CK_U3_Test_DenyAccessToken]
                    """);
            }
        }

        var firstRefresh = RefreshAsync(refreshToken);
        var secondRefresh = RefreshAsync(refreshToken);
        var refreshes = await Task.WhenAll(firstRefresh, secondRefresh);
        using var first = refreshes[0];
        using var second = refreshes[1];
        var rotated = Assert.Single(refreshes, response => response.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, Assert.Single(refreshes, response => !response.IsSuccessStatusCode).StatusCode);
        using var rotation = await IssuerHttp.ReadJsonAsync(rotated);
        var successor = rotation.RootElement.GetProperty("refresh_token").GetString()!;
        Assert.NotEqual(refreshToken, successor);
        var replacement = issuer.ReadIssuerProtectedToken(successor);
        Assert.Equal(anchor, replacement.GetClaim("issuer_refresh_absolute_expiry").Value);
        Assert.InRange(replacement.ValidTo - replacement.IssuedAt, TimeSpan.FromDays(14).Add(TimeSpan.FromSeconds(-2)),
            TimeSpan.FromDays(14).Add(TimeSpan.FromSeconds(2)));
        if (proofBound)
        {
            var nextAccess = new JsonWebToken(rotation.RootElement.GetProperty("access_token").GetString()!);
            Assert.False(nextAccess.TryGetClaim("email", out _));
            Assert.Equal(issuer.Email.ToUpperInvariant(), nextAccess.GetClaim("preferred_username").Value);
        }

        if (failTokenWrite)
        {
            await using (var database = issuer.TenantDatabase())
            {
                var instant = DateTime.UtcNow.AddSeconds(-15);
                Assert.Equal(1, await database.Tokens.Where(token => token.Type == TokenTypeIdentifiers.RefreshToken &&
                        token.Status == Statuses.Redeemed)
                    .ExecuteUpdateAsync(set => set.SetProperty(token => token.RedemptionDate, instant)));
            }

            using var lateReplay = await RefreshAsync(refreshToken);
            Assert.Equal(HttpStatusCode.BadRequest, lateReplay.StatusCode);
            using var deniedSuccessor = await RefreshAsync(successor);
            Assert.Equal(HttpStatusCode.BadRequest, deniedSuccessor.StatusCode);
        }

        async Task<HttpResponseMessage> RefreshAsync(string credential)
        {
            return await PostTokenAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = clientId,
                ["refresh_token"] = credential,
            });
        }

        async Task<HttpResponseMessage> PostTokenAsync(Dictionary<string, string> requestValues)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/connect/token")
            {
                Content = new FormUrlEncodedContent(requestValues),
            };
            if (proofKey is not null)
            {
                request.Headers.Add("DPoP", ProtectedResourceTests.Proof(proofKey, HttpMethod.Post,
                    new Uri(exchange.BaseAddress, "/connect/token")));
            }

            return await exchange.SendAsync(request);
        }
    }
}
