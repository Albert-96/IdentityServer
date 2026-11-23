using System.Net;
using System.Security.Cryptography;
using System.Text;
using IdentityServer.U1.Fixtures;
using Microsoft.AspNetCore.WebUtilities;

namespace IdentityServer.U1.IntegrationTests;

public sealed class IssuerProtocolTests : IAsyncLifetime
{
    private readonly LocalIssuer issuer = new();

    public Task InitializeAsync() => issuer.StartAsync();
    public Task DisposeAsync() => issuer.DisposeAsync().AsTask();

    [Fact]
    public async Task MissingCsrfIsRejectedBeforeAdminCredentialsAreProcessed()
    {
        using var client = new IssuerHttp(issuer.BaseUri);
        using var response = await client.PostAsync("/api/u1/admin/session",
            new { organization = issuer.Organization, email = issuer.Email, password = issuer.Password }, null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("form_expired", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AuthorizationCodeUsesTheOriginalRequestAndRedeemsOnlyOnceWithoutABrowserCookie()
    {
        const string clientId = "fixture-protocol-client";
        using var administrator = new IssuerHttp(issuer.BaseUri);
        var secret = await administrator.RegisterAsync(issuer, clientId);
        using var browser = new IssuerHttp(issuer.BaseUri);
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var request = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            ["response_type"] = "code", ["client_id"] = clientId, ["redirect_uri"] = issuer.Callback,
            ["scope"] = $"openid {issuer.Scope}", ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256", ["state"] = "preserve-me", ["nonce"] = "test-nonce",
            ["tenant_hint"] = issuer.Organization,
        });
        using var initial = await browser.GetAsync(request);
        Assert.Equal(HttpStatusCode.Redirect, initial.StatusCode);
        var flow = QueryHelpers.ParseQuery(initial.Headers.Location!.OriginalString.Split('?')[1])["flow"];
        var interaction = $"/api/u1/signin/{flow}";
        var csrf = await browser.GetTokenAsync(interaction);
        using var credentials = await browser.PostAsync(interaction + "/credentials",
            new { email = issuer.Email, password = issuer.Password }, csrf);
        credentials.EnsureSuccessStatusCode();

        using var consent = await browser.PostAsync(interaction + "/consent", new { approved = true },
            await browser.GetTokenAsync(interaction));
        using var consentData = await IssuerHttp.ReadJsonAsync(consent);
        using var callback = await browser.GetAsync(consentData.RootElement.GetProperty("next").GetString()!);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal(issuer.Callback, callback.Headers.Location!.GetLeftPart(UriPartial.Path));
        var values = QueryHelpers.ParseQuery(callback.Headers.Location.Query);
        Assert.Equal("preserve-me", values["state"].ToString());
        var code = values["code"].ToString();
        Assert.NotEmpty(code);

        using var exchange = new HttpClient { BaseAddress = new Uri(issuer.BaseUri) };
        using var invalid = await ExchangeAsync(exchange, clientId, secret, code, new string('A', 43));
        Assert.True(invalid.StatusCode == HttpStatusCode.BadRequest, $"Unexpected invalid exchange status {(int)invalid.StatusCode}. {issuer.Diagnostics}");
        using var first = await ExchangeAsync(exchange, clientId, secret, code, verifier);
        Assert.True(first.IsSuccessStatusCode, $"Unexpected valid exchange status {(int)first.StatusCode}. {issuer.Diagnostics}");
        using var tokens = await IssuerHttp.ReadJsonAsync(first);
        Assert.True(tokens.RootElement.TryGetProperty("access_token", out _));
        Assert.True(tokens.RootElement.TryGetProperty("id_token", out _));
        using var replay = await ExchangeAsync(exchange, clientId, secret, code, verifier);
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
    }

    private async Task<HttpResponseMessage> ExchangeAsync(HttpClient client, string clientId, string secret, string code, string verifier)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["client_id"] = clientId, ["client_secret"] = secret,
            ["redirect_uri"] = issuer.Callback, ["code"] = code, ["code_verifier"] = verifier,
        });
        return await client.PostAsync("/connect/token", form);
    }
}
