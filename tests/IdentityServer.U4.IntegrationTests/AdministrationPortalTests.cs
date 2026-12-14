using System.Net;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.U1.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.U4.IntegrationTests;

public sealed class AdministrationPortalTests
{
    [Fact]
    public async Task EmployeePrivilegesAreSeparateFromTenantManagementAndRequireAntiforgery()
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync(configuration: new Dictionary<string, string>
        {
            ["IdentityServer__ProductTenantId"] = issuer.TenantId.ToString("D"),
        });
        using var browser = new IssuerHttp(issuer.BaseUri);
        const string admin = "/api/u1/admin/session";
        const string employee = "/api/u4/employee/tenants/session";
        using var signIn = await browser.PostAsync(admin, new
        {
            organization = issuer.Organization, email = issuer.Email, password = issuer.Password,
        }, await browser.GetTokenAsync(admin));
        signIn.EnsureSuccessStatusCode();
        using var tenantOnly = await browser.GetAsync(employee);
        Assert.Equal(HttpStatusCode.Forbidden, tenantOnly.StatusCode);

        Guid member;
        await using (var database = issuer.TenantDatabase())
        {
            member = await database.Users.Select(row => row.UserId).SingleAsync();
            database.AdminRoleGrants.Add(new(Guid.NewGuid(), member, issuer.TenantId, AdminRoleGrant.PlatformAdmin, []));
            await database.SaveChangesAsync();
        }

        var csrf = await browser.GetTokenAsync(employee);
        using var noCsrf = await SendPutAsync(browser, issuer.OtherTenantId, null, true);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var suspended = await SendPutAsync(browser, issuer.OtherTenantId, csrf, true);
        Assert.Equal(HttpStatusCode.NoContent, suspended.StatusCode);
        using var reactivated = await SendPutAsync(browser, issuer.OtherTenantId, csrf, false);
        Assert.Equal(HttpStatusCode.NoContent, reactivated.StatusCode);
        using var productDenied = await SendPutAsync(browser, issuer.TenantId, csrf, true);
        Assert.Equal(HttpStatusCode.Forbidden, productDenied.StatusCode);
        using var wrongSurface = await browser.PostAsync($"/api/v1/tenants/{issuer.OtherTenantId:D}/suspension", new { suspended = true }, csrf);
        Assert.Equal(HttpStatusCode.NotFound, wrongSurface.StatusCode);

        static Task<HttpResponseMessage> SendPutAsync(IssuerHttp browser, Guid tenantId, string? csrfToken, bool suspended) =>
            browser.PutAsync($"/api/u4/employee/tenants/{tenantId:D}/suspension",
                new { operationId = Guid.NewGuid(), suspended }, csrfToken);
    }
}
