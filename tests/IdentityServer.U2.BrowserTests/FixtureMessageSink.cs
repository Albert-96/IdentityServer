using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace IdentityServer.U2.BrowserTests;

internal sealed class FixtureMessageSink : IAsyncDisposable
{
    private readonly string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    private readonly ConcurrentQueue<DeliveredMessage> delivered = new();
    private WebApplication? server;

    public IReadOnlyList<DeliveredMessage> Delivered => delivered.ToArray();

    public async Task StartAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0, listener => listener.UseHttps()));
        server = builder.Build();
        server.MapPost("/delivery", CaptureAsync);
        await server.StartAsync();
    }

    public void Configure(IDictionary<string, string> configuration)
    {
        var address = new Uri(server!.Urls.Single());
        configuration["IdentityServer__Accounts__MessageEndpoint"] = $"https://localhost:{address.Port}/delivery";
        configuration["IdentityServer__Accounts__MessageAccessToken"] = token;
    }

    private async Task<IResult> CaptureAsync(HttpRequest request)
    {
        if (request.Headers.Authorization != $"Bearer {token}" || !Guid.TryParseExact(request.Headers["Idempotency-Key"], "N", out var delivery))
        {
            return Results.Unauthorized();
        }

        using var payload = await JsonDocument.ParseAsync(request.Body);
        var message = payload.RootElement;
        delivered.Enqueue(new(delivery, message.GetProperty("recipient").GetString()!, message.GetProperty("link").GetString()!));
        return Results.Accepted();
    }

    public async ValueTask DisposeAsync()
    {
        if (server is not null)
        {
            await server.DisposeAsync();
        }
    }

    public sealed record DeliveredMessage(Guid Id, string Recipient, string Link);
}
