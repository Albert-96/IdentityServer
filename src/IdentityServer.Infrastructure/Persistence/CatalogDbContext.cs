using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Tenants;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<TenantRecord> Tenants => Set<TenantRecord>();
    public DbSet<EmailDomainMapping> EmailDomains => Set<EmailDomainMapping>();
    public DbSet<TenantLifecycleOperation> LifecycleOperations => Set<TenantLifecycleOperation>();
    public DbSet<EmployeeSupportRequest> EmployeeSupportRequests => Set<EmployeeSupportRequest>();
    public DbSet<AdministrativeAuditHandoff> AdministrativeAudit => Set<AdministrativeAuditHandoff>();
    public DbSet<AuditSpoolRecord> AuditSpool => Set<AuditSpoolRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var tenants = modelBuilder.Entity<TenantRecord>();
        tenants.HasKey(tenant => tenant.TenantId);
        tenants.Property(tenant => tenant.TenantId).ValueGeneratedNever();
        tenants.Property(tenant => tenant.Slug).HasMaxLength(63);
        tenants.Property(tenant => tenant.DisplayName).HasMaxLength(160);
        tenants.Property(tenant => tenant.Region).HasMaxLength(32);
        tenants.Property(tenant => tenant.ConnectionReference).HasMaxLength(128);
        tenants.HasIndex(tenant => tenant.Slug).IsUnique();
        tenants.Property(tenant => tenant.AdmissionGeneration).HasDefaultValue(0L).IsConcurrencyToken();

        var operations = modelBuilder.Entity<TenantLifecycleOperation>();
        operations.HasKey(row => row.OperationId);
        operations.Property(row => row.SourceRoute).HasMaxLength(128);
        operations.Property(row => row.TargetRoute).HasMaxLength(128);
        operations.Property(row => row.VerificationDigest).HasMaxLength(64);
        operations.Property(row => row.Version).IsRowVersion();
        operations.HasIndex(row => new { row.TenantId, row.Phase });
        operations.HasOne<TenantRecord>().WithMany().HasForeignKey(row => row.TenantId);

        var support = modelBuilder.Entity<EmployeeSupportRequest>();
        support.HasKey(row => row.RequestId);
        support.Property(row => row.Outcome).HasMaxLength(32);
        support.HasIndex(row => new { row.TargetTenantId, row.OccurredAt });

        var audit = modelBuilder.Entity<AdministrativeAuditHandoff>();
        audit.HasKey(row => new { row.TenantId, row.EventId });
        audit.Property(row => row.SafePayload).HasMaxLength(4096);
        audit.Property(row => row.Version).IsRowVersion();
        audit.HasIndex(row => new { row.DeliveredAt, row.RetryAfter });

        var spool = modelBuilder.Entity<AuditSpoolRecord>();
        spool.HasKey(row => row.EventId);
        spool.Property(row => row.EventId).ValueGeneratedNever();
        spool.Property(row => row.PayloadDigest).HasMaxLength(64);
        spool.Property(row => row.SafePayload).HasMaxLength(4096);
        spool.Property(row => row.Disposition).HasMaxLength(32);
        spool.HasIndex(row => new { row.State, row.ReceivedAt });

        var domains = modelBuilder.Entity<EmailDomainMapping>();
        domains.HasKey(mapping => mapping.MappingId);
        domains.Property(mapping => mapping.MappingId).ValueGeneratedNever();
        domains.Property(mapping => mapping.Domain).HasMaxLength(253);
        domains.HasIndex(mapping => new { mapping.Domain, mapping.TenantId }).IsUnique();
        domains.HasOne<TenantRecord>().WithMany().HasForeignKey(mapping => mapping.TenantId);
    }
}
