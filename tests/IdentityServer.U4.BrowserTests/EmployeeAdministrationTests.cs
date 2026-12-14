using IdentityServer.U1.Fixtures;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Identity;
using IdentityServer.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace IdentityServer.U4.BrowserTests;

public sealed class EmployeeAdministrationTests
{
    [Fact]
    public async Task TenantAdministratorCanSaveAnApprovedProviderAndCannotChangeItToAnUnapprovedIssuer()
    {
        await using var issuer = new LocalIssuer();
        var provider = Guid.NewGuid();
        const string authority = "https://federation.example.test";
        var approved = $"IdentityServer__Accounts__ApprovedProviders__{issuer.TenantId:D}__{provider:D}__";
        await issuer.StartAsync(configuration: new Dictionary<string, string>
        {
            ["IdentityServer__Accounts__EnableCredentialWrites"] = "true",
            ["IdentityServer__Accounts__CredentialVersionReadersReady"] = "true",
            ["IdentityServer__Accounts__BreachedPasswordDigests__0"] = new string('0', 64),
            [approved + "Issuer"] = authority,
            [approved + "Destinations__0"] = authority + "/.well-known/openid-configuration",
        });
        await using (var database = issuer.TenantDatabase())
        {
            var role = await database.AdminRoleGrants.SingleAsync();
            database.Entry(role).Property(row => row.Permissions).CurrentValue =
                [AdminRoleGrant.RegisterClient, AdminRoleGrant.ManageProviders];
            await database.SaveChangesAsync();
        }

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await browser.NewPageAsync();
        await SignInAsync(page, issuer);
        await page.GotoAsync(issuer.BaseUri + "admin/tenant");
        await Expect(page.GetByTestId("tenant-admin-status")).ToHaveTextAsync("Tenant administration is ready.");
        await page.GetByTestId("provider-id").FillAsync(provider.ToString("D"));
        await page.GetByTestId("provider-authority").FillAsync(authority);
        await page.GetByTestId("provider-client").FillAsync("test-federation-client");
        await page.GetByTestId("provider-enabled").CheckAsync();
        await page.GetByTestId("provider-submit").ClickAsync();
        await Expect(page.GetByTestId("tenant-admin-status")).ToHaveTextAsync("Provider configuration saved.");

        await page.GetByTestId("provider-authority").FillAsync("https://different.example.test");
        await page.GetByTestId("provider-version").FillAsync("1");
        await page.GetByTestId("provider-submit").ClickAsync();
        await Expect(page.GetByTestId("tenant-admin-status")).ToContainTextAsync("The operation was denied");
        await using var persistence = issuer.TenantDatabase();
        var saved = await persistence.IdentityProviders.SingleAsync(row => row.ProviderId == provider);
        Assert.Equal(authority, saved.Authority);
        Assert.Equal(1, saved.Revision);
        Assert.Equal(IdentityProviderStatus.Enabled, saved.Status);
    }

    [Fact]
    public async Task ReadOnlyTenantSupportCanFindAnAccountWithoutMutationControls()
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await browser.NewPageAsync();
        await SignInAsync(page, issuer);

        Guid user;
        await using (var database = issuer.TenantDatabase())
        {
            user = await database.Users.Select(row => row.UserId).SingleAsync();
            var role = await database.AdminRoleGrants.SingleAsync(row => row.PrincipalId == user);
            database.Entry(role).Property(row => row.Permissions).CurrentValue =
                [AdminRoleGrant.RegisterClient, AdminRoleGrant.DelegateTenantRoles];
            await database.SaveChangesAsync();
        }

        await page.GotoAsync(issuer.BaseUri + "admin/tenant");
        await page.GetByTestId("tenant-delegate-user").FillAsync(user.ToString("D"));
        await page.GetByTestId("tenant-delegate-submit").PressAsync("Enter");
        await Expect(page.GetByTestId("tenant-admin-status")).ToHaveTextAsync("Select at least one permission.");
        await Expect(page.GetByRole(AriaRole.Checkbox, new() { Name = "Manage client registrations" })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Checkbox, new() { Name = "Manage accounts" })).ToHaveCountAsync(0);

        await using (var database = issuer.TenantDatabase())
        {
            await database.AdminRoleGrants.Where(row => row.PrincipalId == user).ExecuteDeleteAsync();
            database.AdminRoleGrants.Add(new(Guid.NewGuid(), user, issuer.TenantId, AdminRoleGrant.ReadOnlySupport, []));
            await database.SaveChangesAsync();
        }

        await page.GotoAsync(issuer.BaseUri + "admin/tenant");
        await page.GetByTestId("account-lookup-id").FillAsync(user.ToString("D"));
        await page.GetByTestId("account-lookup-submit").ClickAsync();
        await Expect(page.GetByTestId("account-lookup-result")).ToContainTextAsync(issuer.Email.ToUpperInvariant());
        await Expect(page.GetByTestId("tenant-invite-submit")).ToHaveCountAsync(0);
        await Expect(page.GetByTestId("provider-submit")).ToHaveCountAsync(0);
        await Expect(page.GetByTestId("tenant-delegate-submit")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task UnsignedBrowserShowsStatusWithoutAdministrativeActions()
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await browser.NewPageAsync();
        await page.GotoAsync(issuer.BaseUri + "employee/tenants");

        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Employee tenant administration" })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Status)).ToHaveTextAsync("A verified platform administrator session is required.");
        await Expect(page.GetByTestId("provision-submit")).ToHaveCountAsync(0);
        await Expect(page.GetByTestId("schedule-submit")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task EmployeeCanReadAnApprovedMaintenanceWindowFromThePortal()
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync(configuration: new Dictionary<string, string>
        {
            ["IdentityServer__ProductTenantId"] = issuer.TenantId.ToString("D"),
        });
        await using (var database = issuer.TenantDatabase())
        {
            var employee = await database.Users.SingleAsync();
            database.AdminRoleGrants.Add(new(Guid.NewGuid(), employee.UserId, issuer.TenantId, AdminRoleGrant.PlatformAdmin, []));
            await database.SaveChangesAsync();
        }

        var operation = Guid.NewGuid();
        var starts = DateTimeOffset.UtcNow.AddDays(2);
        await using (var catalog = issuer.CatalogDatabase())
        {
            catalog.LifecycleOperations.Add(new()
            {
                OperationId = operation, TenantId = issuer.OtherTenantId, Kind = TenantOperationKind.Move,
                Phase = TenantOperationPhase.Approved, WindowStartsAt = starts, WindowEndsAt = starts.AddHours(1),
                TargetRoute = "dedicated-fixture",
            });
            await catalog.SaveChangesAsync();
        }

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await browser.NewPageAsync();
        await SignInAsync(page, issuer);
        await page.GotoAsync(issuer.BaseUri + "employee/tenants");
        await page.GetByTestId("operate-tenant").FillAsync(issuer.OtherTenantId.ToString("D"));
        await page.GetByTestId("operate-id").FillAsync(operation.ToString("D"));
        await page.GetByTestId("operate-submit").PressAsync("Enter");
        await Expect(page.GetByTestId("maintenance-details")).ToContainTextAsync("Approved");
        await Expect(page.GetByTestId("maintenance-details")).ToContainTextAsync("Active");
        await Expect(page.GetByTestId("maintenance-details").Locator("time")).ToHaveCountAsync(2);
    }

    private static async Task SignInAsync(IPage page, LocalIssuer issuer)
    {
        await page.GotoAsync(issuer.BaseUri + "admin/clients");
        await page.GetByLabel("Organization code").FillAsync(issuer.Organization);
        await page.GetByLabel("Email").FillAsync(issuer.Email);
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(issuer.Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Register a client" })).ToBeVisibleAsync();
    }
}
