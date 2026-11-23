using IdentityServer.Domain.Tenants;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<TenantRecord> Tenants => Set<TenantRecord>();
    public DbSet<EmailDomainMapping> EmailDomains => Set<EmailDomainMapping>();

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

        var domains = modelBuilder.Entity<EmailDomainMapping>();
        domains.HasKey(mapping => mapping.MappingId);
        domains.Property(mapping => mapping.MappingId).ValueGeneratedNever();
        domains.Property(mapping => mapping.Domain).HasMaxLength(253);
        domains.HasIndex(mapping => new { mapping.Domain, mapping.TenantId }).IsUnique();
        domains.HasOne<TenantRecord>().WithMany().HasForeignKey(mapping => mapping.TenantId);
    }
}
