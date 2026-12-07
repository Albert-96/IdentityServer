using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Authorization;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace IdentityServer.Host.U2;

[ApiController]
[AccountCsrf]
[Route("api/u2/federation")]
public sealed class AccountFederationController : ControllerBase
{
    [HttpPost("signin/{flowId:guid}")]
    public async Task<IResult> BeginSignInAsync(Guid flowId, ProviderInput input)
    {
        var request = await SignInController.RequestAsync(HttpContext, flowId, Service<ISharedAuthorizationState>(),
            Service<BrowserFlowProtection>());
        return request is { TenantId: { } tenant, SessionId: null } && await BindAsync(tenant)
            ? await BeginAsync(tenant, input.ProviderId, new(FederationPurpose.BrowserSignIn, flowId))
            : SignInController.Expired();
    }

    [HttpPost("invite")]
    public async Task<IResult> BeginInviteAsync(InviteInput input) =>
        input.Action is { } proof && Service<IOptions<AccountModuleOptions>>().Value.CredentialWritesReady && await BindAsync(proof.TenantId)
            ? await BeginAsync(proof.TenantId, input.ProviderId, new(FederationPurpose.Invite, proof.OperationId, proof))
            : AccountController.NeutralAction();

    [HttpPost("link")]
    public async Task<IResult> BeginLinkAsync(ProviderInput input)
    {
        var session = await BrowserResponses.SignedInSessionAsync(HttpContext, Service<ISharedAuthorizationState>(), Service<TimeProvider>());
        if (session is null || !Service<IOptions<AccountModuleOptions>>().Value.CredentialWritesReady ||
            !await Service<AccountSessions>().IsSensitiveAccessAsync(session, HttpContext.RequestAborted))
        {
            return AccountController.NeutralAction();
        }

        return await BeginAsync(session.TenantId, input.ProviderId, new(FederationPurpose.Link, session.SessionId));
    }

    [HttpGet("{tenantId:guid}/callback")]
    public async Task<IResult> CallbackAsync(Guid tenantId, [FromQuery] string? state, [FromQuery] string? code)
    {
        if (!await BindAsync(tenantId) || !Request.Cookies.TryGetValue(CookieName(tenantId), out var correlation) ||
            correlation is not { Length: 64 })
        {
            return AccountController.NeutralAction();
        }

        Response.Cookies.Delete(CookieName(tenantId), Cookie());
        var result = await Service<AccountFederation>().CompleteAsync(tenantId, state, code, CallbackUri(tenantId), correlation,
            HttpContext.RequestAborted);
        if (result is null)
        {
            await Service<AccountAudit>().AuthenticationAsync(new(tenantId, null, Guid.NewGuid(), BrowserResponses.TraceId()),
                AuthenticationMethod.Federation, AuditOutcome.Denied, AuditReason.InvalidCredentials, HttpContext.RequestAborted);
            return AccountController.NeutralAction();
        }

        return result.Purpose switch
        {
            FederationPurpose.Invite => Results.LocalRedirect($"/account/invite?result={(result.InviteStatus == ActivationStatus.Complete ? "complete" : "unavailable")}"),
            FederationPurpose.Link => await CompleteLinkAsync(result),
            _ => await CompleteSignInAsync(result),
        };
    }

    private async Task<IResult> BeginAsync(Guid tenantId, Guid providerId, FederationStart start)
    {
        if (!await Service<ISharedAuthorizationState>().AllowAttemptAsync("federation", tenantId,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown", 12, TimeSpan.FromMinutes(1)))
        {
            return BrowserResponses.SignInDenied();
        }

        var browser = Service<AccountProofProtection>().NewProof();
        var destination = await Service<AccountFederation>().BeginAsync(tenantId, providerId, start, CallbackUri(tenantId), browser,
            HttpContext.RequestAborted);
        if (destination is null)
        {
            return AccountController.NeutralAction();
        }

        Response.Cookies.Append(CookieName(tenantId), browser, Cookie());
        return Results.Ok(new { next = destination.AbsoluteUri });
    }

    private async Task<IResult> CompleteSignInAsync(FederationResult result)
    {
        var state = Service<ISharedAuthorizationState>();
        var current = await SignInController.RequestAsync(HttpContext, result.BrowserId, state, Service<BrowserFlowProtection>());
        if (result.User is not { } member || current?.TenantId is not { } tenant || member.TenantId != tenant ||
            await Service<BrowserAuthorization>().MatchClientAsync(tenant, current, HttpContext.RequestAborted) is not { } client ||
            client.ApplicationId != current.ApplicationId || current.SessionId is not null)
        {
            return BrowserResponses.SignInDenied();
        }

        var resultState = await Service<AccountBrowserSignIn>().FinishAsync(HttpContext, current, client, member.UserId,
            member.CredentialVersion, AuthenticationAssurance.Primary, AuthenticationMethod.Federation, Guid.NewGuid());
        return resultState is IStatusCodeHttpResult { StatusCode: StatusCodes.Status200OK }
            ? Results.LocalRedirect($"/signin?flow={current.RequestId:N}") : resultState;
    }

    private async Task<IResult> CompleteLinkAsync(FederationResult result)
    {
        var session = await BrowserResponses.SignedInSessionAsync(HttpContext, Service<ISharedAuthorizationState>(), Service<TimeProvider>());
        if (session is null || session.SessionId != result.BrowserId ||
            !await Service<AccountActivation>().LinkExistingAccountAsync(session, result.Identity, Service<AccountSessions>(), HttpContext.RequestAborted))
        {
            return AccountController.NeutralAction();
        }

        return Results.LocalRedirect("/account?result=linked");
    }

    private Uri CallbackUri(Guid tenantId) => new(new Uri(Service<IssuerSettings>().Issuer), $"/api/u2/federation/{tenantId:D}/callback");
    private static string CookieName(Guid tenantId) => $"__Host-AccountFederation-{tenantId:N}";
    private static CookieOptions Cookie() => new()
    {
        Secure = true, HttpOnly = true, SameSite = SameSiteMode.Lax, Path = "/", MaxAge = TimeSpan.FromMinutes(5), IsEssential = true,
    };

    private async Task<bool> BindAsync(Guid tenant) => tenant != Guid.Empty &&
        await Service<TenantRoute>().BindActiveAsync(tenant, HttpContext.RequestAborted) is not null;
    private T Service<T>() where T : notnull => HttpContext.RequestServices.GetRequiredService<T>();
    public sealed record ProviderInput(Guid ProviderId);
    public sealed record InviteInput(Guid ProviderId, AccountActionProof? Action);
}
