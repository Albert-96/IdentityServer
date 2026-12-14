using IdentityServer.Application.AdminPermissions;
using IdentityServer.Domain.Authorization;
using Microsoft.AspNetCore.WebUtilities;

namespace IdentityServer.Application.ClientRegistry;

public sealed record RegisterClientInput(
    string ClientId, string DisplayName, string[] RedirectUris, string[] PostLogoutRedirectUris,
    string Grant, string[] Scopes, string Profile = "web", bool RequireDPoP = false, bool AllowPushedAuthorization = false,
    bool AllowTokenExchange = false, ClientAssertionKey? AssertionKey = null);

public enum RegistrationStatus { Registered, Forbidden, Invalid, Conflict }

public sealed record RegistrationResult(
    RegistrationStatus Status, RegisteredConfidentialClient? Client = null,
    IReadOnlyDictionary<string, string>? Errors = null);

public sealed class RegisterClient(RegistrationPermission permission, IClientRegistry clients)
{
    public async Task<RegistrationResult> ExecuteAsync(
        Guid tenantId, Guid actorId, SharedSession? session, RegisterClientInput input, CancellationToken cancellationToken)
    {
        if (!await permission.CanRegisterAsync(tenantId, actorId, session, cancellationToken))
        {
            return new RegistrationResult(RegistrationStatus.Forbidden);
        }

        var errors = await ValidateAsync(tenantId, input, cancellationToken);

        if (errors.Count != 0)
        {
            return new RegistrationResult(RegistrationStatus.Invalid, Errors: errors);
        }

        var registered = await clients.TryRegisterAsync(ToRegistration(tenantId, input), cancellationToken);
        return registered is null
            ? new RegistrationResult(RegistrationStatus.Conflict)
            : new RegistrationResult(RegistrationStatus.Registered, registered);
    }

    public static ConfidentialClientRegistration ToRegistration(Guid tenantId, RegisterClientInput input) =>
        new(tenantId, input.ClientId, input.DisplayName,
            input.RedirectUris.Select(static uri => new Uri(uri)).ToArray(),
            input.PostLogoutRedirectUris.Select(static uri => new Uri(uri)).ToArray(), input.Scopes, input.Grant, input.Profile,
            input.RequireDPoP, input.AllowPushedAuthorization, input.AllowTokenExchange, input.AssertionKey);

    public async Task<IReadOnlyDictionary<string, string>> ValidateAsync(Guid tenantId, RegisterClientInput input,
        CancellationToken cancellationToken)
    {
        var errors = Validate(input);
        if (errors.Count == 0)
        {
            var resourceScopes = input.Scopes.Where(scope => scope is not ("openid" or "offline_access")).ToArray();
            var resources = await clients.ReadScopeAudiencesAsync(tenantId, resourceScopes, cancellationToken);
            if (resourceScopes.Any(scope => !resources.ContainsKey(scope)))
            {
                errors["scopes"] = "Select scopes that belong to this organization.";
            }
        }

        return errors;
    }

    private static Dictionary<string, string> Validate(RegisterClientInput input)
    {
        var errors = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(input.ClientId) || input.ClientId.Length > 100 ||
            !input.ClientId.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'))
        {
            errors["clientId"] = "Enter a client ID with letters, numbers, dots, hyphens, or underscores.";
        }

        if (string.IsNullOrWhiteSpace(input.DisplayName) || input.DisplayName.Length > 160)
        {
            errors["displayName"] = "Enter a display name of up to 160 characters.";
        }

        var service = input.Profile == "service";
        var device = input.Profile == "device";
        var callbackFree = service || device;
        if (callbackFree ? input.RedirectUris is not { Length: 0 } :
            input.RedirectUris is not { Length: > 0 and <= 10 } || input.RedirectUris.Any(uri => !IsExactHttpsUri(uri)))
        {
            errors["redirectUris"] = callbackFree ? "This client profile requires an empty callback list." :
                "Enter one to ten exact HTTPS sign-in callback URLs.";
        }

        if (callbackFree ? input.PostLogoutRedirectUris is not { Length: 0 } :
            input.PostLogoutRedirectUris is not { Length: <= 10 } || input.PostLogoutRedirectUris.Any(uri => !IsExactHttpsUri(uri)))
        {
            errors["postLogoutRedirectUris"] = callbackFree ? "This client profile requires an empty post-logout callback list." :
                "Enter up to ten exact HTTPS post-logout callback URLs.";
        }

        if (input.Profile is not ("web" or "spa" or "mobile" or "service" or "device"))
        {
            errors["profile"] = "Choose a supported client profile.";
        }

        var expectedGrant = device ? "urn:ietf:params:oauth:grant-type:device_code" :
            service ? "client_credentials" : "authorization_code";
        if (input.Grant != expectedGrant)
        {
            errors["grant"] = "Choose the grant for this client profile.";
        }

        if (callbackFree && input.AllowPushedAuthorization)
        {
            errors["allowPushedAuthorization"] = "Pushed authorization requires an authorization code client.";
        }

        if (!service && input.AllowTokenExchange)
        {
            errors["allowTokenExchange"] = "Token exchange requires a confidential service client.";
        }

        if (input.AssertionKey is { } assertionKey &&
            (input.Profile is not ("web" or "service") || !IsValidAssertionKey(assertionKey)))
        {
            errors["assertionKey"] = "Provide a public RSA assertion key with a unique key ID for a confidential client.";
        }

        if (input.Scopes is not { Length: > 0 and <= 20 } ||
            (service ? input.Scopes.Contains("openid") || input.Scopes.Contains("offline_access") : !input.Scopes.Contains("openid")) ||
            device && input.Scopes.Contains("offline_access") ||
            input.Scopes.Any(scope => string.IsNullOrEmpty(scope) || scope.Length > 128 || scope.Any(char.IsWhiteSpace)))
        {
            errors["scopes"] = service ? "Select approved service scopes." : "Select openid and the approved scopes for this client.";
        }

        return errors;
    }

    public static bool IsExactHttpsUri(string? value) =>
        value is { Length: > 0 and <= 2048 } &&
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.Fragment == "" && uri.UserInfo == "" &&
        string.Equals(uri.AbsoluteUri, value, StringComparison.Ordinal);

    private static bool IsValidAssertionKey(ClientAssertionKey key)
    {
        if (key.KeyId is not { Length: > 0 and <= 100 } ||
            !key.KeyId.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.') ||
            key.Modulus is not { Length: >= 342 and <= 683 } || key.Exponent != "AQAB")
        {
            return false;
        }

        try
        {
            var modulus = WebEncoders.Base64UrlDecode(key.Modulus);
            return modulus.Length is >= 256 and <= 512 && modulus[0] >= 128 && (modulus[^1] & 1) != 0 &&
                WebEncoders.Base64UrlEncode(modulus) == key.Modulus;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
