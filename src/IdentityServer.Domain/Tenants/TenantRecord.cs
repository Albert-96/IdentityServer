namespace IdentityServer.Domain.Tenants;

public enum TenantStatus { Active, Suspended }
public enum IsolationTier { Pooled, Dedicated }

public sealed record TenantRecord(
    Guid TenantId, string Slug, string DisplayName, TenantStatus Status,
    IsolationTier IsolationTier, string? Region, string ConnectionReference);

public sealed record EmailDomainMapping(Guid MappingId, Guid TenantId, string Domain);
