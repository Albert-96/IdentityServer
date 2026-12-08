using System.Net;
using IdentityServer.U1.Fixtures;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.U3.IntegrationTests;

public sealed class ClientCredentialsTests : IAsyncLifetime
{
    private readonly LocalIssuer issuer = new();

    public Task InitializeAsync() => issuer.StartAsync();

    public Task DisposeAsync() => issuer.DisposeAsync().AsTask();

    [Theory]
    [InlineData("signed")]
    [InlineData("encrypted")]
    [InlineData("opaque")]
    public async Task RegisteredServiceObtainsPolicySelectedAccessTokenAndInvalidRequestsAreDenied(string format)
    {
        const string clientId = "u3-service";
        using var administrator = new IssuerHttp(issuer.BaseUri);
        const string adminSession = "/api/u1/admin/session";
        using var login = await administrator.PostAsync(adminSession,
            new { organization = issuer.Organization, email = issuer.Email, password = issuer.Password },
            await administrator.GetTokenAsync(adminSession));
        login.EnsureSuccessStatusCode();
        using var registration = await administrator.PostAsync("/api/u1/admin/clients", new
        {
            clientId,
            displayName = "U3 service client",
            redirectUris = Array.Empty<string>(),
            postLogoutRedirectUris = Array.Empty<string>(),
            grant = GrantTypes.ClientCredentials,
            profile = "service",
            allowTokenExchange = true,
            scopes = new[] { issuer.Scope },
        }, await administrator.GetTokenAsync(adminSession));
        using var registered = await IssuerHttp.ReadJsonAsync(registration);
        var secret = registered.RootElement.GetProperty("clientSecret").GetString()!;
        await using (var database = issuer.TenantDatabase())
        {
            await database.ApiResources.Where(resource => resource.Name == issuer.Audience)
                .ExecuteUpdateAsync(set => set.SetProperty(resource => resource.TokenPolicy, format));
        }

        using var exchange = new HttpClient { BaseAddress = new Uri(issuer.BaseUri) };
        using var valid = await ExchangeAsync(exchange, secret, issuer.Organization, issuer.Scope);
        Assert.True(valid.IsSuccessStatusCode, $"Service token issuance failed: {(int)valid.StatusCode}. {issuer.Diagnostics}");
        using var payload = await IssuerHttp.ReadJsonAsync(valid);
        var accessToken = payload.RootElement.GetProperty("access_token").GetString()!;
        if (format == "signed")
        {
            var token = new JsonWebToken(accessToken);
            Assert.Equal(issuer.TenantId.ToString(), token.GetClaim("tenant_id").Value);
            Assert.Equal("service", token.GetClaim("subject_kind").Value);
            Assert.StartsWith("client:", token.Subject);
            Assert.Equal(issuer.Audience, Assert.Single(token.Audiences));
        }
        else
        {
            Assert.Equal(format == "encrypted" ? 5 : 1, accessToken.Split('.').Length);
        }
        Assert.False(payload.RootElement.TryGetProperty("refresh_token", out _));
        Assert.False(payload.RootElement.TryGetProperty("id_token", out _));
        using var exchanged = await TradeAsync(exchange, accessToken, secret, issuer.Audience);
        Assert.True(exchanged.IsSuccessStatusCode, (await exchanged.Content.ReadAsStringAsync()) + issuer.Diagnostics);
        using var trade = await IssuerHttp.ReadJsonAsync(exchanged);
        Assert.Equal(TokenTypeIdentifiers.AccessToken, trade.RootElement.GetProperty("issued_token_type").GetString());
        Assert.False(trade.RootElement.TryGetProperty("refresh_token", out _));
        using var deniedTarget = await TradeAsync(exchange, accessToken, secret, "internal-support");
        Assert.Equal(HttpStatusCode.BadRequest, deniedTarget.StatusCode);

        using var rejectedClient = await ExchangeAsync(exchange, "wrong-secret", issuer.Organization, issuer.Scope);
        using var rejectedTenant = await ExchangeAsync(exchange, secret, "missing-tenant", issuer.Scope);
        using var rejectedScope = await ExchangeAsync(exchange, secret, issuer.Organization, $"{issuer.Scope} openid");
        Assert.False(rejectedClient.IsSuccessStatusCode);
        Assert.False(rejectedTenant.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, rejectedScope.StatusCode);

        using var active = await IntrospectAsync(exchange, "/connect/introspect", accessToken, secret);
        using var activeData = await IssuerHttp.ReadJsonAsync(active);
        Assert.True(activeData.RootElement.GetProperty("active").GetBoolean());
        using var revocation = await IntrospectAsync(exchange, "/connect/revoke", accessToken, secret);
        Assert.True(revocation.IsSuccessStatusCode);
        using var inactive = await IntrospectAsync(exchange, "/connect/introspect", accessToken, secret);
        using var inactiveData = await IssuerHttp.ReadJsonAsync(inactive);
        Assert.False(inactiveData.RootElement.GetProperty("active").GetBoolean());
        using var deniedSource = await TradeAsync(exchange, accessToken, secret, issuer.Audience);
        Assert.False(deniedSource.IsSuccessStatusCode);
        if (format == "encrypted")
        {
            await using var database = issuer.TenantDatabase();
            await database.ApiResources.Where(resource => resource.Name == issuer.Audience)
                .ExecuteUpdateAsync(set => set.SetProperty(resource => resource.Name, "no-encryption-key"));
            using var missingKey = await ExchangeAsync(exchange, secret, issuer.Organization, issuer.Scope);
            Assert.Equal(HttpStatusCode.BadRequest, missingKey.StatusCode);
        }

        static async Task<HttpResponseMessage> ExchangeAsync(HttpClient client, string credential, string tenant, string scope)
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = GrantTypes.ClientCredentials,
                ["client_id"] = clientId,
                ["client_secret"] = credential,
                ["tenant_hint"] = tenant,
                ["scope"] = scope,
            });
            return await client.PostAsync("/connect/token", form);
        }

        async Task<HttpResponseMessage> IntrospectAsync(HttpClient client, string endpoint, string token, string credential)
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["token"] = token,
                ["client_id"] = clientId,
                ["client_secret"] = credential,
                ["tenant_hint"] = issuer.Organization,
            });
            return await client.PostAsync(endpoint, form);
        }

        async Task<HttpResponseMessage> TradeAsync(HttpClient client, string token, string credential, string audience)
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = GrantTypes.TokenExchange,
                ["client_id"] = clientId,
                ["client_secret"] = credential,
                ["tenant_hint"] = issuer.Organization,
                ["subject_token"] = token,
                ["subject_token_type"] = TokenTypeIdentifiers.AccessToken,
                ["scope"] = issuer.Scope,
                ["audience"] = audience,
            });
            return await client.PostAsync("/connect/token", form);
        }
    }
}
