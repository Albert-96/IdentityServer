using System.Diagnostics;
using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Authorization;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;

namespace IdentityServer.Host.U1;

internal static class BrowserResponses
{
    public static IResult Unavailable() =>
        Results.Json(new { error = "unavailable", message = "We couldn't complete that request. Try again shortly." },
            statusCode: StatusCodes.Status503ServiceUnavailable);

    public static IResult SignInDenied() =>
        Results.Json(new { error = "denied", message = "We couldn't sign you in with those details." },
            statusCode: StatusCodes.Status401Unauthorized);

    public static async Task<bool> HasAntiforgeryAsync(HttpContext context, IAntiforgery antiforgery)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context);
            return true;
        }
        catch (AntiforgeryValidationException)
        {
            return false;
        }
    }

    public static IResult AntiforgeryRejected() =>
        Results.BadRequest(new { error = "form_expired", message = "Refresh the page before submitting the form." });

    public static async Task<SharedSession?> SignedInSessionAsync(
        HttpContext context, ISharedAuthorizationState state, TimeProvider clock)
    {
        var authentication = await context.AuthenticateAsync(IssuerClaims.CookieScheme);
        if (authentication.Principal is null ||
            !IssuerClaims.TryReadSession(authentication.Principal, out var tenantId, out var userId, out var sessionId))
        {
            return null;
        }

        var session = await state.GetSessionAsync(tenantId, sessionId);
        if (session?.IsUsable(tenantId, userId, clock.GetUtcNow()) != true)
        {
            return null;
        }

        var services = context.RequestServices;
        if (services.GetRequiredService<TenantBinding>().TenantId is { } bound && bound != tenantId ||
            await services.GetRequiredService<TenantRoute>().BindActiveAsync(tenantId, context.RequestAborted) is null ||
            !await services.GetRequiredService<AccountSessions>().IsCurrentAsync(session, context.RequestAborted))
        {
            return null;
        }

        var idleWindow = services.GetRequiredService<AccountPolicies>().Resolve(tenantId).IdleWindow;
        return await services.GetRequiredService<IAccountSessionState>().RenewIdleAsync(session, idleWindow);
    }

    public static async Task RememberSessionAsync(HttpContext context, SharedSession session) =>
        await context.SignInAsync(IssuerClaims.CookieScheme,
            IssuerClaims.CookiePrincipal(session.TenantId, session.UserId, session.SessionId),
            new AuthenticationProperties { ExpiresUtc = session.Expiry, AllowRefresh = false, IsPersistent = false });

    public static SharedSession NewSession(Guid tenantId, Guid userId, TimeProvider clock) =>
        new(Guid.NewGuid(), tenantId, userId, SessionStatus.Active, clock.GetUtcNow().AddHours(1));

    public static async ValueTask<bool> AuditAuthenticationAsync(
        HttpContext context, Guid tenantId, Guid? actor, AuditOutcome outcome, AuditReason? reason)
    {
        var service = context.RequestServices.GetRequiredService<AuditSubmissionService>();
        var entry = new AuditEvent(Guid.NewGuid(), AuditScope.Tenant, AuditEventType.Authentication, outcome,
            context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow(), TraceId(), tenantId, actor, null,
            AuthenticationMethod.Password, reason, null, null);
        return await service.SubmitAsync(entry, context.RequestAborted) == AuditSubmission.Accepted;
    }

    public static string TraceId() => (Activity.Current?.TraceId ?? ActivityTraceId.CreateRandom()).ToString();
}
