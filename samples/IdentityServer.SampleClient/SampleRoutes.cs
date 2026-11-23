using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using System.Net.Http.Headers;

namespace IdentityServer.SampleClient;

internal static class SampleRoutes
{
    private const string Page = """
        <!doctype html>
        <html lang="en">
        <head><meta charset="utf-8"><title>Identity Server sample</title></head>
        <body>
          <h1>Identity Server sample</h1>
          <nav aria-label="Sample actions">
            <a data-testid="sample-sign-in-link" href="/sign-in">Sign in</a>
            <a data-testid="sample-valid-api-link" href="/test/api">Call the sample API</a>
            <a data-testid="sample-other-tenant-api-link" href="/test/api-other-tenant">Call as another organization</a>
          </nav>
        </body>
        </html>
        """;

    public static void MapSampleRoutes(this WebApplication app)
    {
        app.MapGet("/", () => Results.Content(Page, "text/html; charset=utf-8"));
        app.MapGet("/sign-in", () => StartSignIn(invalidVerifier: false));
        app.MapGet("/test/api", (HttpContext context, IHttpClientFactory http) => CallApiAsync(context, http, "resource"));
        app.MapGet("/test/api-other-tenant", (HttpContext context, IHttpClientFactory http) =>
            CallApiAsync(context, http, "resource/other-tenant"));

        if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Sample:EnableInvalidVerifierScenario"))
        {
            app.MapGet("/test/invalid-verifier", () => StartSignIn(invalidVerifier: true));
        }
    }

    private static IResult StartSignIn(bool invalidVerifier)
    {
        var properties = new AuthenticationProperties { RedirectUri = "/" };
        if (invalidVerifier)
        {
            properties.Items["u1-invalid-verifier"] = "true";
        }

        return Results.Challenge(properties, [OpenIdConnectDefaults.AuthenticationScheme]);
    }

    private static async Task<IResult> CallApiAsync(HttpContext context, IHttpClientFactory clients, string route)
    {
        var token = await context.GetTokenAsync("access_token");
        if (token is null)
        {
            return Results.Redirect("/sign-in");
        }

        using var message = new HttpRequestMessage(HttpMethod.Get, route);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await clients.CreateClient("sample-api").SendAsync(message, context.RequestAborted);
        var allowed = response.IsSuccessStatusCode;
        return Results.Json(new { allowed }, statusCode: (int)response.StatusCode);
    }
}
