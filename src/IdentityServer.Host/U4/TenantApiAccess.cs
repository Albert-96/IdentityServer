using System.Security.Claims;
using System.Security.Cryptography;
using IdentityServer.Application.Authorization;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Authorization;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Host.U4;

internal static class TenantApiAccess
{
    private static readonly object FailureStatus = new();
    internal sealed record Administrator(SharedSession Session, string ClientId)
    {
        public Guid TenantId => Session.TenantId;
    }

    internal static async Task<Administrator?> AuthorizeAsync(HttpContext http, string permission)
    {
        var services = http.RequestServices;
        var audience = services.GetRequiredService<IssuerSettings>().TenantManagementAudience;
        var cancellationToken = http.RequestAborted;
        http.Response.Headers.CacheControl = "no-store";
        if (await SignedAdministrativeToken.ReadAsync(http, audience) is not { } token)
        {
            http.Items[FailureStatus] = 401;
            return null;
        }
        if (!Guid.TryParseExact(token.Principal.FindFirstValue(IssuerClaims.Tenant), "D", out var tenant) ||
            !Guid.TryParseExact(token.Principal.FindFirstValue(Claims.Subject), "D", out var actor) ||
            !Guid.TryParse(token.Principal.GetTokenId(), out var tokenId) ||
            !await services.GetRequiredService<ResourceTokenAuthorization>().AllowsAsync(token.Principal,
                new ResourceTokenPolicy(tenant, audience, "tenant-admin", OAuthSubjectKind.User),
                "Bearer", token.Value, null, http.Request.Method, null, cancellationToken))
        {
            return null;
        }
        if (await services.GetRequiredService<TenantRoute>().BindActiveAsync(tenant, cancellationToken) is null)
        {
            http.Items[FailureStatus] = 503;
            return null;
        }

        var shared = services.GetRequiredService<ISharedAuthorizationState>();
        if (!await shared.AllowAttemptAsync("tenant-management", tenant, actor.ToString("D"), 120, TimeSpan.FromMinutes(1)))
        {
            http.Items[FailureStatus] = 429;
            return null;
        }

        var database = services.GetRequiredService<TenantDbContext>();
        var stored = await database.Tokens.AsNoTracking().Where(row => row.TenantId == tenant &&
            row.Id == tokenId && row.Subject == actor.ToString("D") && row.Status == Statuses.Valid &&
            (row.Authorization == null || row.Authorization.Status == Statuses.Valid))
            .Select(row => new { row.SessionId, row.CredentialVersion, ClientId = row.Application == null ? null : row.Application.ClientId })
            .SingleOrDefaultAsync(cancellationToken);
        if (stored?.SessionId is not { } sessionId || stored.ClientId is not { Length: > 0 } clientId ||
            await shared.GetSessionAsync(tenant, sessionId) is not { } session ||
            session.UserId != actor || stored.CredentialVersion != session.CredentialVersion ||
            !await services.GetRequiredService<AccountSessions>().IsSensitiveAccessAsync(session, cancellationToken) ||
            !await database.AdminRoleGrants.AsNoTracking().AnyAsync(grant => grant.TenantScope == tenant &&
                grant.PrincipalId == actor && grant.Role == AdminRoleGrant.TenantAdmin && grant.Permissions.Contains(permission),
                cancellationToken))
        {
            return null;
        }

        return new Administrator(session, clientId);
    }

    internal static IResult Denied(HttpContext http, string code)
    {
        if (http.Items[FailureStatus] is 401)
        {
            http.Response.Headers.WWWAuthenticate = "Bearer";
            return Problem(401, "invalid_management_token");
        }
        if (http.Items[FailureStatus] is 429)
        {
            http.Response.Headers.RetryAfter = "60";
            return Problem(429, "management_request_throttled");
        }
        if (http.Items[FailureStatus] is 503)
        {
            return Problem(503, "tenant_route_unavailable");
        }
        return Problem(403, code);
    }

    internal static IResult Problem(int status, string code) =>
        Results.Problem(statusCode: status, extensions: new Dictionary<string, object?>
        {
            ["code"] = code,
            ["correlationId"] = BrowserResponses.TraceId(),
        });

    internal static bool TryReadCursor(HttpContext http, Administrator administrator, string collection,
        string? cursor, out Guid position)
    {
        position = Guid.Empty;
        if (cursor is null) return true;
        if (cursor.Length is 0 or > 1024) return false;
        try
        {
            return Guid.TryParseExact(CursorProtector(http, administrator, collection).Unprotect(cursor), "D", out position)
                && position != Guid.Empty;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    internal static string WriteCursor(HttpContext http, Administrator administrator, string collection, Guid position) =>
        CursorProtector(http, administrator, collection).Protect(position.ToString("D"));

    private static IDataProtector CursorProtector(HttpContext http, Administrator administrator, string collection) =>
        http.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(
            "IdentityServer.TenantManagement.Cursor", administrator.TenantId.ToString("D"),
            administrator.Session.UserId.ToString("D"), administrator.ClientId, collection);
}
