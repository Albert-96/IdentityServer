using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.ClientRegistry;
using IdentityServer.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed partial class TenantDbContext(DbContextOptions<TenantDbContext> options, TenantBinding binding) : DbContext(options)
{
    private Guid? CurrentTenantId => binding.TenantId;

    public DbSet<TenantUser> Users => Set<TenantUser>();
    public DbSet<AdminRoleGrant> AdminRoleGrants => Set<AdminRoleGrant>();
    public DbSet<ApiResource> ApiResources => Set<ApiResource>();
    public DbSet<TenantApplication> Applications => Set<TenantApplication>();
    public DbSet<TenantScope> Scopes => Set<TenantScope>();
    public DbSet<TenantGrant> Grants => Set<TenantGrant>();
    public DbSet<TenantToken> Tokens => Set<TenantToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.UseOpenIddict<TenantApplication, TenantGrant, TenantScope, TenantToken, Guid>();
        ConfigureApplicationModel(modelBuilder);
        ConfigureProtocolModel(modelBuilder);
        ConfigureClientCredentialModel(modelBuilder);
        ConfigureDeviceAuthorizationModel(modelBuilder);
        ConfigureAccountModel(modelBuilder);
        ConfigureTenantAdminModel(modelBuilder);
    }

    private void ConfigureApplicationModel(ModelBuilder model)
    {
        var users = model.Entity<TenantUser>();
        users.HasKey(user => new { user.TenantId, user.UserId });
        users.Property(user => user.Email).HasMaxLength(254);
        users.Property(user => user.UserName).HasMaxLength(254);
        users.Property(user => user.DisplayName).HasMaxLength(200);
        users.Property(user => user.CredentialReference).HasMaxLength(1024);
        users.Property<string>("NormalizedEmail").HasMaxLength(254)
            .HasComputedColumnSql("UPPER(LTRIM(RTRIM([Email])))", stored: true);
        users.Property(user => user.CredentialVersion).HasDefaultValue(0L);
        users.Property(user => user.FailedCredentialAttempts).HasDefaultValue(0);
        users.HasIndex(nameof(TenantUser.TenantId), "NormalizedEmail").IsUnique().HasFilter(null);
        users.HasIndex(user => new { user.TenantId, user.UserName }).IsUnique();
        users.HasQueryFilter(user => user.TenantId == CurrentTenantId);

        var grants = model.Entity<AdminRoleGrant>();
        grants.HasKey(grant => grant.RoleGrantId);
        grants.Property(grant => grant.Role).HasMaxLength(32);
        grants.HasIndex(grant => new { grant.TenantScope, grant.PrincipalId, grant.Role }).IsUnique();
        grants.HasOne<TenantUser>().WithMany()
            .HasForeignKey(grant => new { grant.TenantScope, grant.PrincipalId });
        grants.HasQueryFilter(grant => grant.TenantScope == CurrentTenantId);

        var resources = model.Entity<ApiResource>();
        resources.HasKey(resource => new { resource.TenantId, resource.ResourceId });
        resources.HasIndex(resource => new { resource.TenantId, resource.Name }).IsUnique();
        resources.Property(resource => resource.Name).HasMaxLength(200);
        resources.Property(resource => resource.DisplayName).HasMaxLength(200);
        resources.Property(resource => resource.TokenPolicy).HasMaxLength(32);
        resources.Property(resource => resource.RequireDPoP).HasDefaultValue(false);
        resources.HasQueryFilter(resource => resource.TenantId == CurrentTenantId);
    }

    private void ConfigureProtocolModel(ModelBuilder model)
    {
        var applications = model.Entity<TenantApplication>();
        applications.HasAlternateKey(application => new { application.TenantId, application.Id });
        applications.Metadata.RemoveIndex([applications.Property(application => application.ClientId).Metadata]);
        applications.HasIndex(application => new { application.TenantId, application.ClientId }).IsUnique();
        applications.Property(application => application.ClientId).UseCollation("Latin1_General_100_BIN2");
        applications.HasQueryFilter(application => application.TenantId == CurrentTenantId);

        var scopes = model.Entity<TenantScope>();
        scopes.Metadata.RemoveIndex([scopes.Property(scope => scope.Name).Metadata]);
        scopes.HasIndex(scope => new { scope.TenantId, scope.Name }).IsUnique();
        scopes.Property(scope => scope.Name).UseCollation("Latin1_General_100_BIN2");
        scopes.Property(scope => scope.AlwaysRequireConsent).HasDefaultValue(false);
        scopes.HasOne<ApiResource>().WithMany().HasForeignKey(scope => new { scope.TenantId, scope.ResourceId });
        scopes.HasQueryFilter(scope => scope.TenantId == CurrentTenantId);

        var grants = model.Entity<TenantGrant>();
        grants.HasAlternateKey(grant => new { grant.TenantId, grant.Id });
        grants.HasIndex(grant => new { grant.TenantId, grant.Subject });
        grants.HasOne<TenantUser>().WithMany().HasForeignKey(grant => new { grant.TenantId, grant.UserId });
        grants.HasOne(grant => grant.Application).WithMany(application => application.Authorizations)
            .HasForeignKey(nameof(TenantGrant.TenantId), "ApplicationId")
            .HasPrincipalKey(nameof(TenantApplication.TenantId), nameof(TenantApplication.Id));
        grants.HasQueryFilter(grant => grant.TenantId == CurrentTenantId);

        var tokens = model.Entity<TenantToken>();
        tokens.HasIndex(token => new { token.TenantId, token.Subject });
        tokens.HasIndex(token => new { token.TenantId, token.SessionId, token.CredentialVersion });
        tokens.HasOne(token => token.Application).WithMany(application => application.Tokens)
            .HasForeignKey(nameof(TenantToken.TenantId), "ApplicationId")
            .HasPrincipalKey(nameof(TenantApplication.TenantId), nameof(TenantApplication.Id));
        tokens.HasOne(token => token.Authorization).WithMany(grant => grant.Tokens)
            .HasForeignKey(nameof(TenantToken.TenantId), "AuthorizationId")
            .HasPrincipalKey(nameof(TenantGrant.TenantId), nameof(TenantGrant.Id));
        tokens.HasQueryFilter(token => token.TenantId == CurrentTenantId);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateTrackedTenants();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ValidateTrackedTenants();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ValidateTrackedTenants()
    {
        foreach (var entry in ChangeTracker.Entries().Where(entry =>
            entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            var tenantProperty = entry.Entity is AdminRoleGrant ? nameof(AdminRoleGrant.TenantScope) : nameof(TenantUser.TenantId);
            if (entry.Metadata.FindProperty(tenantProperty) is null ||
                entry.Property(tenantProperty).CurrentValue is not Guid tenantId ||
                CurrentTenantId != tenantId ||
                (entry.State != EntityState.Added && !Equals(entry.Property(tenantProperty).OriginalValue, tenantId)))
            {
                throw new InvalidOperationException("Tenant-owned changes require a matching, resolved tenant route.");
            }
        }
    }
}
