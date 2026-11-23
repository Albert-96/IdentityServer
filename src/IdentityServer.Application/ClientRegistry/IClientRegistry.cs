namespace IdentityServer.Application.ClientRegistry;

public record ClientPolicy(
    Guid ApplicationId, Guid TenantId, string ClientId, string? DisplayName, bool FirstParty,
    IReadOnlyList<string> RedirectUris, IReadOnlyList<string> PostLogoutRedirectUris,
    IReadOnlyList<string> Grants, IReadOnlyList<string> Scopes);

public record ConfidentialClientRegistration(
    Guid TenantId, string ClientId, string DisplayName,
    IReadOnlyList<Uri> RedirectUris, IReadOnlyList<Uri> PostLogoutRedirectUris,
    IReadOnlyList<string> Scopes);

public record RegisteredConfidentialClient(Guid ApplicationId, string ClientId, string Secret);

public interface IClientRegistry
{
    Task<ClientPolicy?> FindAsync(Guid tenantId, string clientId, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, string>> ReadScopeAudiencesAsync(Guid tenantId, string[] scopes, CancellationToken cancellationToken);
    Task<RegisteredConfidentialClient?> TryRegisterAsync(ConfidentialClientRegistration registration, CancellationToken cancellationToken);
}
