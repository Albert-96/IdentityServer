using System.Globalization;
using System.Security.Claims;
using IdentityServer.Domain.Authorization;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class RefreshTokenExpiration(TimeProvider clock) : IOpenIddictServerHandler<GenerateTokenContext>
{
    private const string AbsoluteDeadline = "issuer_refresh_absolute_expiry";

    public ValueTask HandleAsync(GenerateTokenContext context)
    {
        if (context.TokenType != TokenTypeIdentifiers.RefreshToken)
        {
            return default;
        }

        var now = clock.GetUtcNow();
        var principal = context.Principal;
        var anchor = principal.HasClaim(claim => claim.Type == AbsoluteDeadline) ? ReadDeadline(principal) : now + RefreshTokenWindow.Absolute;
        if (anchor is not { } deadline || RefreshTokenWindow.ExpiresAt(now, deadline) is not { } expiration)
        {
            throw new InvalidOperationException("The refresh family lacks a current absolute lifetime.");
        }

        ApplyDeadline(principal, deadline);
        principal.SetExpirationDate(expiration);
        return default;
    }

    internal static bool PreserveFamily(ClaimsPrincipal principal, DateTimeOffset now)
    {
        // Older issuer tokens lacked a family anchor. Preserve their original
        // expiration instead of granting a longer family lifetime on upgrade.
        var deadline = principal.HasClaim(claim => claim.Type == AbsoluteDeadline)
            ? ReadDeadline(principal)
            : principal.GetExpirationDate();
        if (deadline is not { } current || RefreshTokenWindow.ExpiresAt(now, current) is null)
        {
            return false;
        }

        ApplyDeadline(principal, current);
        return true;
    }

    private static void ApplyDeadline(ClaimsPrincipal principal, DateTimeOffset deadline) =>
        principal.SetClaim(AbsoluteDeadline, deadline.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));

    private static DateTimeOffset? ReadDeadline(ClaimsPrincipal principal)
    {
        if (principal.FindAll(AbsoluteDeadline).ToArray() is not [var anchor] ||
            !long.TryParse(anchor.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) ||
            seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            return null;
        }

        return DateTimeOffset.FromUnixTimeSeconds(seconds);
    }
}
