using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Tenants;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Host.U4;

[ApiController]
[Route("api/u4/employee/tenants")]
public sealed class EmployeeTenantController(
    ISharedAuthorizationState sessions, TimeProvider clock, IConfiguration configuration,
    IAntiforgery antiforgery, IServiceScopeFactory scopeFactory) : ControllerBase
{
    [HttpGet("session")]
    public async Task<IResult> SessionAsync()
    {
        if (await PlatformAdministratorAsync() is not { } actor)
        {
            return Results.StatusCode(403);
        }

        var mayManageEmployees = await HttpContext.RequestServices.GetRequiredService<TenantDbContext>().AdminRoleGrants
            .AsNoTracking().AnyAsync(role => role.PrincipalId == actor.EmployeeId &&
                role.Role == AdminRoleGrant.PlatformSuperAdmin, HttpContext.RequestAborted);
        return Results.Ok(new { csrfToken = antiforgery.GetAndStoreTokens(HttpContext).RequestToken, mayManageEmployees });
    }

    [HttpPut("/api/u4/employee/members/{employeeId:guid}/platform-administrator")]
    public async Task<IResult> SetPlatformAdministratorAsync(Guid employeeId, [FromBody] RoleInput input)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await PlatformAdministratorAsync() is not { } actor ||
            HttpContext.RequestServices.GetRequiredService<TenantBinding>().TenantId is not { } tenant)
        {
            return Results.StatusCode(403);
        }

        var roles = HttpContext.RequestServices.GetRequiredService<PlatformEmployeeRoles>();
        return await roles.SetAdministratorAsync(tenant, actor, employeeId, input.OperationId, input.Enabled,
            HttpContext.RequestAborted) ? Results.NoContent() : Results.StatusCode(403);
    }

    [HttpPut("{tenantId:guid}/members/{memberId:guid}/tenant-administrator")]
    public async Task<IResult> SetTenantAdministratorAsync(Guid tenantId, Guid memberId, [FromBody] TenantRoleInput input)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await PlatformAdministratorAsync() is not { } actor)
        {
            return Results.StatusCode(403);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (await services.GetRequiredService<TenantRoute>().BindActiveAsync(tenantId, HttpContext.RequestAborted) is null)
        {
            return Results.NotFound();
        }

        return await services.GetRequiredService<TenantAdministratorRoles>().AssignAsync(tenantId, memberId,
            input.OperationId, actor, true, input.Permissions, HttpContext.RequestAborted)
            ? Results.NoContent() : Results.Conflict(new { code = "tenant_administrator_not_changed" });
    }

    [HttpPost]
    public async Task<IResult> ProvisionAsync([FromBody] ProvisionInput input)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await PlatformAdministratorAsync() is not { } actor)
        {
            return Results.StatusCode(403);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<TenantProvisioningStore>();
        var tenant = await store.ProvisionPooledAsync(input.OperationId, input.Slug, input.DisplayName,
            input.InitialAdministratorEmail, actor, HttpContext.RequestAborted);
        return tenant is null
            ? Results.Conflict(new { code = "provisioning_not_completed" })
            : Results.Ok(new { tenant.TenantId, tenant.Slug, tenant.DisplayName });
    }

    [HttpPost("{tenantId:guid}/moves")]
    public async Task<IResult> ApproveMoveAsync(Guid tenantId, [FromBody] MoveApprovalInput input)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await PlatformAdministratorAsync() is null)
        {
            return Results.StatusCode(403);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<TenantMoveStore>();
        var move = await store.ApproveAsync(tenantId, input.OperationId, input.TargetRoute, input.StartsAt,
            input.EndsAt, HttpContext.RequestAborted);
        return move is null
            ? Results.Conflict(new { code = "move_not_approved" })
            : Results.Ok(new { move.OperationId, move.TenantId, move.Phase });
    }

    [HttpGet("{tenantId:guid}/moves/{operationId:guid}")]
    public async Task<IResult> ReadMoveAsync(Guid tenantId, Guid operationId)
    {
        if (await PlatformAdministratorAsync() is null)
        {
            return Results.StatusCode(403);
        }

        var catalog = HttpContext.RequestServices.GetRequiredService<CatalogDbContext>();
        var move = await (from operation in catalog.LifecycleOperations.AsNoTracking()
            join tenant in catalog.Tenants.AsNoTracking() on operation.TenantId equals tenant.TenantId
            where operation.TenantId == tenantId && operation.OperationId == operationId && operation.Kind == TenantOperationKind.Move
            select new { tenant.DisplayName, tenant.Status, operation.Phase, operation.WindowStartsAt, operation.WindowEndsAt })
            .SingleOrDefaultAsync(HttpContext.RequestAborted);
        return move is null ? Results.NotFound() : Results.Ok(new
        {
            move.DisplayName, tenantStatus = move.Status.ToString(), phase = move.Phase.ToString(),
            move.WindowStartsAt, move.WindowEndsAt,
        });
    }

    [HttpPut("{tenantId:guid}/suspension")]
    public async Task<IResult> SetSuspensionAsync(Guid tenantId, [FromBody] SuspensionInput input)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await PlatformAdministratorAsync() is not { } actor ||
            Guid.TryParse(configuration["IdentityServer:ProductTenantId"], out var productTenant) && tenantId == productTenant)
        {
            return Results.StatusCode(403);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<TenantMoveStore>();
        return await store.SetSuspensionAsync(tenantId, input.OperationId, input.Suspended, actor, HttpContext.RequestAborted)
            ? Results.NoContent() : Results.Conflict(new { code = "tenant_status_not_changed" });
    }

    [HttpPost("{tenantId:guid}/moves/{operationId:guid}/execute")]
    public async Task<IResult> ExecuteMoveAsync(Guid tenantId, Guid operationId)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await PlatformAdministratorAsync() is not { } actor ||
            Guid.TryParse(configuration["IdentityServer:ProductTenantId"], out var productTenant) && tenantId == productTenant)
        {
            return Results.StatusCode(403);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<TenantMoveStore>();
        var cancellationToken = HttpContext.RequestAborted;
        if (await store.CloseAndDrainAsync(tenantId, operationId, cancellationToken) is null)
        {
            return Results.Conflict(new { code = "tenant_not_drained" });
        }

        return await store.CopyAndCutOverAsync(tenantId, operationId, actor, cancellationToken)
            ? Results.Ok(new { operationId })
            : Results.Conflict(new { code = "cutover_not_completed" });
    }

    [HttpPost("{tenantId:guid}/moves/{operationId:guid}/abort")]
    public async Task<IResult> AbortMoveAsync(Guid tenantId, Guid operationId)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await PlatformAdministratorAsync() is not { } actor)
        {
            return Results.StatusCode(403);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<TenantMoveStore>();
        return await store.AbortBeforeCutOverAsync(tenantId, operationId, actor, HttpContext.RequestAborted)
            ? Results.Ok(new { operationId })
            : Results.Conflict(new { code = "move_not_aborted" });
    }

    private async Task<AdministrativeActor?> PlatformAdministratorAsync()
    {
        var cancellationToken = HttpContext.RequestAborted;
        if (!Guid.TryParseExact(configuration["IdentityServer:ProductTenantId"], "D", out var productTenant) ||
            await BrowserResponses.SignedInSessionAsync(HttpContext, sessions, clock) is not { } session ||
            session.TenantId != productTenant ||
            await HttpContext.RequestServices.GetRequiredService<TenantRoute>()
                .BindActiveAsync(productTenant, cancellationToken) is null)
        {
            return null;
        }

        var services = HttpContext.RequestServices;
        if (!await services.GetRequiredService<AccountSessions>().IsSensitiveAccessAsync(session, cancellationToken))
        {
            return null;
        }

        var database = services.GetRequiredService<TenantDbContext>();
        var roles = await database.AdminRoleGrants.AsNoTracking().Where(grant => grant.TenantScope == productTenant &&
            grant.PrincipalId == session.UserId).Select(grant => grant.Role).ToListAsync(cancellationToken);
        return PlatformRoles.CanManageTenants(roles) ? new AdministrativeActor(session.UserId, BrowserResponses.TraceId()) : null;
    }

    public sealed record ProvisionInput(Guid OperationId, string Slug, string DisplayName, string InitialAdministratorEmail);
    public sealed record MoveApprovalInput(Guid OperationId, string TargetRoute, DateTimeOffset StartsAt, DateTimeOffset EndsAt);
    public sealed record RoleInput(Guid OperationId, bool Enabled);
    public sealed record TenantRoleInput(Guid OperationId, string[] Permissions);
    public sealed record SuspensionInput(Guid OperationId, bool Suspended);
}
