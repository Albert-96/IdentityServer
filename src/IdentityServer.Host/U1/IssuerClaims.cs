using System.Security.Claims;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Host.U1;

internal static class IssuerClaims
{
    public const string Tenant = "tenant_id";
    public const string Session = "issuer_session_id";
    public const string Flow = "issuer_flow_id";
    public const string CookieScheme = "IdentityServer.Session";

    public static ClaimsPrincipal CookiePrincipal(Guid tenantId, Guid userId, Guid sessionId) =>
        new(new ClaimsIdentity(
        [
            new Claim(Tenant, tenantId.ToString()),
            new Claim(Claims.Subject, userId.ToString()),
            new Claim(Session, sessionId.ToString()),
        ], CookieScheme));

    public static bool TryReadSession(ClaimsPrincipal principal, out Guid tenantId, out Guid userId, out Guid sessionId)
    {
        var tenantValid = Guid.TryParse(principal.FindFirstValue(Tenant), out tenantId);
        var userValid = Guid.TryParse(principal.FindFirstValue(Claims.Subject), out userId);
        var sessionValid = Guid.TryParse(principal.FindFirstValue(Session), out sessionId);
        return principal.Identity?.IsAuthenticated == true && tenantValid && userValid && sessionValid;
    }
}
