using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;

namespace IdentityServer.Host.U2;

[ApiController]
[AccountCsrf]
[Route("api/u2/account/privacy")]
public sealed class AccountPrivacyController : ControllerBase
{
    [HttpPost]
    public async Task<IResult> VerifyAsync(PrivacyInput input)
    {
        var session = await SessionAsync();
        if (session is null || input.Operation is not ("export" or "erase") || !input.Confirmed)
        {
            return AccountController.NeutralAction();
        }

        var operation = input.Operation == "erase" ? PrivacyOperation.Erase : PrivacyOperation.Export;
        var verified = await Service<AccountPrivacy>().VerifyAsync(session, input.RequestId, operation, HttpContext.RequestAborted);
        return verified is null ? BrowserResponses.Unavailable() : Results.Accepted(value: verified);
    }

    [HttpPost("{requestId:guid}/export")]
    public async Task<IResult> ProcessExportAsync(Guid requestId)
    {
        var session = await SessionAsync();
        if (session is null || Service<PrivacyPolicies>().Active(session.TenantId) is null)
        {
            return BrowserResponses.Unavailable();
        }

        var owner = new PrivacyOwner(new(session.TenantId, session.UserId), requestId);
        var request = await Service<IPrivacyStore>().ReadRequestAsync(owner, HttpContext.RequestAborted);
        return request?.Operation == PrivacyOperation.Export
            ? ToResult(await Service<AccountPrivacy>().ProcessAsync(owner, HttpContext.RequestAborted))
            : AccountController.NeutralAction();
    }

    [HttpGet("{requestId:guid}/export")]
    public async Task<IResult> ExportAsync(Guid requestId)
    {
        var session = await SessionAsync();
        var contents = session is null ? null :
            await Service<AccountPrivacy>().ReadExportAsync(session, requestId, HttpContext.RequestAborted);
        return contents is null ? AccountController.NeutralAction() : Results.File(contents, "application/json", "account-export.json");
    }

    [HttpPost("erasure")]
    public async Task<IResult> FinishErasureAsync(AccountController.StatusInput input)
    {
        if (!await BindAsync(input.TenantId))
        {
            return AccountController.NeutralAction();
        }

        return ToResult(await Service<AccountPrivacy>().ResumeErasureAsync(input.TenantId, input.Capability, HttpContext.RequestAborted));
    }

    [HttpPost("receipt")]
    public async Task<IResult> ReceiptAsync(AccountController.StatusInput input)
    {
        if (!await BindAsync(input.TenantId) ||
            await Service<AccountPrivacy>().ReadReceiptAsync(input.TenantId, input.Capability, HttpContext.RequestAborted) is not { } contents)
        {
            return AccountController.NeutralAction();
        }

        return Results.File(contents, "application/json", "erasure-receipt.json");
    }

    private Task<SharedSession?> SessionAsync() => BrowserResponses.SignedInSessionAsync(HttpContext,
        Service<ISharedAuthorizationState>(), Service<TimeProvider>());

    private async Task<bool> BindAsync(Guid tenantId) => tenantId != Guid.Empty &&
        await Service<TenantRoute>().BindActiveAsync(tenantId, HttpContext.RequestAborted) is not null;

    private T Service<T>() where T : notnull => HttpContext.RequestServices.GetRequiredService<T>();

    private static IResult ToResult(PrivacyWorkState state) => state switch
    {
        PrivacyWorkState.Complete => Results.Ok(new { stage = "complete" }),
        PrivacyWorkState.Pending => Results.Accepted(value: new { stage = "pending" }),
        _ => BrowserResponses.Unavailable(),
    };

    public sealed record PrivacyInput(Guid RequestId, string? Operation, bool Confirmed);
}
