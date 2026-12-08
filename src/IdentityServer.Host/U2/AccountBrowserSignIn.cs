using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Authorization;
using IdentityServer.Host.U1;
using Microsoft.AspNetCore.WebUtilities;

namespace IdentityServer.Host.U2;

internal sealed class AccountBrowserSignIn(ISharedAuthorizationState state, AccountSessions sessions, AccountPolicies policies,
    AccountAudit audit, BrowserFlowProtection protection, IssuerSettings settings, TimeProvider clock)
{
    public async Task<IResult> FinishAsync(HttpContext context, BrowserAuthorizationRequest request, ClientPolicy client,
        Guid subjectId, long version, AuthenticationAssurance assurance, AuthenticationMethod method, Guid attempt)
    {
        var cancellationToken = context.RequestAborted;
        var required = Required(policies, request);
        if (assurance < required)
        {
            var pending = request with { UserId = subjectId, PrimaryCredentialVersion = version,
                PrimaryAuthenticatedAt = clock.GetUtcNow() };
            return await state.ReplaceRequestAsync(request, pending)
                ? Results.Ok(new { stage = "secondFactor" }) : SignInController.Expired();
        }

        var member = new TenantAccountId(client.TenantId, subjectId);
        var session = sessions.Mint(member, assurance, version);
        if (!await sessions.IsCurrentAsync(session, cancellationToken))
        {
            return BrowserResponses.SignInDenied();
        }

        if (await audit.AuthenticationAsync(new(client.TenantId, subjectId, attempt, BrowserResponses.TraceId()),
            method, AuditOutcome.Succeeded, null, cancellationToken) != AuditSubmission.Accepted)
        {
            return BrowserResponses.Unavailable();
        }

        var authenticated = request with { UserId = subjectId, SessionId = session.SessionId,
            PrimaryCredentialVersion = null, PrimaryAuthenticatedAt = null };
        await state.StoreSessionAsync(session);
        if (!await state.ReplaceRequestAsync(request, authenticated))
        {
            await context.RequestServices.GetRequiredService<IAccountSessionState>().TryEndSessionAsync(member, session.SessionId);
            return SignInController.Expired();
        }

        await BrowserResponses.RememberSessionAsync(context, session);
        return Next(authenticated, client, session);
    }

    public IResult Next(BrowserAuthorizationRequest request, ClientPolicy client, SharedSession session, string? csrfToken = null) =>
        request.DeviceVerification is not null || IsExempt(request, client, settings)
            ? Continue(request.RequestId, session.SessionId, protection, csrfToken)
            : csrfToken is null
                ? Results.Ok(new { stage = "consent", client = client.DisplayName ?? client.ClientId, scopes = request.Scopes })
                : Results.Ok(new { stage = "consent", client = client.DisplayName ?? client.ClientId, scopes = request.Scopes, csrfToken });

    public static bool IsExempt(BrowserAuthorizationRequest request, ClientPolicy client, IssuerSettings settings) =>
        !request.RequireConsent && client.FirstParty && settings.AllowsConsentExemption(client.TenantId, client.ClientId);

    public static AuthenticationAssurance Required(AccountPolicies policies, BrowserAuthorizationRequest request)
    {
        var tenant = policies.RequiredAssurance(request.TenantId!.Value, request.ApplicationId);
        return request.RequestedAssurance > tenant ? request.RequestedAssurance : tenant;
    }

    public static IResult Continue(Guid flowId, Guid sessionId, BrowserFlowProtection protection, string? csrfToken = null)
    {
        var next = QueryHelpers.AddQueryString("/connect/authorize",
            new Dictionary<string, string?> { ["flow"] = flowId.ToString("N"), ["proof"] = protection.AuthorizeContinuation(flowId, sessionId) });
        return csrfToken is null ? Results.Ok(new { stage = "redirect", next }) : Results.Ok(new { stage = "redirect", csrfToken, next });
    }
}
