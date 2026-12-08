using IdentityServer.Application.ClientRegistry;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class TenantClientCredential
{
    public Guid TenantId { get; set; }
    public Guid ApplicationId { get; set; }
    public Guid CredentialId { get; set; }
    public Guid? OperationId { get; set; }
    public string? VerificationMaterial { get; set; }
    public ClientCredentialStatus Status { get; set; }
    public DateTimeOffset ActivatesAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }

    public void Revoke()
    {
        Status = ClientCredentialStatus.Revoked;
        VerificationMaterial = null;
        ExpiresAt = null;
    }
}

public sealed partial class TenantDbContext
{
    public DbSet<TenantClientCredential> ClientCredentials => Set<TenantClientCredential>();

    private void ConfigureClientCredentialModel(ModelBuilder model)
    {
        var credentials = model.Entity<TenantClientCredential>();
        credentials.HasKey(credential => new { credential.TenantId, credential.ApplicationId, credential.CredentialId });
        credentials.HasOne<TenantApplication>().WithMany()
            .HasForeignKey(credential => new { credential.TenantId, credential.ApplicationId })
            .HasPrincipalKey(application => new { application.TenantId, application.Id });
        credentials.Property(credential => credential.VerificationMaterial).HasMaxLength(1024);
        credentials.HasIndex(credential => new { credential.TenantId, credential.ApplicationId, credential.OperationId })
            .IsUnique().HasFilter("[OperationId] IS NOT NULL");
        credentials.HasIndex(credential => new { credential.TenantId, credential.ApplicationId, credential.Status });
        credentials.HasQueryFilter(credential => credential.TenantId == CurrentTenantId);
    }
}
