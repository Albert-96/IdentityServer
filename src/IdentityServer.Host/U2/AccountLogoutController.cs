using System.Security.Cryptography.X509Certificates;
using System.Text.Encodings.Web;
using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Authorization;
using IdentityServer.Host.U1;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace IdentityServer.Host.U2;

internal sealed record IssuerLogoutKey(X509Certificate2 Certificate);

[ApiController]
[RequestSizeLimit(32768)]
[RequestFormLimits(ValueCountLimit = 12, ValueLengthLimit = 8192)]
public sealed class AccountLogoutController : ControllerBase
{
    private const string ConfirmationPurpose = "rp-logout-confirmation";
    private const string FormRequestPurpose = "rp-logout-request";

    [HttpGet("/connect/logout")]
    public async Task<IResult> BeginAsync()
    {
        var supplied = ReadParameters(Request.Query);
        var carried = Request.Query["request"];
        if (carried.Count == 1)
        {
            supplied = Service<AccountProofProtection>().Open<LogoutRequest>(Guid.Empty, FormRequestPurpose, carried.ToString());
        }

        return await ConfirmAsync(supplied);
    }

    [HttpPost("/connect/logout")]
    public async Task<IResult> LogoutAsync()
    {
        if (!Request.HasFormContentType)
        {
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        var form = await Request.ReadFormAsync(HttpContext.RequestAborted);
        if (!form.ContainsKey("confirmation"))
        {
            var supplied = ReadParameters(form);
            if (supplied is null)
            {
                return Results.LocalRedirect("/connect/logout");
            }

            var request = Service<AccountProofProtection>().Seal(Guid.Empty, FormRequestPurpose, supplied, ExpiresAt());
            return request.Length <= 8192
                ? Results.LocalRedirect(QueryHelpers.AddQueryString("/connect/logout", "request", request))
                : Results.LocalRedirect("/connect/logout");
        }

        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, Service<IAntiforgery>()))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        var session = await SessionAsync();
        if (session is null)
        {
            return Completed();
        }

        var continuation = Service<AccountProofProtection>().Open<LogoutConfirmation>(session.TenantId,
            ConfirmationPurpose, Value(form, "confirmation", 8192));
        if (continuation?.SessionId != session.SessionId)
        {
            return AccountController.NeutralAction();
        }

        var destination = await RegisteredTargetAsync(session.TenantId, continuation.ClientId, continuation.ReturnUri);
        if (!await Service<AccountSessions>().RevokeAsync(session, session.SessionId, HttpContext.RequestAborted))
        {
            return BrowserResponses.Unavailable();
        }

        await HttpContext.SignOutAsync(IssuerClaims.CookieScheme);
        var audit = await Service<AccountAudit>().MutationAsync(new(session.TenantId, session.UserId, session.SessionId, BrowserResponses.TraceId()),
            AuditEventType.TokenRevocation, AuditAction.Revoke, AuditObjectType.Session, session.SessionId, AuditOutcome.Succeeded,
            HttpContext.RequestAborted);
        if (audit != AuditSubmission.Accepted)
        {
            return BrowserResponses.Unavailable();
        }

        return destination is null ? Completed() : Results.Redirect(continuation.State is { } state
            ? QueryHelpers.AddQueryString(destination, "state", state) : destination);
    }

    private async Task<IResult> ConfirmAsync(LogoutRequest? input)
    {
        var session = await SessionAsync();
        if (session is null)
        {
            return Completed();
        }

        var clientId = await ReadValidatedClientAsync(session, input);
        var destination = await RegisteredTargetAsync(session.TenantId, clientId, input?.ReturnUri);
        var confirmation = Service<AccountProofProtection>().Seal(session.TenantId, ConfirmationPurpose,
            new LogoutConfirmation(session.SessionId, clientId, destination, destination is null ? null : input?.State), ExpiresAt());
        var tokens = Service<IAntiforgery>().GetAndStoreTokens(HttpContext);
        var field = HtmlEncoder.Default.Encode(tokens.FormFieldName);
        var csrf = HtmlEncoder.Default.Encode(tokens.RequestToken!);
        var protectedConfirmation = HtmlEncoder.Default.Encode(confirmation);
        return Html("Confirm sign out", $"""
            <p>Sign out of this Identity Server session?</p>
            <form method="post" action="/connect/logout">
              <input type="hidden" name="{field}" value="{csrf}">
              <input type="hidden" name="confirmation" value="{protectedConfirmation}">
              <button type="submit" data-testid="rp-logout-confirm">Sign out</button>
            </form>
            """);
    }

    private async Task<string?> ReadValidatedClientAsync(SharedSession session, LogoutRequest? input)
    {
        if (input?.IdTokenHint is not { } hint || input.ReturnUri is null)
        {
            return null;
        }

        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(hint, new TokenValidationParameters
        {
            ValidIssuer = Service<IssuerSettings>().Issuer,
            ValidateAudience = false,
            IssuerSigningKey = new X509SecurityKey(Service<IssuerLogoutKey>().Certificate),
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
        });
        var claims = validation.ClaimsIdentity;
        if (!validation.IsValid || claims?.FindFirst("sub")?.Value != session.UserId.ToString() ||
            claims.FindFirst(IssuerClaims.Tenant)?.Value != session.TenantId.ToString() ||
            claims.FindFirst(IssuerClaims.Session)?.Value != session.SessionId.ToString())
        {
            return null;
        }

        var audiences = claims.FindAll("aud").Select(item => item.Value).Distinct(StringComparer.Ordinal).ToArray();
        var selected = input.ClientId ?? (audiences.Length == 1 ? audiences[0] : null);
        return selected is { Length: > 0 and <= 100 } && audiences.Contains(selected, StringComparer.Ordinal) ? selected : null;
    }

    private async Task<string?> RegisteredTargetAsync(Guid tenantId, string? clientId, string? destination)
    {
        if (clientId is null || destination is null ||
            await Service<IClientRegistry>().FindAsync(tenantId, clientId, HttpContext.RequestAborted) is not { } client ||
            !client.PostLogoutRedirectUris.Contains(destination, StringComparer.Ordinal))
        {
            return null;
        }

        return destination;
    }

    private Task<SharedSession?> SessionAsync() => BrowserResponses.SignedInSessionAsync(HttpContext,
        Service<ISharedAuthorizationState>(), Service<TimeProvider>());

    private DateTimeOffset ExpiresAt() => Service<TimeProvider>().GetUtcNow().AddMinutes(5);

    private static LogoutRequest? ReadParameters(IEnumerable<KeyValuePair<string, StringValues>> fields)
    {
        var values = fields.Where(field => field.Key is "client_id" or "post_logout_redirect_uri" or "id_token_hint" or "state")
            .ToArray();
        if (values.Length == 0 || values.Any(field => field.Value.Count != 1))
        {
            return null;
        }

        return new(Value(values, "client_id", 100), Value(values, "post_logout_redirect_uri", 2048),
            Value(values, "id_token_hint", 8192), Value(values, "state", 1024));
    }

    private static string? Value(IEnumerable<KeyValuePair<string, StringValues>> fields, string name, int maximumLength) =>
        fields.FirstOrDefault(field => field.Key == name).Value is { Count: 1 } pair &&
            pair[0] is { Length: > 0 } value && value.Length <= maximumLength ? value : null;

    private static IResult Completed() => Html("Signed out", "<p>You can close this page or return to your application.</p>");

    private static IResult Html(string title, string body) => Results.Content($"""
        <!doctype html>
        <html lang="en">
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{title}</title>
        <main><h1>{title}</h1>{body}</main>
        </html>
        """, "text/html; charset=utf-8");

    private T Service<T>() where T : notnull => HttpContext.RequestServices.GetRequiredService<T>();
    private sealed record LogoutRequest(string? ClientId, string? ReturnUri, string? IdTokenHint, string? State);
    private sealed record LogoutConfirmation(Guid SessionId, string? ClientId, string? ReturnUri, string? State);
}
