using System.Security.Claims;
using System.Text.Json;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.Application.Authorization;

public sealed record ResourceTokenPolicy(
    Guid TenantId, string Audience, string RequiredScope, OAuthSubjectKind SubjectKind, bool RequireDPoP = false);

public sealed class ResourceTokenAuthorization(DPoPProofValidator proofValidator)
{
    // The API authenticates the access token before calling this method and supplies its trusted public request URI.
    public async Task<bool> AllowsAsync(ClaimsPrincipal principal, ResourceTokenPolicy policy,
        string tokenScheme, string token, string? proof, string method, Uri? trustedRequestUri, CancellationToken cancellationToken)
    {
        if (principal.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(Claim(principal, "tenant_id"), out var tenantId) || tenantId != policy.TenantId ||
            !principal.HasClaim("aud", policy.Audience) ||
            !principal.FindAll("scope").Any(scope => scope.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Contains(policy.RequiredScope, StringComparer.Ordinal)) ||
            !HasSubjectKind(principal, policy.SubjectKind))
        {
            return false;
        }

        return await AllowsPresentationAsync(principal, policy.RequireDPoP, tokenScheme, token, proof, method,
            trustedRequestUri, cancellationToken);
    }

    public async Task<bool> AllowsPresentationAsync(ClaimsPrincipal principal, bool requireDPoP,
        string tokenScheme, string token, string? proof, string method, Uri? trustedRequestUri, CancellationToken cancellationToken)
    {
        var confirmation = principal.FindAll("cnf").ToArray();
        if (confirmation.Length == 0)
        {
            return !requireDPoP && string.Equals(tokenScheme, "Bearer", StringComparison.OrdinalIgnoreCase);
        }

        if (confirmation is not [var value] || trustedRequestUri is null || string.IsNullOrEmpty(token) ||
            string.IsNullOrEmpty(proof) || !string.Equals(tokenScheme, "DPoP", StringComparison.OrdinalIgnoreCase) ||
            ReadThumbprint(value.Value) is not { } thumbprint)
        {
            return false;
        }

        return await proofValidator.ValidateAsync(proof, method, trustedRequestUri, token, thumbprint, cancellationToken) is not null;
    }

    public static bool TryReadProofBinding(ClaimsPrincipal principal, out string? thumbprint)
    {
        thumbprint = null;
        var confirmation = principal.FindAll("cnf").ToArray();
        return confirmation.Length == 0 || confirmation is [var value] &&
            (thumbprint = ReadThumbprint(value.Value)) is not null;
    }

    public static bool TryReadSupportActor(ClaimsPrincipal principal, out Guid actor)
    {
        actor = Guid.Empty;
        if (Claim(principal, "act") is not { Length: > 0 and <= 128 } json)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.EnumerateObject().ToArray() is [var property] &&
                property.NameEquals("sub") && property.Value.ValueKind == JsonValueKind.String &&
                Guid.TryParseExact(property.Value.GetString(), "D", out actor) && actor != Guid.Empty;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool HasSubjectKind(ClaimsPrincipal principal, OAuthSubjectKind expected)
    {
        var kind = Claim(principal, "subject_kind");
        var subject = Claim(principal, "sub");
        return expected switch
        {
            OAuthSubjectKind.Service => kind == "service" && subject is not null &&
                subject.StartsWith("client:", StringComparison.Ordinal) && Guid.TryParse(subject.AsSpan(7), out _),
            OAuthSubjectKind.User => kind == "user" && Guid.TryParse(subject, out _),
            OAuthSubjectKind.Support => kind == "support" && Guid.TryParse(subject, out var localSupport) &&
                localSupport != Guid.Empty && TryReadSupportActor(principal, out _),
            _ => false,
        };
    }

    private static string? Claim(ClaimsPrincipal principal, string name) =>
        principal.FindAll(name).ToArray() is [var claim] ? claim.Value : null;

    private static string? ReadThumbprint(string json)
    {
        if (json.Length > 512)
        {
            return null;
        }

        try
        {
            using var value = JsonDocument.Parse(json);
            return value.RootElement.ValueKind == JsonValueKind.Object &&
                value.RootElement.EnumerateObject().ToArray() is [var property] &&
                property.NameEquals("jkt") && property.Value.ValueKind == JsonValueKind.String
                ? property.Value.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
