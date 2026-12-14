using IdentityServer.Application.Authorization;
using IdentityServer.Host.U5;
using IdentityServer.Infrastructure.Audit;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;

namespace IdentityServer.Host.U1;

internal static class IssuerPipeline
{
    public static void UseIssuer(this WebApplication app, IssuerSettings settings)
    {
        var issuer = new Uri(settings.Issuer);
        app.UseExceptionHandler(error => error.Run(async context =>
        {
            var cause = context.Features.Get<IExceptionHandlerFeature>()?.Error;
            if (cause is SharedStateUnavailableException or SqlException or DbUpdateException)
            {
                await BrowserResponses.Unavailable().ExecuteAsync(context);
                return;
            }

            await Results.StatusCode(StatusCodes.Status500InternalServerError).ExecuteAsync(context);
        }));

        app.Use(TelemetrySignals.CaptureAsync);
        app.Use(async (context, next) =>
        {
            if (!context.Request.IsHttps || !string.Equals(context.Request.Host.Value, issuer.Authority, StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            context.Response.Headers.ContentSecurityPolicy =
                "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'self'; frame-ancestors 'none'; form-action 'self'";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/connect"))
            {
                context.Response.Headers.CacheControl = "no-store";
            }

            await next();
        });

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseMiddleware<BrowserFlowMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.UseHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
        app.MapGet("/health/telemetry", (HttpContext context) =>
            context.RequestServices.GetService<AuditIncidentReporter>()?.Degraded == true
                ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
                : Results.NoContent());
        MapUi(app);
        app.MapControllers();
    }

    private static void MapUi(WebApplication app)
    {
        var content = IssuerUiController.ResolveContentRoot(app.Configuration, app.Environment);
        if (Directory.Exists(content))
        {
            app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(content) });
        }
    }
}
