namespace IdentityServer.Application.Tenants;

public interface ITenantAdmissionGate
{
    Task<bool> CanAdmitAsync(Guid tenantId, CancellationToken cancellationToken);
}
