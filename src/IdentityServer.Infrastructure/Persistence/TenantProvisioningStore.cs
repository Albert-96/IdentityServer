using System.Data;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Identity;
using IdentityServer.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class TenantProvisioningStore(CatalogDbContext catalog, TenantBinding binding, TenantOperationLease lease,
    IConfiguration configuration, IServiceProvider services, TimeProvider clock)
{
    public async Task<TenantRecord?> ProvisionPooledAsync(Guid operationId, string slug, string name,
        string initialAdministratorEmail, AdministrativeActor actor, CancellationToken cancellationToken)
    {
        var normalizedEmail = AccountPolicies.NormalizeEmail(initialAdministratorEmail);
        var pooled = configuration.GetConnectionString("Pooled");
        if (operationId == Guid.Empty || !IsSlug(slug) || name is not { Length: > 0 and <= 160 } ||
            normalizedEmail is null || string.IsNullOrWhiteSpace(pooled))
        {
            return null;
        }

        var reserved = await ReserveAsync(operationId, slug, name, cancellationToken);
        if (reserved is not { } tenant || !await lease.AcquireAsync(tenant.TenantId, true, cancellationToken))
        {
            return null;
        }

        binding.Bind(tenant.TenantId, pooled);
        var database = services.GetRequiredService<TenantDbContext>();
        var invitation = await database.Invitations.SingleOrDefaultAsync(row =>
            row.TenantId == tenant.TenantId && row.InvitationId == operationId, cancellationToken);
        if (invitation is null)
        {
            if (tenant.Status != TenantStatus.Provisioning)
            {
                return null;
            }

            var activation = services.GetRequiredService<AccountActivation>();
            var result = await activation.CreateInvitationAsync(tenant.TenantId, operationId, normalizedEmail, cancellationToken);
            if (result.Status != ActivationStatus.Complete)
            {
                return null;
            }

            invitation = await database.Invitations.SingleAsync(row =>
                row.TenantId == tenant.TenantId && row.InvitationId == operationId, cancellationToken);
        }

        if (!string.Equals(invitation.InviteeEmail, normalizedEmail, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (tenant.Status == TenantStatus.Active)
        {
            return tenant;
        }

        await EnsureInitialMembersAsync(database, tenant.TenantId, operationId, invitation.PendingUserId, cancellationToken);
        var operation = await catalog.LifecycleOperations.SingleAsync(row => row.OperationId == operationId, cancellationToken);
        operation.Phase = TenantOperationPhase.Completed;
        catalog.AdministrativeAudit.Add(AdministrativeAudit.TenantEvent(
            tenant.TenantId, operationId, actor, AuditAction.Create, clock.GetUtcNow()));
        var active = tenant with { Status = TenantStatus.Active };
        catalog.Entry(tenant).CurrentValues.SetValues(active);
        await catalog.SaveChangesAsync(cancellationToken);
        return active;
    }

    private async Task<TenantRecord?> ReserveAsync(Guid operationId, string slug, string name,
        CancellationToken cancellationToken)
    {
        await using var transaction = await catalog.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var prior = await catalog.LifecycleOperations.FindAsync([operationId], cancellationToken);
        if (prior is not null)
        {
            if (prior.Kind != TenantOperationKind.Provision)
            {
                return null;
            }

            return await catalog.Tenants.SingleOrDefaultAsync(tenant =>
                tenant.TenantId == prior.TenantId && tenant.Slug == slug && tenant.DisplayName == name &&
                (tenant.Status == TenantStatus.Provisioning || tenant.Status == TenantStatus.Active), cancellationToken);
        }

        if (await catalog.Tenants.AnyAsync(tenant => tenant.Slug == slug, cancellationToken))
        {
            return null;
        }

        var tenant = new TenantRecord(Guid.NewGuid(), slug, name, TenantStatus.Provisioning, IsolationTier.Pooled, null, "Pooled");
        catalog.Tenants.Add(tenant);
        catalog.LifecycleOperations.Add(new TenantLifecycleOperation
        {
            OperationId = operationId,
            TenantId = tenant.TenantId,
            Kind = TenantOperationKind.Provision,
            Phase = TenantOperationPhase.Approved,
            TargetRoute = tenant.ConnectionReference,
        });
        await catalog.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return tenant;
    }

    private static async Task EnsureInitialMembersAsync(TenantDbContext database, Guid tenantId, Guid operationId,
        Guid firstAdmin, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        if (!await database.AdminRoleGrants.AnyAsync(grant => grant.TenantScope == tenantId &&
            grant.PrincipalId == firstAdmin && grant.Role == AdminRoleGrant.TenantAdmin, cancellationToken))
        {
            database.AdminRoleGrants.Add(new AdminRoleGrant(
                AccountProofProtection.StableIdentity(operationId, "first-tenant-administrator"), firstAdmin, tenantId,
                AdminRoleGrant.TenantAdmin, [AdminRoleGrant.RegisterClient, AdminRoleGrant.ManageClientCredentials,
                    AdminRoleGrant.ManageAccounts, AdminRoleGrant.ManageProviders, AdminRoleGrant.ManageConsents,
                    AdminRoleGrant.DelegateTenantRoles]));
        }

        if (!await database.Users.AnyAsync(user => user.TenantId == tenantId &&
            user.AccountKind == AccountKind.PlatformSupport, cancellationToken))
        {
            var subject = AccountProofProtection.StableIdentity(tenantId, "platform-support");
            database.Users.Add(new TenantUser(tenantId, subject, $"support-{subject:N}@internal.invalid",
                $"PLATFORM-SUPPORT-{subject:N}", UserStatus.Active, AccountKind.PlatformSupport, null));
        }

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static bool IsSlug(string value) => value is { Length: > 0 and <= 63 } && value[0] != '-' && value[^1] != '-' &&
        value.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
}
