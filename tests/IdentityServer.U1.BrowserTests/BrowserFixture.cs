using IdentityServer.U1.Fixtures;
using Microsoft.Playwright;

namespace IdentityServer.U1.BrowserTests;

public sealed class BrowserFixture : IAsyncLifetime
{
    private IPlaywright? playwright;
    private IBrowser? browser;
    internal LocalIssuer Issuer { get; } = new();

    public async Task InitializeAsync()
    {
        try
        {
            await Issuer.StartAsync();
            using var administrator = new IssuerHttp(Issuer.BaseUri);
            const string clientId = "browser-test-client";
            var secret = await administrator.RegisterAsync(Issuer, clientId);
            await Issuer.StartSamplesAsync(clientId, secret);
            playwright = await Playwright.CreateAsync();
            browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    internal Task<IBrowserContext> NewBrowserAsync() => browser!.NewContextAsync();

    public async Task DisposeAsync()
    {
        if (browser is not null)
        {
            await browser.DisposeAsync();
            browser = null;
        }

        playwright?.Dispose();
        playwright = null;
        await Issuer.DisposeAsync();
    }
}
