using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace IdentityServer.Host.U2;

[ApiController]
[AccountCsrf]
[Route("api/u2/account")]
public sealed class AccountController : ControllerBase
{
    [HttpGet]
    public async Task<IResult> ReadAsync([FromServices] IAntiforgery antiforgery)
    {
        var csrfToken = antiforgery.GetAndStoreTokens(HttpContext).RequestToken;
        var session = await SessionAsync();
        if (session is null)
        {
            return Results.Ok(new { csrfToken, signedIn = false });
        }

        var user = await Service<ITenantAccounts>().FindByIdAsync(session.TenantId, session.UserId, HttpContext.RequestAborted);
        var factors = await Service<IAccountAuthenticationStore>().ReadFactorsAsync(new(session.TenantId, session.UserId), HttpContext.RequestAborted);
        var providers = await Service<IAccountActivationStore>().ReadEnabledProvidersAsync(session.TenantId, HttpContext.RequestAborted);
        return Results.Ok(new
        {
            csrfToken, signedIn = true, session.TenantId, user?.Email,
            hasLocalCredential = user?.CredentialReference is { Length: > 0 },
            methods = factors.Select(factor => new { factor.AuthenticatorId, method = factor.Method.ToString() }),
            providers = providers.Select(provider => new { id = provider.ProviderId, name = new Uri(provider.Authority).Host }),
            privacyReady = Service<PrivacyPolicies>().Active(session.TenantId) is not null,
        });
    }

    [HttpGet("grants")]
    public async Task<IResult> GrantsAsync([FromQuery] Guid? cursor)
    {
        if (await SessionAsync() is not { } session)
        {
            return BrowserResponses.SignInDenied();
        }

        var grants = await Service<AccountConsentService>().ReadAsync(session, cursor, HttpContext.RequestAborted);
        return grants is null ? BrowserResponses.SignInDenied() : Results.Ok(grants);
    }

    [HttpPost("grants/{id:guid}/revoke")]
    public async Task<IResult> RevokeGrantAsync(Guid id)
    {
        if (await SessionAsync() is not { } session ||
            !await Service<AccountConsentService>().RevokeAsync(session, id, HttpContext.RequestAborted))
        {
            return BrowserResponses.SignInDenied();
        }

        return await MutationAsync(session, id, AuditEventType.TokenRevocation, AuditAction.Revoke, AuditObjectType.AuthorizationGrant, id);
    }

    [HttpGet("sessions")]
    public async Task<IResult> SessionsAsync([FromQuery] string? cursor)
    {
        if (await SessionAsync() is not { } session ||
            await Service<AccountSessions>().ReadAsync(session, cursor, HttpContext.RequestAborted) is not { } page)
        {
            return BrowserResponses.SignInDenied();
        }

        return Results.Ok(new
        {
            sessions = page.Sessions.Select(item => new { item.SessionId, item.AuthenticatedAt, item.IdleExpiresAt,
                item.AbsoluteExpiresAt, current = item.SessionId == session.SessionId }),
            page.NextCursor,
        });
    }

    [HttpPost("sessions/{id:guid}/revoke")]
    public async Task<IResult> RevokeSessionAsync(Guid id)
    {
        if (await SessionAsync() is not { } session ||
            !await Service<AccountSessions>().RevokeAsync(session, id, HttpContext.RequestAborted))
        {
            return BrowserResponses.SignInDenied();
        }

        if (session.SessionId == id)
        {
            await HttpContext.SignOutAsync(IssuerClaims.CookieScheme);
        }

        return await MutationAsync(session, id, AuditEventType.TokenRevocation, AuditAction.Revoke, AuditObjectType.Session, id);
    }

    [HttpPost("email")]
    public async Task<IResult> RequestEmailAsync(EmailInput input)
    {
        if (await SessionAsync() is not { } session || !CredentialWritesReady())
        {
            return BrowserResponses.SignInDenied();
        }

        var status = await Service<AccountRecovery>().StartEmailChangeAsync(session, input.Email, HttpContext.RequestAborted);
        return status == AccountDeliveryStatus.Accepted ? Results.Ok(new { stage = "pending" }) : BrowserResponses.Unavailable();
    }

    [HttpPost("email/confirm")]
    public async Task<IResult> ConfirmEmailAsync(EmailConfirmation input)
    {
        if (input.Action is null || !CredentialWritesReady() || !await BindAndThrottleAsync(input.Action.TenantId, "email"))
        {
            return NeutralAction();
        }

        var confirmed = await Service<AccountRecovery>().ConfirmEmailChangeAsync(input.Action,
            input.OldAddress ? AccountProofPurpose.ConfirmOldEmail : AccountProofPurpose.ConfirmNewEmail, HttpContext.RequestAborted);
        return confirmed ? Results.Ok(new { stage = "confirmed" }) : NeutralAction();
    }

    [HttpPost("recovery")]
    public async Task<IResult> StartRecoveryAsync(RecoveryInput input)
    {
        if (CredentialWritesReady() && await BindAndThrottleAsync(input.TenantId, "recovery-start"))
        {
            await Service<AccountRecovery>().StartResetAsync(input.TenantId, input.Email, HttpContext.RequestAborted);
        }

        return Results.Accepted(value: new { stage = "pending" });
    }

    [HttpPost("recovery/verify")]
    public async Task<IResult> VerifyRecoveryAsync(AccountActionProof input)
    {
        if (!CredentialWritesReady() || !await BindAndThrottleAsync(input.TenantId, "recovery-verify") ||
            await Service<AccountRecovery>().VerifyResetAsync(input, HttpContext.RequestAborted) is not { } capability)
        {
            return NeutralAction();
        }

        return Results.Ok(new { stage = "verified", capability = capability.Value });
    }

    [HttpPost("recovery/complete")]
    public async Task<IResult> CompleteRecoveryAsync(CompleteRecovery input)
    {
        if (input.Action is null || !CredentialWritesReady() || !await BindAndThrottleAsync(input.Action.TenantId, "recovery-write"))
        {
            return NeutralAction();
        }

        return ResetResponse(await Service<AccountRecovery>().CompleteResetAsync(input.Action, input.Capability, input.Password,
            HttpContext.RequestAborted));
    }

    [HttpPost("recovery/status")]
    public async Task<IResult> RecoveryStatusAsync(StatusInput input) =>
        await BindAndThrottleAsync(input.TenantId, "recovery-status")
            ? ResetResponse(await Service<AccountRecovery>().GetResetStatusAsync(input.TenantId, input.Capability, HttpContext.RequestAborted))
            : NeutralAction();

    [HttpPost("invite")]
    public async Task<IResult> ReadInviteAsync(AccountActionProof input)
    {
        if (!await BindAndThrottleAsync(input.TenantId, "invitation") ||
            await Service<AccountActivation>().GetInvitationAsync(input, HttpContext.RequestAborted) is null)
        {
            return NeutralAction();
        }

        var providers = await Service<IAccountActivationStore>().ReadEnabledProvidersAsync(input.TenantId, HttpContext.RequestAborted);
        return Results.Ok(new { stage = "ready", providers = providers.Select(provider =>
            new { id = provider.ProviderId, name = new Uri(provider.Authority).Host }) });
    }

    [HttpPost("invite/redeem")]
    public async Task<IResult> RedeemInviteAsync(RedeemInput input)
    {
        if (input.Action is null || !CredentialWritesReady() || !await BindAndThrottleAsync(input.Action.TenantId, "invitation-redeem"))
        {
            return NeutralAction();
        }

        return await Service<AccountActivation>().RedeemLocallyAsync(input.Action, input.Password, HttpContext.RequestAborted) switch
        {
            ActivationStatus.Complete => Results.Ok(new { stage = "complete" }),
            ActivationStatus.InvalidFields => InvalidPassword(),
            _ => NeutralAction(),
        };
    }

    [HttpPost("factors/totp")]
    public async Task<IResult> PrepareTotpAsync()
    {
        var session = await SessionAsync();
        return session is not null && CredentialWritesReady() &&
            await Service<AccountFactors>().BeginTotpEnrollmentAsync(session, HttpContext.RequestAborted) is { } prepared
            ? Results.Ok(prepared) : NeutralAction();
    }

    [HttpPost("factors/totp/confirm")]
    public async Task<IResult> ConfirmTotpAsync(FactorInput input)
    {
        var session = await SessionAsync();
        if (session is null || !CredentialWritesReady() || !await BindAndThrottleAsync(session.TenantId, "totp-setup") ||
            await Service<AccountFactors>().ConfirmTotpEnrollmentAsync(session, input.Challenge, input.Code, HttpContext.RequestAborted) is not { } factorId)
        {
            return NeutralAction();
        }

        return await MutationAsync(session, factorId, AuditEventType.FactorChanged, AuditAction.Create, AuditObjectType.Authenticator, factorId);
    }

    [HttpPost("factors/passkey")]
    public async Task<IResult> PreparePasskeyAsync()
    {
        var session = await SessionAsync();
        return session is not null && CredentialWritesReady() &&
            await Service<AccountPasskeys>().BeginRegistrationAsync(session, HttpContext.RequestAborted) is { } prepared
            ? Results.Ok(prepared) : NeutralAction();
    }

    [HttpPost("factors/passkey/confirm")]
    public async Task<IResult> ConfirmPasskeyAsync(FactorInput input)
    {
        var session = await SessionAsync();
        if (session is null || !CredentialWritesReady() || !await BindAndThrottleAsync(session.TenantId, "passkey-setup") ||
            await Service<AccountPasskeys>().RegisterAsync(session, input.Challenge, input.Code, HttpContext.RequestAborted) is not { } factorId)
        {
            return NeutralAction();
        }

        return await MutationAsync(session, factorId, AuditEventType.FactorChanged, AuditAction.Create, AuditObjectType.Authenticator, factorId);
    }

    [HttpPost("factors/recovery")]
    public async Task<IResult> ReplaceRecoveryCodesAsync()
    {
        var session = await SessionAsync();
        if (session is null || !CredentialWritesReady() || !await BindAndThrottleAsync(session.TenantId, "recovery-codes") ||
            await Service<AccountFactors>().ReplaceRecoveryCodesAsync(session, HttpContext.RequestAborted) is not { } codes)
        {
            return NeutralAction();
        }

        var operation = Guid.NewGuid();
        var capture = await MutationAsync(session, operation, AuditEventType.FactorChanged, AuditAction.Update,
            AuditObjectType.Authenticator, operation);
        return capture is IStatusCodeHttpResult { StatusCode: StatusCodes.Status204NoContent }
            ? Results.Ok(new { codes }) : capture;
    }

    [HttpPost("factors/{id:guid}/remove")]
    public async Task<IResult> RemoveFactorAsync(Guid id)
    {
        var session = await SessionAsync();
        if (session is null || !CredentialWritesReady() ||
            !await Service<AccountFactors>().RemoveAsync(session, id, HttpContext.RequestAborted))
        {
            return NeutralAction();
        }

        return await MutationAsync(session, id, AuditEventType.FactorChanged, AuditAction.Delete, AuditObjectType.Authenticator, id);
    }

    private Task<SharedSession?> SessionAsync() => BrowserResponses.SignedInSessionAsync(HttpContext,
        Service<ISharedAuthorizationState>(), Service<TimeProvider>());

    private bool CredentialWritesReady() => Service<IOptions<AccountModuleOptions>>().Value.CredentialWritesReady;
    private T Service<T>() where T : notnull => HttpContext.RequestServices.GetRequiredService<T>();

    private async Task<bool> BindAndThrottleAsync(Guid tenantId, string operation) => tenantId != Guid.Empty &&
        await Service<TenantRoute>().BindActiveAsync(tenantId, HttpContext.RequestAborted) is not null &&
        await Service<ISharedAuthorizationState>().AllowAttemptAsync(operation, tenantId,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown", 15, TimeSpan.FromMinutes(1));

    private async Task<IResult> MutationAsync(SharedSession session, Guid operation, AuditEventType type, AuditAction action,
        AuditObjectType target, Guid id)
    {
        var result = await Service<AccountAudit>().MutationAsync(new(session.TenantId, session.UserId, operation, BrowserResponses.TraceId()),
            type, action, target, id, AuditOutcome.Succeeded, HttpContext.RequestAborted);
        return result == AuditSubmission.Accepted ? Results.NoContent() : Results.Accepted(value: new { auditRecoveryId = operation });
    }

    private static IResult ResetResponse(ResetState state) => state switch
    {
        ResetState.Pending => Results.Ok(new { stage = "pending" }),
        ResetState.Complete => Results.Ok(new { stage = "complete" }),
        ResetState.InvalidFields => InvalidPassword(),
        _ => NeutralAction(),
    };

    private static IResult InvalidPassword() => Results.BadRequest(new { error = "invalid_password", message = "Choose a longer, unique password." });
    internal static IResult NeutralAction() => Results.BadRequest(new { error = "expired", message = "This account action is unavailable. Start again or contact your organization." });

    public sealed record EmailInput(string? Email);
    public sealed record EmailConfirmation(AccountActionProof? Action, bool OldAddress);
    public sealed record RecoveryInput(Guid TenantId, string? Email);
    public sealed record CompleteRecovery(AccountActionProof? Action, string? Capability, string? Password);
    public sealed record StatusInput(Guid TenantId, string? Capability);
    public sealed record RedeemInput(AccountActionProof? Action, string? Password);
    public sealed record FactorInput(string? Challenge, string? Code);
}
