using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Host.U4;

[ApiController]
[Route("api/u4/tenant")]
public sealed class TenantPortalController(ISharedAuthorizationState sessions, TimeProvider clock, IAntiforgery antiforgery)
    : ControllerBase
{
    [HttpGet("session")]
    public async Task<IResult> SessionAsync()
    {
        if (await BrowserResponses.SignedInSessionAsync(HttpContext, sessions, clock) is not { } session)
        {
            return Results.StatusCode(403);
        }

        var services = HttpContext.RequestServices;
        var roles = await services.GetRequiredService<TenantDbContext>().AdminRoleGrants.AsNoTracking()
            .Where(grant => grant.TenantScope == session.TenantId && grant.PrincipalId == session.UserId &&
                (grant.Role == AdminRoleGrant.TenantAdmin || grant.Role == AdminRoleGrant.ReadOnlySupport))
            .ToArrayAsync(HttpContext.RequestAborted);
        return roles.Length == 0 ? Results.StatusCode(403) : Results.Ok(new
        {
            tenantId = session.TenantId,
            csrfToken = antiforgery.GetAndStoreTokens(HttpContext).RequestToken,
            permissions = roles.Where(role => role.Role == AdminRoleGrant.TenantAdmin).SelectMany(role => role.Permissions),
            mayReadAccounts = roles.Any(role => role.Role == AdminRoleGrant.ReadOnlySupport ||
                role.Role == AdminRoleGrant.TenantAdmin && role.Permissions.Contains(AdminRoleGrant.ManageAccounts)),
        });
    }

    [HttpGet("users/{userId:guid}")]
    public async Task<IResult> ReadUserAsync(Guid userId)
    {
        if (await BrowserResponses.SignedInSessionAsync(HttpContext, sessions, clock) is not { } session)
        {
            return Results.StatusCode(403);
        }

        var database = HttpContext.RequestServices.GetRequiredService<TenantDbContext>();
        var cancellationToken = HttpContext.RequestAborted;
        var roles = await database.AdminRoleGrants.AsNoTracking().Where(grant => grant.TenantScope == session.TenantId &&
            grant.PrincipalId == session.UserId).ToArrayAsync(cancellationToken);
        var mayManage = roles.Any(grant => grant.Role == AdminRoleGrant.TenantAdmin &&
            grant.Permissions.Contains(AdminRoleGrant.ManageAccounts));
        if (!mayManage && !roles.Any(grant => grant.Role == AdminRoleGrant.ReadOnlySupport))
        {
            return Results.StatusCode(403);
        }

        var user = await database.Users.AsNoTracking().Where(value => value.TenantId == session.TenantId &&
            value.UserId == userId && value.AccountKind == AccountKind.Human)
            .Select(value => new { value.UserId, value.UserName, value.Status, value.CredentialVersion }).SingleOrDefaultAsync(cancellationToken);
        if (user is null) return Results.NotFound();
        return mayManage ? Results.Ok(user) : Results.Ok(new { user.UserId, user.UserName, user.Status });
    }

    [HttpPut("users/{userId:guid}/tenant-administrator")]
    public async Task<IResult> DelegateAsync(Guid userId, [FromBody] EmployeeTenantController.TenantRoleInput input)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await AuthorizedSessionAsync(AdminRoleGrant.DelegateTenantRoles) is not { } administrator ||
            !await HttpContext.RequestServices.GetRequiredService<AccountSessions>().IsSensitiveAccessAsync(
                administrator, HttpContext.RequestAborted))
        {
            return Results.StatusCode(403);
        }

        var actor = new AdministrativeActor(administrator.UserId, BrowserResponses.TraceId());
        return await HttpContext.RequestServices.GetRequiredService<TenantAdministratorRoles>().AssignAsync(
            administrator.TenantId, userId, input.OperationId, actor, false, input.Permissions, HttpContext.RequestAborted)
            ? Results.NoContent() : Results.StatusCode(403);
    }

    [HttpPost("invitations")]
    public async Task<IResult> InviteAsync([FromBody] InvitationInput input)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await AuthorizedSessionAsync(AdminRoleGrant.ManageAccounts) is not { } administrator)
        {
            return Results.StatusCode(403);
        }

        var administration = HttpContext.RequestServices.GetRequiredService<IAccountAdministration>();
        var result = await administration.InviteAsync(administrator, input.OperationId, input.Email,
            HttpContext.RequestAborted);
        return result.Status == ActivationStatus.Complete
            ? Results.Accepted(value: new { result.Delivery, result.AuditRecoveryId })
            : Results.Conflict(new { code = "invitation_not_completed" });
    }

    [HttpPost("users/{userId:guid}/state")]
    public async Task<IResult> ChangeUserStateAsync(Guid userId, [FromBody] UserStateInput input)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await AuthorizedSessionAsync(AdminRoleGrant.ManageAccounts) is not { } administrator)
        {
            return Results.StatusCode(403);
        }

        if (input.Command is not (AccountUserCommand.Disable or AccountUserCommand.Enable or AccountUserCommand.Unlock or
            AccountUserCommand.RequirePasswordReset or AccountUserCommand.Delete))
        {
            return Results.BadRequest(new { code = "invalid_account_operation" });
        }

        var administration = HttpContext.RequestServices.GetRequiredService<IAccountAdministration>();
        var result = await administration.ManageUserAsync(administrator,
            new(input.OperationId, userId, input.Command, ExpectedVersion: input.ExpectedVersion), HttpContext.RequestAborted);
        return result.Status switch
        {
            AccountManagementStatus.Completed => Results.Ok(new { result.AuditRecoveryId }),
            AccountManagementStatus.Pending => Results.Accepted(value: new { result.Delivery, result.AuditRecoveryId }),
            AccountManagementStatus.NotFound => Results.NotFound(),
            AccountManagementStatus.Denied => Results.StatusCode(403),
            AccountManagementStatus.VersionConflict => Results.StatusCode(412),
            AccountManagementStatus.InvalidFields => Results.BadRequest(new { code = "invalid_account_fields" }),
            _ => Results.StatusCode(503),
        };
    }

    [HttpPost("providers/{providerId:guid}")]
    public async Task<IResult> ConfigureProviderAsync(Guid providerId, [FromBody] ProviderInput input)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await AuthorizedSessionAsync(AdminRoleGrant.ManageProviders) is not { } administrator)
        {
            return Results.StatusCode(403);
        }

        if (input.SecretReference is { } reference && !ProviderSecretReference.IsApproved(
            HttpContext.RequestServices.GetRequiredService<IConfiguration>(), administrator.TenantId, providerId, reference))
        {
            return Results.BadRequest(new { code = "provider_secret_reference_denied" });
        }

        if (input.DisplayName is { } name && (string.IsNullOrWhiteSpace(name) || name.Length > 200 || name.Any(char.IsControl)))
        {
            return Results.BadRequest(new { code = "invalid_provider_fields" });
        }

        var displayName = input.DisplayName;
        if (displayName is null && input.ExpectedVersion.HasValue)
        {
            var database = HttpContext.RequestServices.GetRequiredService<TenantDbContext>();
            displayName = await database.IdentityProviders.Where(row => row.TenantId == administrator.TenantId &&
                row.ProviderId == providerId).Select(row => row.DisplayName).SingleOrDefaultAsync(HttpContext.RequestAborted);
        }
        var configuration = new TenantIdentityProvider(administrator.TenantId, providerId, input.Authority, input.ClientId,
            input.SecretReference, input.ClaimMapping, input.Enabled ? IdentityProviderStatus.Enabled : IdentityProviderStatus.Disabled,
            (input.ExpectedVersion ?? 0) + 1)
        {
            DisplayName = displayName,
        };
        var administration = HttpContext.RequestServices.GetRequiredService<IAccountAdministration>();
        var result = await administration.ConfigureProviderAsync(administrator, configuration, input.ExpectedVersion,
            HttpContext.RequestAborted);
        return result.Status switch
        {
            AccountManagementStatus.Completed => Results.Ok(new { result.ProviderId, result.Revision, result.AuditRecoveryId }),
            AccountManagementStatus.Denied => Results.StatusCode(403),
            AccountManagementStatus.VersionConflict => Results.StatusCode(412),
            AccountManagementStatus.InvalidFields => Results.BadRequest(new { code = "invalid_provider_fields" }),
            _ => Results.StatusCode(503),
        };
    }

    private async Task<SharedSession?> AuthorizedSessionAsync(string permission)
    {
        if (await BrowserResponses.SignedInSessionAsync(HttpContext, sessions, clock) is not { } session)
        {
            return null;
        }

        var database = HttpContext.RequestServices.GetRequiredService<TenantDbContext>();
        return await database.AdminRoleGrants.AsNoTracking().AnyAsync(grant => grant.TenantScope == session.TenantId &&
            grant.PrincipalId == session.UserId && grant.Role == AdminRoleGrant.TenantAdmin &&
            grant.Permissions.Contains(permission), HttpContext.RequestAborted) ? session : null;
    }

    public sealed record InvitationInput(Guid OperationId, string Email);
    public sealed record UserStateInput(Guid OperationId, AccountUserCommand Command, long? ExpectedVersion);
    public sealed record ProviderInput(string Authority, string ClientId, string? SecretReference, string ClaimMapping,
        bool Enabled, long? ExpectedVersion, string? DisplayName = null);
}
