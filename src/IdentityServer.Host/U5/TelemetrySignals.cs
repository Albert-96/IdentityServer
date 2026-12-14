using System.Diagnostics;
using System.Diagnostics.Metrics;
using IdentityServer.Host.U1;
using Microsoft.AspNetCore.Routing;

namespace IdentityServer.Host.U5;

internal static class TelemetrySignals
{
    internal const string SourceName = "IdentityServer.Operations";
    internal const string AccessCategory = "IdentityServer.Access.Tier1";
    internal const string DiagnosticCategory = "IdentityServer.Diagnostics.Tier3";
    private static readonly ActivitySource Activities = new(SourceName);
    private static readonly Meter Meter = new(SourceName);
    private static readonly Histogram<double> RequestDuration = Meter.CreateHistogram<double>("identityserver.request.duration", "ms");
    private static readonly Counter<long> RequestFailures = Meter.CreateCounter<long>("identityserver.request.failures");

    internal static Activity Start(string name) => Activities.StartActivity(name)
        ?? new Activity(name).SetIdFormat(ActivityIdFormat.W3C).Start();

    internal static async Task CaptureAsync(HttpContext context, Func<Task> next)
    {
        using var activity = Start("issuer.request");
        var started = Stopwatch.GetTimestamp();
        var failed = false;
        try
        {
            await next();
        }
        catch
        {
            failed = true;
            throw;
        }
        finally
        {
            var request = context.Request;
            var response = context.Response;
            var logs = context.RequestServices.GetRequiredService<ILoggerFactory>();
            var issuer = new Uri(context.RequestServices.GetRequiredService<IssuerSettings>().Issuer);
            var host = string.Equals(request.Host.Value, issuer.Authority, StringComparison.OrdinalIgnoreCase)
                ? issuer.Host : "[redacted]";
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "[redacted]";
            var method = HttpMethods.IsGet(request.Method) ? "GET" :
                HttpMethods.IsPost(request.Method) ? "POST" :
                HttpMethods.IsPut(request.Method) ? "PUT" :
                HttpMethods.IsDelete(request.Method) ? "DELETE" :
                HttpMethods.IsHead(request.Method) ? "HEAD" : "OTHER";
            var status = failed ? StatusCodes.Status500InternalServerError : response.StatusCode;
            var operation = request.Path == "/connect/token" ? "token" :
                request.Path.StartsWithSegments("/signin") ? "sign_in" : "other";
            var traceId = Activity.Current?.TraceId.ToHexString();
            var now = DateTimeOffset.UtcNow;
            logs.CreateLogger(AccessCategory).LogInformation(
                "Request {Host} {Path} {Query} {ClientIp} {UserAgent} {Method} {Status} {RequestBytes} {ResponseBytes} {Timestamp} {TraceId}",
                host, route, request.QueryString.HasValue ? "[redacted]" : "",
                context.Connection.RemoteIpAddress?.ToString(),
                request.Headers.UserAgent.ToString() is { Length: <= 512 } userAgent ? userAgent : "[truncated]",
                method, status, request.ContentLength, response.ContentLength, now, traceId);
            RequestDuration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                new KeyValuePair<string, object?>("http.method", method),
                new KeyValuePair<string, object?>("http.status_code", status),
                new KeyValuePair<string, object?>("identityserver.operation", operation));
            activity.SetTag("http.response.status_code", status);
            activity.SetTag("identityserver.operation", operation);
            if (status >= 400)
            {
                RequestFailures.Add(1, new KeyValuePair<string, object?>("identityserver.operation", operation));
                var outcome = status == StatusCodes.Status429TooManyRequests ? "throttled" :
                    status >= 500 ? "dependency_or_service_failure" : "denied";
                logs.CreateLogger(DiagnosticCategory).LogWarning(
                    "Request outcome {Classification} {Operation} {Status} {Timestamp} {TraceId}.",
                    outcome, operation, status, now, traceId);
            }
        }
    }
}
