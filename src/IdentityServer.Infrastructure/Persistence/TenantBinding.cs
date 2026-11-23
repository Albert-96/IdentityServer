namespace IdentityServer.Infrastructure.Persistence;

/// <summary>A single, authoritative route for one request scope.</summary>
public sealed class TenantBinding
{
    public Guid? TenantId { get; private set; }
    public string? ConnectionString { get; private set; }

    public void Bind(Guid tenantId, string connectionString)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A resolved tenant is required.", nameof(tenantId));
        }

        ArgumentException.ThrowIfNullOrEmpty(connectionString);
        if (TenantId is not null)
        {
            if (TenantId != tenantId || !string.Equals(ConnectionString, connectionString, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The tenant route cannot be changed within a single scope.");
            }

            return;
        }

        TenantId = tenantId;
        ConnectionString = connectionString;
    }
}
