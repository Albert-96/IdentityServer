using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Audit;
using IdentityServer.Infrastructure.Persistence;
using IdentityServer.Application.Audit;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace IdentityServer.Host.U1;

[ApiController]
[Route("api/u1/admin")]
public sealed class AdminClientController : ControllerBase
{
    [HttpGet("session")]
    public async Task<IResult> LoadAsync(
        [FromServices] IAntiforgery antiforgery,
        [FromServices] ISharedAuthorizationState state,
        [FromServices] TimeProvider clock,
        [FromServices] TenantRoute route)
    {
        var context = HttpContext;
        var csrfToken = antiforgery.GetAndStoreTokens(context).RequestToken;
        var session = await BrowserResponses.SignedInSessionAsync(context, state, clock);
        if (session is not null && await route.BindActiveAsync(session.TenantId, context.RequestAborted) is { } tenant &&
            await context.RequestServices.GetRequiredService<ITenantAccounts>()
                .HasRegistrationPermissionAsync(session.TenantId, session.UserId, context.RequestAborted))
        {
            return Results.Ok(new { organization = tenant.DisplayName, csrfToken });
        }

        return Results.Ok(new { organization = (string?)null, csrfToken });
    }

    [HttpPost("session")]
    public async Task<IResult> AuthenticateAsync(
        [FromBody] AdminLogin input,
        [FromServices] IAntiforgery antiforgery,
        [FromServices] ISharedAuthorizationState state,
        [FromServices] TimeProvider clock,
        [FromServices] TenantDiscovery discovery,
        [FromServices] TenantRoute route)
    {
        var context = HttpContext;
        if (!await BrowserResponses.HasAntiforgeryAsync(context, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!await state.AllowAttemptAsync("admin", Guid.Empty, address, 12, TimeSpan.FromMinutes(1)))
        {
            return Results.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        if (input.Organization is null ||
            await discovery.FindActiveSlugAsync(input.Organization, context.RequestAborted) is not { } tenant ||
            await route.BindActiveAsync(tenant.TenantId, context.RequestAborted) is null)
        {
            return BrowserResponses.SignInDenied();
        }

        var accounts = context.RequestServices.GetRequiredService<ITenantAccounts>();
        var credentials = context.RequestServices.GetRequiredService<LocalCredentials>();
        var result = await credentials.CheckAsync(tenant.TenantId, input.Email, input.Password, context.RequestAborted);
        var allowed = result.Authenticated && result.KnownActor.HasValue &&
            await accounts.HasRegistrationPermissionAsync(tenant.TenantId, result.KnownActor.Value, context.RequestAborted);
        if (!allowed)
        {
            await BrowserResponses.AuditAuthenticationAsync(context, tenant.TenantId, result.KnownActor,
                AuditOutcome.Denied, AuditReason.InvalidCredentials);
            return BrowserResponses.SignInDenied();
        }

        var policies = context.RequestServices.GetRequiredService<AccountPolicies>();
        if (policies.RequiredAssurance(tenant.TenantId, null) > IdentityServer.Domain.Authorization.AuthenticationAssurance.Primary)
        {
            return BrowserResponses.SignInDenied();
        }

        var session = context.RequestServices.GetRequiredService<AccountSessions>().Mint(
            new(tenant.TenantId, result.KnownActor!.Value), IdentityServer.Domain.Authorization.AuthenticationAssurance.Primary,
            result.CredentialVersion ?? 0);
        await state.StoreSessionAsync(session);
        await BrowserResponses.RememberSessionAsync(context, session);
        await BrowserResponses.AuditAuthenticationAsync(context, tenant.TenantId, result.KnownActor,
            AuditOutcome.Succeeded, null);
        return Results.Ok(new { organization = tenant.DisplayName });
    }

    [HttpPost("clients")]
    public async Task<IResult> RegisterAsync(
        [FromBody] RegisterClientInput input,
        [FromServices] IAntiforgery antiforgery,
        [FromServices] ISharedAuthorizationState state,
        [FromServices] TimeProvider clock,
        [FromServices] TenantRoute route,
        [FromServices] AuditSubmissionService audit)
    {
        var context = HttpContext;
        if (!await BrowserResponses.HasAntiforgeryAsync(context, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        var session = await BrowserResponses.SignedInSessionAsync(context, state, clock);
        if (session is null || await route.BindActiveAsync(session.TenantId, context.RequestAborted) is null)
        {
            return BrowserResponses.SignInDenied();
        }

        var outcome = await context.RequestServices.GetRequiredService<RegisterClient>()
            .ExecuteAsync(session.TenantId, session.UserId, session, input, context.RequestAborted);
        if (outcome.Client is not { } client)
        {
            return outcome.Status switch
            {
                RegistrationStatus.Forbidden => Results.StatusCode(StatusCodes.Status403Forbidden),
                RegistrationStatus.Conflict => Results.Conflict(new { error = "client_exists", message = "This client ID is already registered." }),
                _ => Results.BadRequest(new { error = "invalid_input", fields = outcome.Errors }),
            };
        }

        var entry = new AuditEvent(Guid.NewGuid(), AuditScope.Tenant, AuditEventType.ClientRegistration,
            AuditOutcome.Succeeded, clock.GetUtcNow(), BrowserResponses.TraceId(), session.TenantId, session.UserId,
            client.ApplicationId, null, null, AuditAction.Create, AuditObjectType.Client);
        var submitted = await audit.SubmitAsync(entry, context.RequestAborted);
        return Results.Json(new { clientId = client.ClientId, clientSecret = client.Secret,
                auditRecoveryId = submitted == AuditSubmission.Accepted ? (Guid?)null : entry.EventId },
            statusCode: StatusCodes.Status201Created);
    }

    public sealed record AdminLogin(string? Organization, string? Email, string? Password);
}
