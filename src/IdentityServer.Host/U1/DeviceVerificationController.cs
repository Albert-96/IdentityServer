using System.Security.Claims;
using System.Text.Encodings.Web;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;
using IdentityServer.Host.U2;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Host.U1;

[Route("connect/device/verify")]
public sealed class DeviceVerificationController(
    ISharedAuthorizationState shared, TimeProvider clock, IAntiforgery antiforgery,
    DeviceAuthorizationStore devices, IClientRegistry clients, IAccountAuthorizationStore grants,
    IDataProtectionProvider dataProtection) : ControllerBase
{
    private ITimeLimitedDataProtector ConfirmationProtector =>
        dataProtection.CreateProtector("IdentityServer.DeviceAuthorization.Confirmation.v1").ToTimeLimitedDataProtector();

    [HttpGet]
    public async Task<IResult> ShowAsync()
    {
        Response.Headers.CacheControl = "no-store";
        var request = HttpContext.GetOpenIddictServerRequest();
        if ((string?)request?.GetParameter("tenant_hint") is not { Length: > 0 and <= 63 } tenantHint)
        {
            return Results.BadRequest();
        }

        var tenant = HtmlEncoder.Default.Encode(tenantHint);
        if (string.IsNullOrEmpty(request?.UserCode))
        {
            return Results.Content($"""
                <!doctype html>
                <html lang="en"><meta charset="utf-8"><title>Device authorization</title>
                <main><h1>Device authorization</h1><form method="get">
                <input type="hidden" name="tenant_hint" value="{tenant}">
                <label for="user-code">Device code</label>
                <input id="user-code" name="user_code" required maxlength="24" autocomplete="off">
                <button type="submit">Review access</button>
                </form></main></html>
                """, "text/html; charset=utf-8");
        }

        var token = await ReadDevicePrincipalAsync();
        if (request?.UserCode is not { Length: > 0 and <= 24 } userCode || token is null ||
            !Guid.TryParse(token.GetClaim(IssuerClaims.Tenant), out var tenantId) ||
            token.GetPresenters() is not [var clientId] ||
            await clients.FindAsync(tenantId, clientId, HttpContext.RequestAborted) is not { } client ||
            !Guid.TryParse(token.GetClaim(DeviceProtocolRouting.TransactionClaim), out var transactionId) ||
            await devices.FindPendingAsync(tenantId, transactionId, DeviceProtocolRouting.UserCodeDigest(userCode),
                HttpContext.RequestAborted) is not { } transaction || transaction.ClientId != clientId)
        {
            return Results.BadRequest();
        }

        var session = await BrowserResponses.SignedInSessionAsync(HttpContext, shared, clock);
        if (session is null || session.TenantId != tenantId || !MeetsAssurance(session, client))
        {
            return await BeginSignInAsync(transaction, client, tenantHint, userCode);
        }

        var protection = antiforgery.GetAndStoreTokens(HttpContext);
        var code = HtmlEncoder.Default.Encode(userCode);
        var application = HtmlEncoder.Default.Encode(client.DisplayName ?? clientId);
        var scopes = HtmlEncoder.Default.Encode(string.Join(", ", transaction.Scope));
        var confirmation = HtmlEncoder.Default.Encode(ConfirmationProtector.Protect(
            $"{session.SessionId:N}:{transactionId:N}", TimeSpan.FromMinutes(5)));
        return Results.Content($"""
            <!doctype html>
            <html lang="en"><meta charset="utf-8"><title>Device authorization</title>
            <main><h1>Device authorization</h1>
            <p>{application} requests these scopes: {scopes}.</p>
            <p>Confirm that the code <strong>{code}</strong> matches the one displayed on your device.</p>
            <form method="post">
            <input type="hidden" name="{HtmlEncoder.Default.Encode(protection.FormFieldName)}" value="{HtmlEncoder.Default.Encode(protection.RequestToken!)}">
            <input type="hidden" name="tenant_hint" value="{tenant}">
            <input type="hidden" name="user_code" value="{code}">
            <input type="hidden" name="confirmation" value="{confirmation}">
            <button type="submit" name="decision" value="approve" data-testid="device-approve">Approve access</button>
            <button type="submit" name="decision" value="deny" data-testid="device-deny">Deny access</button>
            </form></main></html>
            """, "text/html; charset=utf-8");
    }

    [HttpPost]
    public async Task<IResult> DecideAsync()
    {
        Response.Headers.CacheControl = "no-store";
        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        var request = HttpContext.GetOpenIddictServerRequest();
        var token = await ReadDevicePrincipalAsync();
        var decision = (string?)request?.GetParameter("decision");
        if (decision is not ("approve" or "deny") || request?.UserCode is not { Length: > 0 and <= 24 } code ||
            await BrowserResponses.SignedInSessionAsync(HttpContext, shared, clock) is not { } session ||
            token is null || !Guid.TryParse(token.GetClaim(IssuerClaims.Tenant), out var tenant) || tenant != session.TenantId ||
            !Guid.TryParse(token.GetClaim(DeviceProtocolRouting.TransactionClaim), out var transactionId) ||
            !IsConfirmed((string?)request.GetParameter("confirmation"), session.SessionId, transactionId) ||
            token.GetPresenters() is not [var clientId] ||
            await clients.FindAsync(tenant, clientId, HttpContext.RequestAborted) is not { } client ||
            !MeetsAssurance(session, client))
        {
            return Results.BadRequest();
        }

        var approve = decision == "approve";
        var digest = DeviceProtocolRouting.UserCodeDigest(code);
        if (!approve)
        {
            return await devices.DecideAsync(tenant, digest, session.UserId, session.SessionId, false,
                    HttpContext.RequestAborted) is { } denied && denied.TransactionId == transactionId
                ? Results.Forbid(authenticationSchemes: [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme])
                : Results.BadRequest();
        }

        if (await devices.FindPendingAsync(tenant, transactionId, digest, HttpContext.RequestAborted)
            is not { } transaction || transaction.ClientId != clientId)
        {
            return Results.BadRequest();
        }

        var scopes = transaction.Scope;
        var grantId = DeviceProtocolRouting.GrantId(transactionId);
        var identity = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        identity.AddClaim(new Claim(Claims.Subject, session.UserId.ToString()));
        identity.AddClaim(new Claim(IssuerClaims.Tenant, tenant.ToString()).SetDestinations(Destinations.AccessToken));
        identity.AddClaim(new Claim(IssuerClaims.Session, session.SessionId.ToString()));
        identity.AddClaim(new Claim(DeviceProtocolRouting.TransactionClaim, transactionId.ToString()));
        identity.AddClaim(new Claim("subject_kind", "user").SetDestinations(Destinations.AccessToken));
        var principal = new ClaimsPrincipal(identity).SetScopes(scopes).SetPresenters(clientId)
            .SetAuthorizationId(grantId.ToString());
        HttpContext.RequestServices.GetRequiredService<TenantSessionBinding>().Bind(session);
        return new TransactionalUserSignIn(principal, async () =>
            await devices.TryApproveAsync(tenant, transactionId, digest, session.UserId, session.SessionId, HttpContext.RequestAborted) &&
            await grants.TryRecordConsentAsync(
                new(new(tenant, session.UserId), client.ApplicationId, grantId, scopes, session.CredentialVersion),
                clock.GetUtcNow(), HttpContext.RequestAborted));
    }

    private async Task<ClaimsPrincipal?> ReadDevicePrincipalAsync() =>
        (await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)).Principal;

    private async Task<IResult> BeginSignInAsync(DeviceAuthorizationTransaction transaction, ClientPolicy client,
        string tenantHint, string userCode)
    {
        var lifetime = transaction.ExpiresAt - clock.GetUtcNow();
        if (lifetime <= TimeSpan.Zero)
        {
            return Results.BadRequest();
        }

        var request = new BrowserAuthorizationRequest(Guid.NewGuid(), client.ClientId, "/connect/device/verify",
            "", transaction.Scope, null, null, transaction.ExpiresAt, transaction.TenantId, client.ApplicationId)
        {
            DeviceVerification = new(transaction.TransactionId, tenantHint, userCode),
            RequireLogin = true,
        };
        if (!await shared.CreateRequestAsync(request))
        {
            return BrowserResponses.Unavailable();
        }

        HttpContext.RequestServices.GetRequiredService<BrowserFlowProtection>()
            .SetCorrelation(HttpContext, request.RequestId, lifetime);
        return Results.LocalRedirect($"/signin?flow={request.RequestId:N}");
    }

    private bool MeetsAssurance(SharedSession session, ClientPolicy client)
    {
        var services = HttpContext.RequestServices;
        return services.GetRequiredService<AccountSessions>().Satisfies(session,
            services.GetRequiredService<AccountPolicies>().RequiredAssurance(session.TenantId, client.ApplicationId), null);
    }

    private bool IsConfirmed(string? value, Guid sessionId, Guid transactionId)
    {
        if (value is not { Length: > 0 and <= 1024 })
        {
            return false;
        }

        try
        {
            return ConfirmationProtector.Unprotect(value) == $"{sessionId:N}:{transactionId:N}";
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }
}
