using System.Net.Http.Headers;

namespace IdentityServer.SampleApi;

internal sealed record ResourceCredential(string Scheme, string Token)
{
    public static ResourceCredential? Read(HttpRequest request)
    {
        if (request.Headers.Authorization.Count != 1 ||
            !AuthenticationHeaderValue.TryParse(request.Headers.Authorization[0], out var authorization) ||
            (!string.Equals(authorization.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(authorization.Scheme, "DPoP", StringComparison.OrdinalIgnoreCase)) ||
            authorization.Parameter is not { Length: > 0 and <= 16384 } token ||
            !token.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.' or '~' or '+' or '/' or '='))
        {
            return null;
        }

        return new(authorization.Scheme, token);
    }
}
