using System.Text.Json.Serialization;

namespace IdentityServer.Application.ClientRegistry;

public record ClientPolicy(
    Guid ApplicationId, Guid TenantId, string ClientId, string? DisplayName, bool FirstParty,
    IReadOnlyList<string> RedirectUris, IReadOnlyList<string> PostLogoutRedirectUris,
    IReadOnlyList<string> Grants, IReadOnlyList<string> Scopes, bool RequireDPoP = false)
{
    public bool ScopeConsentRequired { get; init; }
}

public record ConfidentialClientRegistration(
    Guid TenantId, string ClientId, string DisplayName,
    IReadOnlyList<Uri> RedirectUris, IReadOnlyList<Uri> PostLogoutRedirectUris,
    IReadOnlyList<string> Scopes, string Grant = "authorization_code", string Profile = "web", bool RequireDPoP = false,
    bool AllowPushedAuthorization = false, bool AllowTokenExchange = false, ClientAssertionKey? AssertionKey = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ClientAssertionKey(string KeyId, string Modulus, string Exponent);

public interface IClientAssertionReplayStore
{
    Task<bool> ReserveAsync(Guid tenantId, string clientId, string assertionId, TimeSpan lifetime,
        CancellationToken cancellationToken);
}

public record RegisteredConfidentialClient(Guid ApplicationId, string ClientId, string? Secret);

public interface IClientRegistry
{
    Task<ClientPolicy?> FindAsync(Guid tenantId, string clientId, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, string>> ReadScopeAudiencesAsync(Guid tenantId, string[] scopes, CancellationToken cancellationToken);
    Task<bool> RequiresScopeConsentAsync(Guid tenantId, string[] scopes, CancellationToken cancellationToken) =>
        Task.FromResult(false);
    Task<RegisteredConfidentialClient?> TryRegisterAsync(ConfidentialClientRegistration registration, CancellationToken cancellationToken);
    Task<bool> TryReplaceAsync(ConfidentialClientRegistration registration, string expectedVersion, CancellationToken cancellationToken)
        => Task.FromResult(false);
    Task<bool> TryRemoveAsync(Guid tenantId, string clientId, string expectedVersion, CancellationToken cancellationToken)
        => Task.FromResult(false);
}
