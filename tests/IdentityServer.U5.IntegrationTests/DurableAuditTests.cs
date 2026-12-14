using System.Net;
using System.Text;
using IdentityServer.Application.Audit;
using IdentityServer.Domain.Audit;
using IdentityServer.Infrastructure.Audit;
using IdentityServer.Infrastructure.Persistence;
using IdentityServer.U1.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace IdentityServer.U5.IntegrationTests;

public sealed class DurableAuditTests
{
    [Fact]
    public async Task PartialResponseIsRetainedUntilExplicitReconciliationAndNotReplayed()
    {
        await using var fixture = new OperationalDatabase("IDENTITYSERVER_CATALOG_TEST_CONNECTION", "Audit");
        await using var database = fixture.Catalog();
        await database.Database.MigrateAsync();
        using var directory = new IncidentDirectory();
        var options = new AuditDeliveryOptions(new Uri("https://localhost/v1/logs"), "synthetic-auth", 1, directory.Path);
        var incidents = new AuditIncidentReporter(options, TimeProvider.System, NullLogger<AuditIncidentReporter>.Instance);
        await using var services = new ServiceCollection()
            .AddDbContext<CatalogDbContext>(builder => builder.UseSqlServer(fixture.ConnectionString)).BuildServiceProvider();
        var sink = new DurableAuditSink(services.GetRequiredService<IServiceScopeFactory>(), options, incidents, TimeProvider.System);
        var entry = NewEvent();
        Assert.Equal(AuditSubmission.Accepted, await sink.SubmitAsync(entry, CancellationToken.None));
        Assert.Equal(AuditSubmission.Accepted, await sink.SubmitAsync(entry, CancellationToken.None));
        Assert.Equal(AuditSubmission.InvalidEvent,
            await sink.SubmitAsync(entry with { Timestamp = entry.Timestamp.AddSeconds(1) }, CancellationToken.None));
        Assert.Equal(AuditSubmission.RetryableFailure, await sink.SubmitAsync(NewEvent(), CancellationToken.None));
        Assert.True(new AuditIncidentReporter(options, TimeProvider.System,
            NullLogger<AuditIncidentReporter>.Instance).Degraded);

        var collector = new Collector(HttpStatusCode.OK, """{"partialSuccess":{"rejectedLogRecords":"1"}}""");
        using var client = new HttpClient(collector);
        var delivery = new AuditSpoolDelivery(database, options, incidents, TimeProvider.System, client);
        await delivery.DispatchAsync(CancellationToken.None);
        await delivery.DispatchAsync(CancellationToken.None);
        Assert.Equal(1, collector.Requests);
        Assert.Contains(entry.EventId.ToString(), collector.Payload, StringComparison.OrdinalIgnoreCase);
        var pending = await database.AuditSpool.AsNoTracking().SingleAsync();
        Assert.Equal(AuditSpoolState.Partial, pending.State);
        Assert.Equal(1, pending.RejectedCount);
        Assert.NotNull(pending.SafePayload);
        var actor = Guid.NewGuid();
        Assert.Equal(1, await AuditSpoolDelivery.ReconcileAsync(database, pending.BatchId!.Value, actor,
            "lost", DateTimeOffset.UtcNow, CancellationToken.None));
        var reconciled = await database.AuditSpool.AsNoTracking().SingleAsync();
        Assert.Equal(actor, reconciled.ReconciledBy);
        Assert.Null(reconciled.SafePayload);
        Assert.Equal(AuditSubmission.Accepted, await sink.SubmitAsync(NewEvent(), CancellationToken.None));
    }

    [Fact]
    public async Task MissingSpoolProducesPersistentIndependentIncidentWithoutClaimingAcceptance()
    {
        await using var fixture = new OperationalDatabase("IDENTITYSERVER_CATALOG_TEST_CONNECTION", "AbsentAudit");
        using var directory = new IncidentDirectory();
        var options = new AuditDeliveryOptions(new Uri("https://localhost/v1/logs"), null, 1, directory.Path);
        var incidents = new AuditIncidentReporter(options, TimeProvider.System, NullLogger<AuditIncidentReporter>.Instance);
        await using var services = new ServiceCollection()
            .AddDbContext<CatalogDbContext>(builder => builder.UseSqlServer(fixture.ConnectionString)).BuildServiceProvider();
        var sink = new DurableAuditSink(services.GetRequiredService<IServiceScopeFactory>(), options, incidents, TimeProvider.System);
        var entry = NewEvent();

        Assert.Equal(AuditSubmission.RetryableFailure, await sink.SubmitAsync(entry, CancellationToken.None));
        Assert.True(new AuditIncidentReporter(options, TimeProvider.System,
            NullLogger<AuditIncidentReporter>.Instance).Degraded);
        var incident = Assert.Single(Directory.GetFiles(directory.Path));
        var evidence = await File.ReadAllTextAsync(incident);
        Assert.Contains("storage-unavailable", evidence, StringComparison.Ordinal);
        Assert.DoesNotContain(entry.TraceId, evidence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InterruptedSendIsRetainedAsUncertainAfterWorkerRestart()
    {
        await using var fixture = new OperationalDatabase("IDENTITYSERVER_CATALOG_TEST_CONNECTION", "AuditRestart");
        await using var database = fixture.Catalog();
        await database.Database.MigrateAsync();
        using var directory = new IncidentDirectory();
        var options = new AuditDeliveryOptions(new Uri("https://localhost/v1/logs"), "synthetic-auth", 1, directory.Path);
        var incidents = new AuditIncidentReporter(options, TimeProvider.System, NullLogger<AuditIncidentReporter>.Instance);
        var entry = NewEvent();
        var batch = Guid.NewGuid();
        database.AuditSpool.Add(new()
        {
            EventId = entry.EventId,
            PayloadDigest = new string('1', 64),
            SafePayload = System.Text.Json.JsonSerializer.Serialize(entry),
            ReceivedAt = entry.Timestamp,
            State = AuditSpoolState.Sending,
            AttemptedAt = DateTimeOffset.UtcNow.AddMinutes(-3),
            BatchId = batch,
        });
        await database.SaveChangesAsync();

        var collector = new Collector(HttpStatusCode.OK, "{}");
        using var client = new HttpClient(collector);
        await new AuditSpoolDelivery(database, options, incidents, TimeProvider.System, client)
            .DispatchAsync(CancellationToken.None);

        Assert.Equal(0, collector.Requests);
        var unresolved = await database.AuditSpool.AsNoTracking().SingleAsync();
        Assert.Equal(AuditSpoolState.Uncertain, unresolved.State);
        Assert.Equal(batch, unresolved.BatchId);
        Assert.NotNull(unresolved.SafePayload);
        Assert.True(incidents.Degraded);
    }

    [Fact]
    public async Task AdministrativeChangeRemainsAvailableDuringIndependentAuditDependencyOutage()
    {
        await using var unavailable = new OperationalDatabase("IDENTITYSERVER_CATALOG_TEST_CONNECTION", "UnavailableSpool");
        using var directory = new IncidentDirectory();
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync(configuration: new Dictionary<string, string>
        {
            ["IdentityServer__AuditDelivery__Endpoint"] = "http://127.0.0.1:1/v1/logs",
            ["IdentityServer__AuditDelivery__IncidentDirectory"] = directory.Path,
            ["IdentityServer__AuditDelivery__Capacity"] = "10",
            ["IdentityServer__AuditDelivery__ConnectionString"] = unavailable.ConnectionString,
        });
        using var http = new IssuerHttp(issuer.BaseUri);

        var value = await http.RegisterAsync(issuer, "audit-outage-client");
        Assert.False(string.IsNullOrWhiteSpace(value));
        using var live = await http.GetAsync("/health/live");
        using var ready = await http.GetAsync("/health/ready");
        using var telemetry = await http.GetAsync("/health/telemetry");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, telemetry.StatusCode);
        Assert.NotEmpty(Directory.GetFiles(directory.Path, "audit-*.json"));
    }

    private static AuditEvent NewEvent() => new(Guid.NewGuid(), AuditScope.Platform,
        AuditEventType.PlatformAdministration, AuditOutcome.Succeeded, DateTimeOffset.UtcNow,
        Guid.NewGuid().ToString("N"), null, Guid.NewGuid(), Guid.NewGuid(), null, null, AuditAction.Update,
        AuditObjectType.EmployeeRole);

    private sealed class Collector(HttpStatusCode code, string response) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        public string Payload { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("synthetic-auth", request.Headers.Authorization?.Parameter);
            Payload = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new(code) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class IncidentDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, $"audit-incidents-{Guid.NewGuid():N}");

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                foreach (var file in Directory.GetFiles(Path, "audit-*.json"))
                {
                    File.Delete(file);
                }

                Directory.Delete(Path);
            }
        }
    }
}
