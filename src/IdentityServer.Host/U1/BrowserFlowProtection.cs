using Microsoft.AspNetCore.DataProtection;

namespace IdentityServer.Host.U1;

internal sealed class BrowserFlowProtection(IDataProtectionProvider provider)
{
    private readonly IDataProtector correlation = provider.CreateProtector("IdentityServer.BrowserCorrelation.v1");
    private readonly ITimeLimitedDataProtector continuation =
        provider.CreateProtector("IdentityServer.AuthorizedBrowserContinuation.v1").ToTimeLimitedDataProtector();

    public void SetCorrelation(HttpContext context, Guid flowId, TimeSpan lifetime) =>
        context.Response.Cookies.Append(CookieName(flowId), correlation.Protect(flowId.ToString("N")),
            new CookieOptions
            {
                HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = "/",
                MaxAge = lifetime, IsEssential = true,
            });

    public bool IsCorrelated(HttpContext context, Guid flowId)
    {
        if (!context.Request.Cookies.TryGetValue(CookieName(flowId), out var value))
        {
            return false;
        }

        return Matches(() => correlation.Unprotect(value), flowId.ToString("N"));
    }

    public string AuthorizeContinuation(Guid flowId, Guid sessionId) =>
        continuation.Protect($"{flowId:N}:{sessionId:N}", TimeSpan.FromMinutes(2));

    public bool IsAuthorizedContinuation(Guid flowId, Guid sessionId, string proof) =>
        proof.Length <= 1024 && Matches(() => continuation.Unprotect(proof), $"{flowId:N}:{sessionId:N}");

    private static bool Matches(Func<string> unprotect, string expected)
    {
        try
        {
            return string.Equals(unprotect(), expected, StringComparison.Ordinal);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }

    private static string CookieName(Guid flowId) => $"__Host-IdentityFlow-{flowId:N}";
}
