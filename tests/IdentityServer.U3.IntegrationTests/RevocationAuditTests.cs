using System.Net;
using System.Text;
using System.Threading.Channels;
using IdentityServer.U1.Fixtures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.U3.IntegrationTests;

public sealed class RevocationAuditTests
{
    [Fact]
    public async Task ClientTokenRevocationIsScopedIdempotentAndEmitsSanitizedAudit()
    {
        var batches = Channel.CreateUnbounded<byte[]>();
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        await using var collector = builder.Build();
        collector.MapPost("/v1/logs", async (HttpContext context) =>
        {
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body, context.RequestAborted);
            await batches.Writer.WriteAsync(body.ToArray(), context.RequestAborted);
            return Results.Bytes([], "application/x-protobuf");
        });
        await collector.StartAsync();

        await using var issuer = new LocalIssuer();
        await issuer.StartAsync(new Uri(new Uri(collector.Urls.Single()), "/v1/logs"));
        using var admin = new IssuerHttp(issuer.BaseUri);
        const string adminSession = "/api/u1/admin/session";
        using var login = await admin.PostAsync(adminSession,
            new { organization = issuer.Organization, email = issuer.Email, password = issuer.Password },
            await admin.GetTokenAsync(adminSession));
        login.EnsureSuccessStatusCode();

        const string owner = "audit-token-owner";
        const string unrelated = "audit-token-unrelated";
        var ownerSecret = await RegisterAsync(owner);
        var unrelatedSecret = await RegisterAsync(unrelated);
        using var client = new IssuerHttp(issuer.BaseUri);
        using var created = await client.PostFormAsync("/connect/token", new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = owner,
            ["client_secret"] = ownerSecret,
            ["tenant_hint"] = issuer.Organization,
            ["scope"] = issuer.Scope,
        });
        using var response = await IssuerHttp.ReadJsonAsync(created);
        var token = response.RootElement.GetProperty("access_token").GetString()!;

        using var fromUnrelated = await RevokeAsync(unrelated, unrelatedSecret);
        Assert.Equal(HttpStatusCode.OK, fromUnrelated.StatusCode);
        await using (var database = issuer.TenantDatabase())
        {
            Assert.Equal("valid", (await database.Tokens.AsNoTracking().SingleAsync()).Status);
        }

        using var fromOwner = await RevokeAsync(owner, ownerSecret);
        using var repeated = await RevokeAsync(owner, ownerSecret);
        Assert.Equal(HttpStatusCode.OK, fromOwner.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        await using (var database = issuer.TenantDatabase())
        {
            var stored = await database.Tokens.AsNoTracking().SingleAsync();
            Assert.Equal("revoked", stored.Status);
        }

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var payload = new StringBuilder();
        do
        {
            payload.Append(Encoding.UTF8.GetString(await batches.Reader.ReadAsync(deadline.Token)));
        } while (!payload.ToString().Contains("TokenRevocation", StringComparison.Ordinal));

        var exported = payload.ToString();
        Assert.Contains("TraceId", exported);
        Assert.Contains("TargetTenantId", exported);
        Assert.DoesNotContain(owner, exported);
        Assert.DoesNotContain(unrelated, exported);
        Assert.DoesNotContain(token, exported);
        Assert.DoesNotContain(ownerSecret, exported);
        Assert.DoesNotContain(unrelatedSecret, exported);
        Assert.DoesNotContain(issuer.Email, exported);

        async Task<string> RegisterAsync(string identifier)
        {
            using var registered = await admin.PostAsync("/api/u1/admin/clients", new
            {
                clientId = identifier,
                displayName = "Audit fixture client",
                redirectUris = Array.Empty<string>(),
                postLogoutRedirectUris = Array.Empty<string>(),
                grant = "client_credentials",
                profile = "service",
                scopes = new[] { issuer.Scope },
            }, await admin.GetTokenAsync(adminSession));
            using var data = await IssuerHttp.ReadJsonAsync(registered);
            return data.RootElement.GetProperty("clientSecret").GetString()!;
        }

        Task<HttpResponseMessage> RevokeAsync(string identifier, string credential) =>
            client.PostFormAsync("/connect/revoke", new Dictionary<string, string>
            {
                ["client_id"] = identifier,
                ["client_secret"] = credential,
                ["tenant_hint"] = issuer.Organization,
                ["token"] = token,
            });
    }
}
