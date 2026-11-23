using System.Net;
using IdentityServer.U1.Fixtures;

namespace IdentityServer.U1.IntegrationTests;

public sealed class IssuerReplicaTests
{
    [Fact]
    public async Task ASecondIssuerInstanceAcceptsTheSharedSessionAndSharesThrottling()
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync();
        var replica = await issuer.StartReplicaAsync();
        var cookies = new CookieContainer();
        using var first = new IssuerHttp(issuer.BaseUri, cookies);
        using var second = new IssuerHttp(replica, cookies, new Uri(issuer.BaseUri).Authority);

        await first.RegisterAsync(issuer, "shared-session-fixture");
        using var session = await second.GetAsync("/api/u1/admin/session");
        using var view = await IssuerHttp.ReadJsonAsync(session);
        Assert.Equal("Example organization", view.RootElement.GetProperty("organization").GetString());

        var token = await first.GetTokenAsync("/api/u1/admin/session");
        for (var count = 0; count < 11; count++)
        {
            using var failure = await first.PostAsync("/api/u1/admin/session",
                new { organization = issuer.Organization, email = issuer.Email, password = "synthetic-invalid" }, token);
            Assert.Equal(HttpStatusCode.Unauthorized, failure.StatusCode);
        }

        using var throttled = await second.PostAsync("/api/u1/admin/session",
            new { organization = issuer.Organization, email = issuer.Email, password = "synthetic-invalid" }, token);
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
    }
}
