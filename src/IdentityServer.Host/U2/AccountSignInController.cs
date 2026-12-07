using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;

namespace IdentityServer.Host.U2;

[ApiController]
[AccountCsrf]
[Route("api/u2/signin/{flowId:guid}")]
public sealed class AccountSignInController : ControllerBase
{
    [HttpPost("factor")]
    public async Task<IResult> CheckFactorAsync(Guid flowId, FactorInput input)
    {
        var flow = await ReadFlowAsync(flowId);
        if (flow is null || flow.Request is not { TenantId: { } tenant, UserId: { } user, SessionId: null,
            PrimaryCredentialVersion: { } version, PrimaryAuthenticatedAt: { } authenticated } request ||
            authenticated + TimeSpan.FromMinutes(5) <= Service<TimeProvider>().GetUtcNow() ||
            !await AllowAsync(tenant, "factor"))
        {
            return SignInController.Expired();
        }

        var method = input.Method switch { "totp" => AuthenticatorMethod.Totp, "recovery" => AuthenticatorMethod.RecoveryCode, _ => (AuthenticatorMethod?)null };
        if (method is null || !await Service<AccountFactors>().VerifyCodeAsync(new(tenant, user), version, method.Value,
            input.Code, HttpContext.RequestAborted))
        {
            var audit = method == AuthenticatorMethod.RecoveryCode ? AuthenticationMethod.RecoveryCode : AuthenticationMethod.Totp;
            await Service<AccountAudit>().AuthenticationAsync(new(tenant, user, Guid.NewGuid(), BrowserResponses.TraceId()),
                audit, AuditOutcome.Denied, AuditReason.InvalidCredentials, HttpContext.RequestAborted);
            return BrowserResponses.SignInDenied();
        }

        return await Service<AccountBrowserSignIn>().FinishAsync(HttpContext, request, flow.Client, user, version,
            AuthenticationAssurance.MultiFactor, method == AuthenticatorMethod.Totp ? AuthenticationMethod.Totp : AuthenticationMethod.RecoveryCode,
            Guid.NewGuid());
    }

    [HttpPost("passkey")]
    public async Task<IResult> PreparePasskeyAsync(Guid flowId)
    {
        var flow = await ReadFlowAsync(flowId);
        return flow?.Request is { TenantId: { } tenant, SessionId: null } && await AllowAsync(tenant, "passkey-start")
            ? Results.Ok(await Service<AccountPasskeys>().BeginSignInAsync(tenant, flowId)) : SignInController.Expired();
    }

    [HttpPost("passkey/confirm")]
    public async Task<IResult> PasskeyAsync(Guid flowId, PasskeyInput input)
    {
        var flow = await ReadFlowAsync(flowId);
        if (flow?.Request is not { TenantId: { } tenant, SessionId: null } request || !await AllowAsync(tenant, "passkey-confirm"))
        {
            return SignInController.Expired();
        }

        var member = await Service<AccountPasskeys>().AuthenticateAsync(tenant, flowId,
            input.Challenge, input.Credential, HttpContext.RequestAborted);
        if (member is null || request.UserId is { } primaryUser && primaryUser != member.UserId)
        {
            await Service<AccountAudit>().AuthenticationAsync(new(tenant, null, Guid.NewGuid(), BrowserResponses.TraceId()),
                AuthenticationMethod.Passkey, AuditOutcome.Denied, AuditReason.InvalidCredentials, HttpContext.RequestAborted);
            return BrowserResponses.SignInDenied();
        }

        return await Service<AccountBrowserSignIn>().FinishAsync(HttpContext, request, flow.Client, member.UserId,
            member.CredentialVersion, AuthenticationAssurance.MultiFactor, AuthenticationMethod.Passkey, Guid.NewGuid());
    }

    private async Task<BoundFlow?> ReadFlowAsync(Guid flowId)
    {
        var request = await SignInController.RequestAsync(HttpContext, flowId, Service<ISharedAuthorizationState>(), Service<BrowserFlowProtection>());
        if (request?.TenantId is not { } tenant || await Service<TenantRoute>().BindActiveAsync(tenant, HttpContext.RequestAborted) is null ||
            await Service<BrowserAuthorization>().MatchClientAsync(tenant, request, HttpContext.RequestAborted) is not { } client ||
            client.ApplicationId != request.ApplicationId)
        {
            return null;
        }

        return new(request, client);
    }

    private Task<bool> AllowAsync(Guid tenant, string operation) =>
        Service<ISharedAuthorizationState>().AllowAttemptAsync(operation, tenant, HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            12, TimeSpan.FromMinutes(1));

    private T Service<T>() where T : notnull => HttpContext.RequestServices.GetRequiredService<T>();
    private sealed record BoundFlow(BrowserAuthorizationRequest Request, ClientPolicy Client);
    public sealed record FactorInput(string? Method, string? Code);
    public sealed record PasskeyInput(string? Challenge, string? Credential);
}
