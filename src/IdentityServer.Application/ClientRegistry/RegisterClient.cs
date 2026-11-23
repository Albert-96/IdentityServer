using IdentityServer.Application.AdminPermissions;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.Application.ClientRegistry;

public sealed record RegisterClientInput(
    string ClientId, string DisplayName, string[] RedirectUris, string[] PostLogoutRedirectUris,
    string Grant, string[] Scopes);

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

        var errors = Validate(input);
        if (errors.Count == 0)
        {
            var resourceScopes = input.Scopes.Where(scope => scope != "openid").ToArray();
            var resources = await clients.ReadScopeAudiencesAsync(tenantId, resourceScopes, cancellationToken);
            if (resourceScopes.Any(scope => !resources.ContainsKey(scope)))
            {
                errors["scopes"] = "Select scopes that belong to this organization.";
            }
        }

        if (errors.Count != 0)
        {
            return new RegistrationResult(RegistrationStatus.Invalid, Errors: errors);
        }

        var registration = new ConfidentialClientRegistration(tenantId, input.ClientId, input.DisplayName,
            input.RedirectUris.Select(static uri => new Uri(uri)).ToArray(),
            input.PostLogoutRedirectUris.Select(static uri => new Uri(uri)).ToArray(), input.Scopes);
        var registered = await clients.TryRegisterAsync(registration, cancellationToken);
        return registered is null
            ? new RegistrationResult(RegistrationStatus.Conflict)
            : new RegistrationResult(RegistrationStatus.Registered, registered);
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

        if (input.RedirectUris is not { Length: > 0 and <= 10 } || input.RedirectUris.Any(uri => !IsExactHttpsUri(uri)))
        {
            errors["redirectUris"] = "Enter one to ten exact HTTPS sign-in callback URLs.";
        }

        if (input.PostLogoutRedirectUris is not { Length: <= 10 } || input.PostLogoutRedirectUris.Any(uri => !IsExactHttpsUri(uri)))
        {
            errors["postLogoutRedirectUris"] = "Enter up to ten exact HTTPS post-logout callback URLs.";
        }

        if (input.Grant != "authorization_code")
        {
            errors["grant"] = "Choose the authorization code grant.";
        }

        if (input.Scopes is not { Length: > 0 and <= 20 } || !input.Scopes.Contains("openid") ||
            input.Scopes.Any(scope => string.IsNullOrEmpty(scope) || scope.Length > 128 || scope.Any(char.IsWhiteSpace)))
        {
            errors["scopes"] = "Select openid and the approved scopes for this client.";
        }

        return errors;
    }

    public static bool IsExactHttpsUri(string? value) =>
        value is { Length: > 0 and <= 2048 } &&
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.Fragment == "" && uri.UserInfo == "" &&
        string.Equals(uri.AbsoluteUri, value, StringComparison.Ordinal);
}
