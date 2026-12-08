namespace IdentityServer.Domain.ClientRegistry;

public sealed record ApiResource(Guid ResourceId, Guid TenantId, string Name, string TokenPolicy)
{
    public bool RequireDPoP { get; init; }
}
