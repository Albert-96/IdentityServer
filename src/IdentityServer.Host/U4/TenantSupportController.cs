using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IdentityServer.Host.U4;

[ApiController]
[Route("api/u4/support/tenants/{tenantId:guid}")]
public sealed class TenantSupportController : ControllerBase
{
    [HttpGet("availability")]
    public async Task<IResult> AvailabilityAsync(Guid tenantId)
    {
        var subject = await ReadSupportAsync(tenantId);
        return subject is null ? Results.StatusCode(403) : Results.Ok(new { available = true });
    }

    [HttpPost("invitations")]
    public async Task<IResult> InviteAsync(Guid tenantId, [FromBody] InvitationInput input)
    {
        if (await ReadSupportAsync(tenantId) is not { } support)
        {
            return Results.StatusCode(403);
        }

        var services = HttpContext.RequestServices;
        var result = await services.GetRequiredService<AccountActivation>().CreateSupportInvitationAsync(
            tenantId, input.OperationId, input.Email,
            new(support.Subject, support.Employee, BrowserResponses.TraceId(),
                services.GetRequiredService<TimeProvider>().GetUtcNow()), HttpContext.RequestAborted);
        return result.Status == ActivationStatus.Complete
            ? Results.Accepted(value: new { result.Delivery })
            : Results.Conflict(new { code = "support_invitation_not_completed" });
    }

    private async Task<(Guid Subject, Guid Employee)?> ReadSupportAsync(Guid tenantId)
    {
        var services = HttpContext.RequestServices;
        var settings = services.GetRequiredService<IssuerSettings>();
        if (await SignedAdministrativeToken.ReadAsync(HttpContext, settings.InternalTenantOperationsAudience) is not { } token)
        {
            return null;
        }

        var principal = token.Principal;
        var cancellationToken = HttpContext.RequestAborted;
        var policy = new ResourceTokenPolicy(tenantId, settings.InternalTenantOperationsAudience,
            settings.EmployeeSupportScope, OAuthSubjectKind.Support);
        if (!await services.GetRequiredService<ResourceTokenAuthorization>().AllowsAsync(principal, policy,
                "Bearer", token.Value, null, Request.Method, null, cancellationToken) ||
            !ResourceTokenAuthorization.TryReadSupportActor(principal, out var employee) ||
            !Guid.TryParse(principal.FindFirstValue("sub"), out var subject) ||
            await services.GetRequiredService<TenantRoute>().BindActiveAsync(tenantId, cancellationToken) is null)
        {
            return null;
        }

        var database = services.GetRequiredService<TenantDbContext>();
        return await database.Users.AsNoTracking().AnyAsync(user => user.TenantId == tenantId && user.UserId == subject &&
            user.AccountKind == AccountKind.PlatformSupport && user.Status == UserStatus.Active && user.CredentialReference == null,
            cancellationToken) ? (subject, employee) : null;
    }

    public sealed record InvitationInput(Guid OperationId, string Email);
}
