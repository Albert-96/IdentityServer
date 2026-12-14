using IdentityServer.Application.Audit;
using IdentityServer.Application.Observability;
using IdentityServer.Infrastructure.Audit;
using IdentityServer.Infrastructure.Persistence;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace IdentityServer.Host.U5;

internal static class OperationsRegistration
{
    internal static void AddOperations(this WebApplicationBuilder builder)
    {
        var production = builder.Environment.IsProduction();
        var auditOptions = AuditDeliveryOptions.Read(builder.Configuration, production);
        if (production)
        {
            var retention = builder.Configuration.GetSection("IdentityServer:TelemetryRetention");
            var policy = TelemetryRetention.Create(
                retention["RequestAccessDays"], retention["AuditDays"], retention["DiagnosticsDays"]);
            builder.Services.AddSingleton(policy);
            auditOptions = auditOptions! with { SettledEvidenceRetentionDays = policy.AuditDays };
        }

        if (auditOptions is not null)
        {
            builder.Services.AddSingleton(auditOptions);
            builder.Services.AddSingleton<AuditIncidentReporter>();
            builder.Services.AddSingleton<IAuditSink, DurableAuditSink>();
            builder.Services.AddHttpClient<AuditSpoolDelivery>(client => client.MaxResponseContentBufferSize = 16 * 1024)
                .ConfigurePrimaryHttpMessageHandler(() =>
                new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            builder.Services.AddHostedService<AuditSpoolWorker>();
        }

        builder.Services.AddScoped<AuthorizationPruner>();
        builder.Services.AddHostedService<PruningWorker>();
        builder.Services.AddHealthChecks().AddCheck<IssuerReadiness>("issuer-dependencies", tags: ["ready"],
            timeout: TimeSpan.FromSeconds(3));
        ConfigureTelemetry(builder, production, auditOptions is not null);
    }

    private static void ConfigureTelemetry(WebApplicationBuilder builder, bool production, bool durableAudit)
    {
        var section = builder.Configuration.GetSection("IdentityServer:Telemetry");
        var logs = Endpoint(section["LogsEndpoint"], production);
        var traces = Endpoint(section["TracesEndpoint"], production);
        var metrics = Endpoint(section["MetricsEndpoint"], production);
        var headers = section["Headers"];
        if (production && string.IsNullOrWhiteSpace(headers))
        {
            throw new InvalidOperationException("Configure authenticated OTLP headers for production telemetry.");
        }

        var legacy = builder.Configuration["IdentityServer:OtlpEndpoint"];
        builder.Logging.AddFilter<Microsoft.Extensions.Logging.Console.ConsoleLoggerProvider>(
            TelemetrySignals.AccessCategory, LogLevel.None);
        if (logs is not null || !durableAudit && !string.IsNullOrEmpty(legacy))
        {
            builder.Logging.AddFilter<OpenTelemetryLoggerProvider>((category, _) => logs is not null
                ? category is TelemetrySignals.AccessCategory or TelemetrySignals.DiagnosticCategory ||
                    !durableAudit && category == "IdentityServer.Audit.Tier2"
                : category == "IdentityServer.Audit.Tier2");
            builder.Logging.AddOpenTelemetry(options => options.AddOtlpExporter(exporter =>
                Configure(exporter, logs ?? new Uri(legacy!), headers)));
        }

        if (traces is not null)
        {
            builder.Services.AddSingleton(_ => Sdk.CreateTracerProviderBuilder().AddSource(TelemetrySignals.SourceName)
                .SetSampler(new AlwaysOnSampler())
                .AddOtlpExporter(exporter => Configure(exporter, traces, headers)).Build());
            builder.Services.AddHostedService<TraceProviderLifetime>();
        }

        if (metrics is not null)
        {
            builder.Services.AddSingleton(_ => Sdk.CreateMeterProviderBuilder().AddMeter(TelemetrySignals.SourceName)
                .AddOtlpExporter((exporter, reader) =>
                {
                    Configure(exporter, metrics, headers);
                    reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds =
                        builder.Configuration.GetValue("OTEL_METRIC_EXPORT_INTERVAL", 60_000);
                }).Build());
            builder.Services.AddHostedService<MetricProviderLifetime>();
        }
    }

    private static Uri? Endpoint(string? value, bool required)
    {
        if (!required && string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !(uri.Scheme == Uri.UriSchemeHttps || !required && uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidOperationException("Configure valid external telemetry endpoints.");
        }

        return uri;
    }

    private static void Configure(OtlpExporterOptions exporter, Uri endpoint, string? headers)
    {
        exporter.Endpoint = endpoint;
        exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
        if (!string.IsNullOrWhiteSpace(headers))
        {
            exporter.Headers = headers;
        }
    }

    private sealed class TraceProviderLifetime(TracerProvider provider) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken)
        {
            provider.ForceFlush(5000);
            return Task.CompletedTask;
        }
    }

    private sealed class MetricProviderLifetime(MeterProvider provider) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken)
        {
            provider.ForceFlush(5000);
            return Task.CompletedTask;
        }
    }
}
