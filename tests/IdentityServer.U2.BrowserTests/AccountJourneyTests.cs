using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using IdentityServer.U1.Fixtures;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace IdentityServer.U2.BrowserTests;

public sealed class AccountJourneyTests
{
    [Fact]
    public async Task DirectInvitationSupportsKeyboardActivationAndScopedConsentRevocation()
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync(configuration: Settings());
        const string clientId = "u2-local-journey";
        using var admin = new IssuerHttp(issuer.BaseUri);
        await admin.RegisterAsync(issuer, clientId);
        await using var browser = await JourneyBrowser.StartAsync();
        var page = await browser.Context.NewPageAsync();
        var invite = await SeedInvitationAsync(issuer, "local-invitee@example.test");
        var password = Password();
        await page.GotoAsync(Link(issuer, "/account/invite", AccountMessageKind.Invitation, invite));
        var input = page.GetByLabel("New password");
        await input.FillAsync(password);
        await input.PressAsync("Tab");
        var activate = page.GetByRole(AriaRole.Button, new() { Name = "Activate account" });
        await Expect(activate).ToBeFocusedAsync();
        await activate.PressAsync("Enter");
        await Expect(page.GetByRole(AriaRole.Status).Filter(new() { HasText = "Your account is ready" })).ToBeVisibleAsync();
        Assert.Equal("", new Uri(page.Url).Fragment);

        await page.GotoAsync(Authorize(issuer, clientId));
        await page.GetByLabel("Email", new() { Exact = true }).FillAsync("local-invitee@example.test");
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Review access" })).ToBeFocusedAsync();
        await page.RunAndWaitForResponseAsync(async () =>
            await page.GetByRole(AriaRole.Button, new() { Name = "Allow", Exact = true }).ClickAsync(),
            result => result.Url.Contains("/consent", StringComparison.Ordinal) && result.Status == 200);
        await page.GotoAsync(issuer.BaseUri + "account");
        await page.GetByRole(AriaRole.Button, new() { Name = "Revoke U1 synthetic client" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Status).Filter(new() { HasText = "Application access revoked" })).ToBeVisibleAsync();
        await Expect(page.GetByText("Revoked", new() { Exact = true })).ToBeVisibleAsync();
        await using var other = issuer.TenantDatabase(issuer.OtherTenantId);
        Assert.False(await other.Users.AnyAsync(user => user.UserId == invite.UserId));
    }

    [Fact]
    public async Task FederatedInvitationAuthenticatesAtTheApprovedPrivateProviderAndKeepsTheAccountCredentialless()
    {
        await using var issuer = new LocalIssuer();
        const string email = "federated-invitee@example.test";
        await using var provider = new FixtureOidcProvider(new Uri(issuer.BaseUri + $"api/u2/federation/{issuer.TenantId:D}/callback"), email);
        await provider.StartAsync();
        var settings = Settings();
        foreach (var (key, value) in provider.Configuration(issuer.TenantId)) settings[key] = value;
        await issuer.StartAsync(configuration: settings);
        await using (var database = issuer.TenantDatabase())
        {
            database.IdentityProviders.Add(new(issuer.TenantId, provider.ProviderId, provider.Issuer, FixtureOidcProvider.ClientId,
                null, """{"email":"email","verified":"email_verified"}""", IdentityProviderStatus.Enabled, 1));
            await database.SaveChangesAsync();
        }

        var invite = await SeedInvitationAsync(issuer, email);
        await using var browser = await JourneyBrowser.StartAsync();
        await provider.RouteBrowserAsync(browser.Context);
        var page = await browser.Context.NewPageAsync();
        string? browserNetworkFailure = null;
        page.RequestFailed += (_, request) =>
        {
            if (request.Url.StartsWith(provider.Issuer, StringComparison.Ordinal))
            {
                browserNetworkFailure = request.Failure;
            }
        };
        await page.GotoAsync(Link(issuer, "/account/invite", AccountMessageKind.Invitation, invite));
        var begin = await page.RunAndWaitForResponseAsync(() => page.GetByTestId("invite-federated-provider").GetByRole(AriaRole.Button).ClickAsync(),
            response => response.Url == issuer.BaseUri + "api/u2/federation/invite");
        Assert.True(begin.Ok, issuer.Diagnostics);
        var providerHeading = page.GetByRole(AriaRole.Heading, new() { Name = "Fixture organization sign-in" });
        try
        {
            await Expect(providerHeading).ToBeVisibleAsync(new() { Timeout = 15000 });
        }
        catch (PlaywrightException error)
        {
            throw new InvalidOperationException($"Browser could not reach the controlled OIDC page ({browserNetworkFailure ?? "no network failure reported"}).",
                error);
        }
        Assert.Equal(provider.Issuer, new Uri(page.Url).GetLeftPart(UriPartial.Authority) + "/");
        await page.GetByLabel("Organization password").FillAsync(provider.Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Continue at provider" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Status).Filter(new() { HasText = "Your account is ready" })).ToBeVisibleAsync();

        await using var verification = issuer.TenantDatabase();
        var user = await verification.Users.SingleAsync(value => value.UserId == invite.UserId);
        Assert.Equal(UserStatus.Active, user.Status);
        Assert.Null(user.CredentialReference);
        var login = await verification.UserLogins.SingleAsync(value => value.UserId == invite.UserId);
        Assert.Equal(provider.Issuer, login.ValidatedIssuer);
        Assert.Equal(provider.ProviderId, login.ProviderId);
    }

    [Fact]
    public async Task BothEmailLinksAreRequiredAndExpiredLinksKeepTheNeutralView()
    {
        await using var issuer = new LocalIssuer();
        await using var sink = new FixtureMessageSink();
        await sink.StartAsync();
        var configuration = Settings();
        sink.Configure(configuration);
        await issuer.StartAsync(configuration: configuration);
        await using var database = issuer.TenantDatabase();
        var user = await database.Users.AsNoTracking().SingleAsync();
        const string newEmail = "verified-new@example.test";

        await using var browser = await JourneyBrowser.StartAsync();
        var page = await browser.Context.NewPageAsync();
        await SignInAdministratorAsync(page, issuer);
        await page.GotoAsync(issuer.BaseUri + "account");
        await page.GetByLabel("New email", new() { Exact = true }).FillAsync(newEmail);
        await page.GetByRole(AriaRole.Button, new() { Name = "Request email change" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Status).Filter(new() { HasText = "Check both email addresses" })).ToBeVisibleAsync();
        var deliveries = sink.Delivered;
        Assert.Equal(2, deliveries.Select(message => message.Id).Distinct().Count());
        var oldLink = Assert.Single(deliveries, message => message.Recipient == user.Email).Link;
        var newLink = Assert.Single(deliveries, message => message.Recipient == newEmail).Link;
        Assert.Equal("", new Uri(oldLink).Query);
        Assert.Equal("", new Uri(newLink).Query);

        await page.GotoAsync(oldLink);
        await page.GetByRole(AriaRole.Button, new() { Name = "Confirm email address" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Status).Filter(new() { HasText = "Address confirmed" })).ToBeFocusedAsync();
        Assert.Equal(user.Email, (await database.Users.AsNoTracking().SingleAsync()).Email);

        await page.GotoAsync(newLink);
        await page.GetByRole(AriaRole.Button, new() { Name = "Confirm email address" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Status).Filter(new() { HasText = "Address confirmed" })).ToBeVisibleAsync();
        Assert.Equal(newEmail, (await database.Users.AsNoTracking().SingleAsync()).Email);

        await page.GotoAsync(newLink);
        await page.GetByRole(AriaRole.Button, new() { Name = "Confirm email address" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "account action is unavailable" }).First).ToBeVisibleAsync();
    }

    [Fact]
    public async Task ChromiumVirtualAuthenticatorEnrollsAndUsesAPasskeyForSignIn()
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync(configuration: Settings());
        const string clientId = "u2-passkey-journey";
        using var admin = new IssuerHttp(issuer.BaseUri);
        await admin.RegisterAsync(issuer, clientId);
        await using var browser = await JourneyBrowser.StartAsync();
        var page = await browser.Context.NewPageAsync();
        var cdp = await browser.Context.NewCDPSessionAsync(page);
        await cdp.SendAsync("WebAuthn.enable");
        await cdp.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new { protocol = "ctap2", transport = "internal", hasResidentKey = true, hasUserVerification = true,
                isUserVerified = true, automaticPresenceSimulation = true },
        });
        await SignInAdministratorAsync(page, issuer);
        await page.GotoAsync(issuer.BaseUri + "account");
        await page.GetByRole(AriaRole.Button, new() { Name = "Add passkey" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Status).Filter(new() { HasText = "Passkey added" })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign out" }).ClickAsync();
        await Expect(page.GetByText("Sign in from your application to manage your account.")).ToBeVisibleAsync();

        await page.GotoAsync(Authorize(issuer, clientId));
        await page.GetByRole(AriaRole.Button, new() { Name = "Use a passkey" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Review access" })).ToBeVisibleAsync();
    }

    private static async Task<AccountActionProof> SeedInvitationAsync(LocalIssuer issuer, string email)
    {
        var user = new TenantUser(issuer.TenantId, Guid.NewGuid(), email, email.ToUpperInvariant(), UserStatus.Invited,
            AccountKind.Human, null);
        var action = new AccountActionProof(issuer.TenantId, user.UserId, Guid.NewGuid(), Password());
        var verifier = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{AccountActivation.InvitationPurpose}\n{action.Proof}")));
        await using var database = issuer.TenantDatabase();
        database.Users.Add(user);
        database.Invitations.Add(new(issuer.TenantId, action.OperationId, email, user.UserId, DateTimeOffset.UtcNow.AddMinutes(10), verifier));
        await database.SaveChangesAsync();
        return action;
    }

    private static async Task SignInAdministratorAsync(IPage page, LocalIssuer issuer)
    {
        await page.GotoAsync(issuer.BaseUri + "admin/clients");
        await page.GetByLabel("Organization code").FillAsync(issuer.Organization);
        await page.GetByLabel("Email", new() { Exact = true }).FillAsync(issuer.Email);
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(issuer.Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Register a client" })).ToBeVisibleAsync();
    }

    private static string Authorize(LocalIssuer issuer, string clientId) => QueryHelpers.AddQueryString(issuer.BaseUri + "connect/authorize",
        new Dictionary<string, string?> { ["client_id"] = clientId, ["redirect_uri"] = issuer.Callback,
            ["response_type"] = "code", ["scope"] = "openid " + issuer.Scope, ["code_challenge_method"] = "S256",
            ["code_challenge"] = AccountFederation.CodeChallenge(Password()), ["tenant_hint"] = issuer.Organization });

    private static string Link(LocalIssuer issuer, string path, AccountMessageKind kind, AccountActionProof action) =>
        issuer.BaseUri.TrimEnd('/') + path + "#" + Uri.EscapeDataString(JsonSerializer.Serialize(new { Kind = kind, Action = action }));

    private static string Password() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static Dictionary<string, string> Settings() => new()
    {
        ["IdentityServer__Accounts__EnableCredentialWrites"] = "true",
        ["IdentityServer__Accounts__CredentialVersionReadersReady"] = "true",
        ["IdentityServer__Accounts__BreachedPasswordDigests__0"] = Convert.ToHexString(SHA256.HashData("fixture leaked password"u8)),
    };

    private sealed class JourneyBrowser(IPlaywright playwright, IBrowser browser, IBrowserContext context) : IAsyncDisposable
    {
        public IBrowserContext Context { get; } = context;

        public static async Task<JourneyBrowser> StartAsync()
        {
            var playwright = await Playwright.CreateAsync();
            try
            {
                var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true, Args = ["--no-proxy-server"] });
                return new(playwright, browser, await browser.NewContextAsync());
            }
            catch
            {
                playwright.Dispose();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await browser.DisposeAsync();
            playwright.Dispose();
        }
    }
}
