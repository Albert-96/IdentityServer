using IdentityServer.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed partial class TenantDbContext
{
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<TenantIdentityProvider> IdentityProviders => Set<TenantIdentityProvider>();
    public DbSet<UserLogin> UserLogins => Set<UserLogin>();
    public DbSet<Authenticator> Authenticators => Set<Authenticator>();
    public DbSet<AccountProof> AccountProofs => Set<AccountProof>();
    public DbSet<RecoveryOperation> RecoveryOperations => Set<RecoveryOperation>();
    public DbSet<PrivacyRequest> PrivacyRequests => Set<PrivacyRequest>();
    public DbSet<PrivacyArtifact> PrivacyArtifacts => Set<PrivacyArtifact>();

    private void ConfigureAccountModel(ModelBuilder model)
    {
        var invitations = model.Entity<Invitation>();
        invitations.HasKey(value => new { value.TenantId, value.InvitationId });
        invitations.Property(value => value.InviteeEmail).HasMaxLength(254);
        invitations.Property(value => value.ProofVerifier).HasMaxLength(512);
        invitations.HasIndex(value => new { value.TenantId, value.PendingUserId }).IsUnique();
        invitations.HasIndex(value => new { value.TenantId, value.Status, value.ExpiresAt });
        invitations.HasOne<TenantUser>().WithMany().HasForeignKey(value => new { value.TenantId, value.PendingUserId })
            .OnDelete(DeleteBehavior.NoAction);
        invitations.HasOne<TenantUser>().WithMany().HasForeignKey(value => new { value.TenantId, value.RedeemedUserId })
            .OnDelete(DeleteBehavior.NoAction);
        invitations.HasOne<TenantUser>().WithMany().HasForeignKey(value => new { value.TenantId, value.CreatedByUserId })
            .OnDelete(DeleteBehavior.NoAction);
        invitations.HasQueryFilter(value => value.TenantId == CurrentTenantId);

        var providers = model.Entity<TenantIdentityProvider>();
        providers.HasKey(value => new { value.TenantId, value.ProviderId });
        providers.Property(value => value.Authority).HasMaxLength(512).UseCollation("Latin1_General_100_BIN2");
        providers.Property(value => value.ClientId).HasMaxLength(256);
        providers.Property(value => value.DisplayName).HasMaxLength(200);
        providers.Property(value => value.SecretReference).HasMaxLength(512);
        providers.Property(value => value.ClaimMapping).HasMaxLength(512);
        providers.Property(value => value.Revision).IsConcurrencyToken();
        providers.HasQueryFilter(value => value.TenantId == CurrentTenantId);

        var logins = model.Entity<UserLogin>();
        logins.HasKey(value => new { value.TenantId, value.LoginId });
        logins.Property(value => value.ValidatedIssuer).HasMaxLength(512).UseCollation("Latin1_General_100_BIN2");
        logins.Property(value => value.ExternalSubject).HasMaxLength(255).UseCollation("Latin1_General_100_BIN2");
        logins.HasIndex(value => new { value.TenantId, value.ValidatedIssuer, value.ExternalSubject }).IsUnique();
        logins.HasOne<TenantUser>().WithMany().HasForeignKey(value => new { value.TenantId, value.UserId });
        logins.HasOne<TenantIdentityProvider>().WithMany().HasForeignKey(value => new { value.TenantId, value.ProviderId })
            .OnDelete(DeleteBehavior.NoAction);
        logins.HasQueryFilter(value => value.TenantId == CurrentTenantId);

        var factors = model.Entity<Authenticator>();
        factors.HasKey(value => new { value.TenantId, value.AuthenticatorId });
        factors.Property(value => value.CredentialId).HasMaxLength(1023);
        factors.HasIndex(value => new { value.TenantId, value.CredentialId }).IsUnique();
        factors.HasIndex(value => new { value.TenantId, value.UserId, value.Method, value.Status });
        factors.HasOne<TenantUser>().WithMany().HasForeignKey(value => new { value.TenantId, value.UserId });
        factors.HasQueryFilter(value => value.TenantId == CurrentTenantId);

        var proofs = model.Entity<AccountProof>();
        proofs.HasKey(value => new { value.TenantId, value.UserId, value.OperationId, value.Purpose });
        proofs.Property(value => value.DestinationBinding).HasMaxLength(512);
        proofs.Property(value => value.ProofVerifier).HasMaxLength(512);
        proofs.HasIndex(value => new { value.TenantId, value.UserId, value.Purpose, value.Status, value.ExpiresAt });
        proofs.HasOne<TenantUser>().WithMany().HasForeignKey(value => new { value.TenantId, value.UserId });
        proofs.HasQueryFilter(value => value.TenantId == CurrentTenantId);

        var recovery = model.Entity<RecoveryOperation>();
        recovery.HasKey(value => new { value.TenantId, value.OperationId });
        recovery.Property(value => value.StatusVerifier).HasMaxLength(512);
        recovery.HasIndex(value => new { value.TenantId, value.Status, value.LeaseUntil, value.ExpiresAt });
        recovery.HasOne<TenantUser>().WithMany().HasForeignKey(value => new { value.TenantId, value.UserId });
        recovery.HasQueryFilter(value => value.TenantId == CurrentTenantId);

        // A verified request and its receipt can survive removal of the account.
        var requests = model.Entity<PrivacyRequest>();
        requests.HasKey(value => new { value.TenantId, value.RequestId });
        requests.Property(value => value.PolicyRevision).HasMaxLength(128);
        requests.HasIndex(value => new { value.TenantId, value.SubjectId, value.RequestId });
        requests.HasIndex(value => new { value.TenantId, value.Status, value.LeaseUntil });
        requests.HasQueryFilter(value => value.TenantId == CurrentTenantId);

        var artifacts = model.Entity<PrivacyArtifact>();
        artifacts.HasKey(value => new { value.TenantId, value.ArtifactId });
        artifacts.Property(value => value.PrivateStorageReference).HasMaxLength(512);
        artifacts.HasIndex(value => new { value.TenantId, value.RequestId, value.Kind }).IsUnique();
        artifacts.HasIndex(value => new { value.TenantId, value.DeletionStatus, value.ExpiresAt });
        artifacts.HasOne<PrivacyRequest>().WithMany().HasForeignKey(value => new { value.TenantId, value.RequestId });
        artifacts.HasQueryFilter(value => value.TenantId == CurrentTenantId);
    }
}
