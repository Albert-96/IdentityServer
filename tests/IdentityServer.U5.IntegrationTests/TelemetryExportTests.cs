using System.Net;
using System.Text;
using System.Threading.Channels;
using IdentityServer.U1.Fixtures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace IdentityServer.U5.IntegrationTests;

public sealed class TelemetryExportTests
{
    [Fact]
    public async Task RedactsSensitivePathAndQueryBeforeExportAndProducesCorrelatedDiagnostics()
    {
        var batches = Channel.CreateUnbounded<byte[]>();
        var traces = Channel.CreateUnbounded<byte[]>();
        var metrics = Channel.CreateUnbounded<byte[]>();
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        await using var collector = builder.Build();
        collector.MapPost("/v1/logs", (HttpContext context) => ReceiveAsync(context, batches.Writer));
        collector.MapPost("/v1/traces", (HttpContext context) => ReceiveAsync(context, traces.Writer));
        collector.MapPost("/v1/metrics", (HttpContext context) => ReceiveAsync(context, metrics.Writer));
        await collector.StartAsync();
        var endpoint = new Uri(collector.Urls.Single());

        await using var issuer = new LocalIssuer();
        await issuer.StartAsync(configuration: new Dictionary<string, string>
        {
            ["IdentityServer__Telemetry__LogsEndpoint"] = new Uri(endpoint, "/v1/logs").AbsoluteUri,
            ["IdentityServer__Telemetry__TracesEndpoint"] = new Uri(endpoint, "/v1/traces").AbsoluteUri,
            ["IdentityServer__Telemetry__MetricsEndpoint"] = new Uri(endpoint, "/v1/metrics").AbsoluteUri,
            ["OTEL_METRIC_EXPORT_INTERVAL"] = "1000",
        });
        using var http = new HttpClient { BaseAddress = new Uri(issuer.BaseUri) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/unknown/path-secret%2Bencoded?token=query-secret%2Bencoded");
        request.Headers.UserAgent.ParseAdd("SyntheticFixture/1.0");
        using var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var collected = new StringBuilder();
        do
        {
            collected.Append(Encoding.UTF8.GetString(await batches.Reader.ReadAsync(deadline.Token)));
        } while (!collected.ToString().Contains("SyntheticFixture/1.0", StringComparison.Ordinal) ||
            !collected.ToString().Contains("IdentityServer.Diagnostics.Tier3", StringComparison.Ordinal));

        var payload = collected.ToString();
        Assert.Contains("IdentityServer.Access.Tier1", payload, StringComparison.Ordinal);
        Assert.Contains("TraceId", payload, StringComparison.Ordinal);
        Assert.Contains("Timestamp", payload, StringComparison.Ordinal);
        Assert.Contains("[redacted]", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("path-secret", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("query-secret", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("%2Bencoded", payload, StringComparison.OrdinalIgnoreCase);

        var tracePayload = Encoding.UTF8.GetString(await traces.Reader.ReadAsync(deadline.Token));
        Assert.Contains("issuer.request", tracePayload, StringComparison.Ordinal);
        string metricPayload;
        do
        {
            metricPayload = Encoding.UTF8.GetString(await metrics.Reader.ReadAsync(deadline.Token));
        } while (!metricPayload.Contains("identityserver.request.duration", StringComparison.Ordinal));

        Assert.DoesNotContain("trace_id", metricPayload, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task ReceiveAsync(HttpContext context, ChannelWriter<byte[]> channel)
    {
        using var body = new MemoryStream();
        await context.Request.Body.CopyToAsync(body, context.RequestAborted);
        await channel.WriteAsync(body.ToArray(), context.RequestAborted);
        context.Response.ContentType = "application/x-protobuf";
    }
}
