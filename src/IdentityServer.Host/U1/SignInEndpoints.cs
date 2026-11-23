using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Authorization;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.WebUtilities;

namespace IdentityServer.Host.U1;

internal static class SignInEndpoints
{
    public static void MapSignInEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/u1/signin");
        group.MapGet("/{flowId:guid}", LoadAsync);
        group.MapPost("/{flowId:guid}/discover", DiscoverAsync);
        group.MapPost("/{flowId:guid}/credentials", CheckCredentialsAsync);
        group.MapPost("/{flowId:guid}/consent", ConsentAsync);
    }

    private static async Task<IResult> LoadAsync(
        HttpContext context, Guid flowId, IAntiforgery antiforgery,
        ISharedAuthorizationState state, BrowserFlowProtection protection, ITenantCatalog catalog)
    {
        if (await RequestAsync(context, flowId, state, protection) is not { } request)
        {
            return Expired();
        }

        var csrfToken = antiforgery.GetAndStoreTokens(context).RequestToken;
        var tenant = request.TenantId is { } tenantId
            ? await catalog.FindByIdAsync(tenantId, context.RequestAborted)
            : null;
        return Results.Ok(new { organization = tenant?.DisplayName, stage = tenant is null ? "discover" : "credentials", csrfToken });
    }

    private static async Task<IResult> DiscoverAsync(
        HttpContext context, Guid flowId, DiscoverInput input, IAntiforgery antiforgery,
        ISharedAuthorizationState state, BrowserFlowProtection protection, TenantDiscovery discovery, TenantRoute route)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(context, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await RequestAsync(context, flowId, state, protection) is not { } original)
        {
            return Expired();
        }

        if (input.UseOrganizationCode && string.IsNullOrWhiteSpace(input.OrganizationCode))
        {
            return Results.Ok(new { stage = "organization" });
        }

        var tenant = input.UseOrganizationCode
            ? await discovery.FindActiveSlugAsync(input.OrganizationCode!, context.RequestAborted)
            : await discovery.ResolveAsync(null, input.Email, null, context.RequestAborted);
        if (tenant is null || await route.BindActiveAsync(tenant.TenantId, context.RequestAborted) is null)
        {
            return Results.Ok(new { stage = "organization" });
        }

        var request = original with { TenantId = null, ApplicationId = null, UserId = null, SessionId = null };
        var client = await context.RequestServices.GetRequiredService<BrowserAuthorization>()
            .MatchClientAsync(tenant.TenantId, request, context.RequestAborted);
        if (client is null)
        {
            return Results.BadRequest(new { error = "unavailable_for_organization", message = "Sign-in is unavailable for this organization." });
        }

        request = request with { TenantId = tenant.TenantId, ApplicationId = client.ApplicationId };
        if (!await state.ReplaceRequestAsync(original, request))
        {
            return Expired();
        }

        return Results.Ok(new { stage = "credentials", organization = tenant.DisplayName });
    }

    private static async Task<IResult> CheckCredentialsAsync(
        HttpContext context, Guid flowId, CredentialsInput input, IAntiforgery antiforgery, ISharedAuthorizationState state,
        BrowserFlowProtection protection, TenantRoute route, IssuerSettings settings, TimeProvider clock)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(context, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await RequestAsync(context, flowId, state, protection) is not { TenantId: { } tenantId } request ||
            await route.BindActiveAsync(tenantId, context.RequestAborted) is null)
        {
            return Expired();
        }

        var client = await context.RequestServices.GetRequiredService<BrowserAuthorization>()
            .MatchClientAsync(tenantId, request, context.RequestAborted);
        if (client is null || request.ApplicationId != client.ApplicationId)
        {
            return BrowserResponses.SignInDenied();
        }

        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!await state.AllowAttemptAsync("login", tenantId, address, 12, TimeSpan.FromMinutes(1)))
        {
            await BrowserResponses.AuditAuthenticationAsync(context, tenantId, null, AuditOutcome.Denied, AuditReason.Throttled);
            return Results.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        var credentials = context.RequestServices.GetRequiredService<LocalCredentials>();
        var result = await credentials.CheckAsync(tenantId, input.Email, input.Password, context.RequestAborted);
        if (!await BrowserResponses.AuditAuthenticationAsync(context, tenantId, result.KnownActor,
            result.Authenticated ? AuditOutcome.Succeeded : AuditOutcome.Denied,
            result.Authenticated ? null : AuditReason.InvalidCredentials))
        {
            return BrowserResponses.Unavailable();
        }

        if (!result.Authenticated || result.KnownActor is not { } actor)
        {
            return BrowserResponses.SignInDenied();
        }

        var session = BrowserResponses.NewSession(tenantId, actor, clock);
        await state.StoreSessionAsync(session);
        var authenticated = request with { UserId = actor, SessionId = session.SessionId };
        if (!await state.ReplaceRequestAsync(request, authenticated))
        {
            return Expired();
        }

        await BrowserResponses.RememberSessionAsync(context, session);
        return client.FirstParty && settings.AllowsConsentExemption(tenantId, client.ClientId)
            ? Continue(flowId, session.SessionId, protection)
            : Results.Ok(new { stage = "consent", client = client.DisplayName ?? client.ClientId, scopes = request.Scopes });
    }

    private static async Task<IResult> ConsentAsync(
        HttpContext context, Guid flowId, ConsentInput input, IAntiforgery antiforgery,
        ISharedAuthorizationState state, BrowserFlowProtection protection, TimeProvider clock, TenantRoute route)
    {
        if (!await BrowserResponses.HasAntiforgeryAsync(context, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        if (await RequestAsync(context, flowId, state, protection) is not { } request ||
            await BrowserResponses.SignedInSessionAsync(context, state, clock) is not { } session ||
            !BrowserAuthorization.IsBoundToSession(request, session, clock.GetUtcNow()) ||
            await route.BindActiveAsync(session.TenantId, context.RequestAborted) is null)
        {
            return Expired();
        }

        var client = await context.RequestServices.GetRequiredService<BrowserAuthorization>()
            .MatchClientAsync(session.TenantId, request, context.RequestAborted);
        if (client is null || request.ApplicationId != client.ApplicationId)
        {
            return Expired();
        }

        if (input.Approved)
        {
            return Continue(flowId, session.SessionId, protection);
        }

        if (!await state.ReplaceRequestAsync(request, request with { Status = BrowserRequestStatus.Denied }))
        {
            return Expired();
        }

        var parameters = new Dictionary<string, string?> { ["error"] = "access_denied" };
        if (request.State is not null)
        {
            parameters["state"] = request.State;
        }

        return Results.Ok(new { stage = "redirect", next = QueryHelpers.AddQueryString(request.RedirectUri, parameters) });
    }

    private static async Task<BrowserAuthorizationRequest?> RequestAsync(
        HttpContext context, Guid flowId, ISharedAuthorizationState state, BrowserFlowProtection protection)
    {
        if (!protection.IsCorrelated(context, flowId))
        {
            return null;
        }

        var request = await state.GetRequestAsync(flowId);
        return request?.Status == BrowserRequestStatus.Pending ? request : null;
    }

    private static IResult Continue(Guid flowId, Guid sessionId, BrowserFlowProtection protection) =>
        Results.Ok(new { stage = "redirect", next = QueryHelpers.AddQueryString("/connect/authorize",
            new Dictionary<string, string?> { ["flow"] = flowId.ToString("N"), ["proof"] = protection.AuthorizeContinuation(flowId, sessionId) }) });

    private static IResult Expired() =>
        Results.BadRequest(new { error = "expired", message = "Restart sign-in from the application to continue." });

    internal sealed record DiscoverInput(string? Email, string? OrganizationCode, bool UseOrganizationCode);
    internal sealed record CredentialsInput(string? Email, string? Password);
    internal sealed record ConsentInput(bool Approved);
}
