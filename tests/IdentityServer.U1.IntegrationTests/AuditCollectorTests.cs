using System.Net;
using System.Text;
using System.Threading.Channels;
using IdentityServer.U1.Fixtures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace IdentityServer.U1.IntegrationTests;

public sealed class AuditCollectorTests
{
    [Fact]
    public async Task OtlpCollectorReceivesOnlyAllowListedAuditFields()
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
        var endpoint = new Uri(new Uri(collector.Urls.Single()), "/v1/logs");

        await using var issuer = new LocalIssuer();
        await issuer.StartAsync(endpoint);
        using var admin = new IssuerHttp(issuer.BaseUri);
        const string clientId = "synthetic-collector-client";
        var secret = await admin.RegisterAsync(issuer, clientId);

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var collected = new StringBuilder();
        do
        {
            collected.Append(Encoding.UTF8.GetString(await batches.Reader.ReadAsync(deadline.Token)));
        } while (!collected.ToString().Contains("ClientRegistration", StringComparison.Ordinal));

        var payload = collected.ToString();
        Assert.Contains("Authentication", payload);
        Assert.Contains("IdentityServer.Audit.Tier2", payload);
        Assert.Contains("EventId", payload);
        Assert.Contains("TargetTenantId", payload);
        Assert.Contains("ActorUserId", payload);
        Assert.Contains("TraceId", payload);
        Assert.Contains("ObjectId", payload);
        Assert.DoesNotContain(issuer.Email, payload);
        Assert.DoesNotContain(issuer.Password, payload);
        Assert.DoesNotContain(clientId, payload);
        Assert.DoesNotContain(secret, payload);
    }
}
