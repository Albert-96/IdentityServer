using IdentityServer.Application.Authorization;
using Microsoft.AspNetCore.Diagnostics;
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
        app.MapHealthChecks("/health/live");
        app.MapSignInEndpoints();
        app.MapAdminClientEndpoints();
        app.MapProtocolEndpoints();
        MapUi(app);
    }

    private static void MapUi(WebApplication app)
    {
        var content = app.Configuration["IdentityServer:UiPath"] ??
            (app.Environment.IsDevelopment()
                ? Path.Combine(app.Environment.ContentRootPath, "..", "IdentityServer.Ui", "dist", "browser")
                : Path.Combine(app.Environment.ContentRootPath, "wwwroot"));
        content = Path.GetFullPath(content);
        if (Directory.Exists(content))
        {
            app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(content) });
        }

        var index = Path.Combine(content, "index.html");
        app.MapGet("/signin", () => UiFile(index));
        app.MapGet("/admin/clients", () => UiFile(index));
    }

    private static IResult UiFile(string index) =>
        File.Exists(index) ? Results.File(index, "text/html; charset=utf-8") : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
}
