using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Tenants;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed partial class TenantDbContext
{
    public DbSet<TenantWriteFence> WriteFences => Set<TenantWriteFence>();
    public DbSet<AdministrativeAuditHandoff> AdministrativeAudit => Set<AdministrativeAuditHandoff>();
    public DbSet<TenantApiReplay> TenantApiReplays => Set<TenantApiReplay>();

    private void ConfigureTenantAdminModel(ModelBuilder model)
    {
        var fence = model.Entity<TenantWriteFence>();
        fence.HasKey(row => row.TenantId);
        fence.Property(row => row.TenantId).ValueGeneratedNever();
        fence.Property(row => row.VerificationDigest).HasMaxLength(64);
        fence.Property(row => row.Version).IsRowVersion();
        fence.HasQueryFilter(row => row.TenantId == CurrentTenantId);

        var audit = model.Entity<AdministrativeAuditHandoff>();
        audit.HasKey(row => new { row.TenantId, row.EventId });
        audit.Property(row => row.SafePayload).HasMaxLength(4096);
        audit.Property(row => row.Version).IsRowVersion();
        audit.HasIndex(row => new { row.TenantId, row.DeliveredAt, row.RetryAfter });
        audit.HasQueryFilter(row => row.TenantId == CurrentTenantId);

        var replay = model.Entity<TenantApiReplay>();
        replay.HasKey(row => new { row.TenantId, row.OperationKey });
        replay.Property(row => row.OperationKey).HasMaxLength(64);
        replay.Property(row => row.RequestDigest).HasMaxLength(64);
        replay.Property(row => row.ProtectedResponse).HasMaxLength(4096);
        replay.HasIndex(row => new { row.TenantId, row.ExpiresAt });
        replay.HasQueryFilter(row => row.TenantId == CurrentTenantId);
    }
}
