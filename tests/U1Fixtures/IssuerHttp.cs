using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace IdentityServer.U1.Fixtures;

internal sealed class IssuerHttp : IDisposable
{
    private readonly HttpClient client;

    public IssuerHttp(string origin, CookieContainer? cookies = null, string? host = null)
    {
        client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            CookieContainer = cookies ?? new CookieContainer(),
        }) { BaseAddress = new Uri(origin) };
        if (host is not null)
        {
            client.DefaultRequestHeaders.Host = host;
        }
    }

    public Task<HttpResponseMessage> GetAsync(string path) => client.GetAsync(path);

    public async Task<HttpResponseMessage> PostFormAsync(string path, IReadOnlyDictionary<string, string> values, string? proof = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(values) };
        if (proof is not null)
        {
            request.Headers.Add("DPoP", proof);
        }

        return await client.SendAsync(request);
    }

    public Task<HttpResponseMessage> PostAsync(string path, object payload, string? csrfToken) =>
        SendJsonAsync(HttpMethod.Post, path, payload, csrfToken);

    public Task<HttpResponseMessage> PutAsync(string path, object payload, string? csrfToken) =>
        SendJsonAsync(HttpMethod.Put, path, payload, csrfToken);

    private async Task<HttpResponseMessage> SendJsonAsync(HttpMethod method, string path, object payload, string? csrfToken)
    {
        using var message = new HttpRequestMessage(method, path) { Content = JsonContent.Create(payload) };
        if (csrfToken is not null)
        {
            message.Headers.Add("X-CSRF-Token", csrfToken);
        }

        return await client.SendAsync(message);
    }

    public async Task<string> GetTokenAsync(string path)
    {
        using var response = await GetAsync(path);
        using var content = await ReadJsonAsync(response);
        return content.RootElement.GetProperty("csrfToken").GetString()!;
    }

    public async Task<string> RegisterAsync(LocalIssuer issuer, string clientId, string? postLogoutUri = null)
    {
        var token = await GetTokenAsync("/api/u1/admin/session");
        using var login = await PostAsync("/api/u1/admin/session",
            new { organization = issuer.Organization, email = issuer.Email, password = issuer.Password }, token);
        login.EnsureSuccessStatusCode();
        token = await GetTokenAsync("/api/u1/admin/session");
        using var registration = await PostAsync("/api/u1/admin/clients", new
        {
            clientId,
            displayName = "U1 synthetic client",
            redirectUris = new[] { issuer.Callback },
            postLogoutRedirectUris = postLogoutUri is null ? [] : new[] { postLogoutUri },
            grant = "authorization_code",
            scopes = new[] { "openid", issuer.Scope },
        }, token);
        using var result = await ReadJsonAsync(registration);
        return result.RootElement.GetProperty("clientSecret").GetString()!;
    }

    public static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Fixture request returned HTTP {(int)response.StatusCode}.");
        }

        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    public void Dispose() => client.Dispose();
}
