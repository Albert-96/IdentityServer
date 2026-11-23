using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace IdentityServer.U1.BrowserTests;

public sealed class BrowserSignInTests(BrowserFixture fixture) : IClassFixture<BrowserFixture>
{
    [Fact]
    public async Task AnAuthorizedAdministratorCanRegisterAConfidentialClient()
    {
        await using var browser = await fixture.NewBrowserAsync();
        var page = await browser.NewPageAsync();
        await page.GotoAsync(fixture.Issuer.BaseUri + "admin/clients");
        await page.GetByLabel("Organization code").FillAsync(fixture.Issuer.Organization);
        await FillCredentialsAsync(page);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Register a client" })).ToBeVisibleAsync();
        await page.GetByTestId("registration-client-id").FillAsync("browser-registered-client");
        await page.GetByLabel("Display name").FillAsync("Browser registered test client");
        await page.GetByLabel("Sign-in callback URL").FillAsync(fixture.Issuer.Callback);
        await page.GetByLabel("Scopes", new() { Exact = true }).FillAsync($"openid {fixture.Issuer.Scope}");
        await page.GetByRole(AriaRole.Button, new() { Name = "Register client" }).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Client registered" })).ToBeVisibleAsync();
        Assert.NotEmpty(await page.GetByTestId("registration-issued-secret").InputValueAsync());
    }

    [Fact]
    public async Task BrowserSignInProvidesExpectedTenantApiAccess()
    {
        await using var browser = await fixture.NewBrowserAsync();
        var page = await browser.NewPageAsync();
        await SignInAsync(page);
        var response = await page.RunAndWaitForResponseAsync(
            () => page.GetByTestId("sample-valid-api-link").ClickAsync(),
            response => response.Url == fixture.Issuer.ClientUri + "test/api");
        Assert.Equal(200, response.Status);
        Assert.Contains("\"allowed\":true", await response.TextAsync());
    }

    [Fact]
    public async Task SameTokenIsDeniedByTheOtherTenantResource()
    {
        await using var browser = await fixture.NewBrowserAsync();
        var page = await browser.NewPageAsync();
        await SignInAsync(page);
        var response = await page.RunAndWaitForResponseAsync(
            () => page.GetByTestId("sample-other-tenant-api-link").ClickAsync(),
            response => response.Url == fixture.Issuer.ClientUri + "test/api-other-tenant");
        Assert.Equal(403, response.Status);
        Assert.Contains("\"allowed\":false", await response.TextAsync());
    }

    [Fact]
    public async Task ADeliberatelyWrongPkceVerifierCannotCompleteSignIn()
    {
        await using var browser = await fixture.NewBrowserAsync();
        var page = await browser.NewPageAsync();
        await page.GotoAsync(fixture.Issuer.ClientUri + "test/invalid-verifier");
        await SubmitSignInAsync(page);
        var failure = await page.RunAndWaitForResponseAsync(
            () => page.GetByRole(AriaRole.Button, new() { Name = "Allow", Exact = true }).ClickAsync(),
            response => response.Url.StartsWith(fixture.Issuer.Callback, StringComparison.Ordinal));
        Assert.Equal(401, failure.Status);
        await Expect(page.GetByText("The sample application could not complete sign-in.")).ToBeVisibleAsync();
    }

    private async Task SignInAsync(IPage page)
    {
        await page.GotoAsync(fixture.Issuer.ClientUri);
        await page.GetByTestId("sample-sign-in-link").ClickAsync();
        await SubmitSignInAsync(page);
        await page.GetByRole(AriaRole.Button, new() { Name = "Allow", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Identity Server sample" })).ToBeVisibleAsync();
    }

    private async Task SubmitSignInAsync(IPage page)
    {
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Sign in to Example organization" })).ToBeVisibleAsync();
        await FillCredentialsAsync(page);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Review access" })).ToBeVisibleAsync();
    }

    private async Task FillCredentialsAsync(IPage page)
    {
        await page.GetByLabel("Email", new() { Exact = true }).FillAsync(fixture.Issuer.Email);
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(fixture.Issuer.Password);
    }
}
