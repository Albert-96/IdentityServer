using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Tenants;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.U4.IntegrationTests;

public sealed class TenantAdministrativeModelTests
{
    [Fact]
    public void CatalogUsesUniqueOperationsAndOptimisticRouteVersions()
    {
        using var context = new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>()
            .UseSqlServer("Server=localhost;Database=UnusedModelOnly").Options);
        var tenant = context.Model.FindEntityType(typeof(TenantRecord))!;
        var operation = context.Model.FindEntityType(typeof(TenantLifecycleOperation))!;

        Assert.True(tenant.FindProperty(nameof(TenantRecord.AdmissionGeneration))!.IsConcurrencyToken);
        Assert.True(operation.FindProperty(nameof(TenantLifecycleOperation.Version))!.IsConcurrencyToken);
        Assert.Equal(nameof(TenantLifecycleOperation.OperationId), Assert.Single(operation.FindPrimaryKey()!.Properties).Name);
        Assert.Equal(typeof(TenantRecord), Assert.Single(operation.GetForeignKeys()).PrincipalEntityType.ClrType);
    }

    [Fact]
    public void TenantModelScopesEvidenceAndFencesEveryTenantIndependently()
    {
        using var context = new TenantDbContext(new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer("Server=localhost;Database=UnusedModelOnly").Options, new TenantBinding());
        var fence = context.Model.FindEntityType(typeof(TenantWriteFence))!;
        var audit = context.Model.FindEntityType(typeof(AdministrativeAuditHandoff))!;

        Assert.True(fence.FindProperty(nameof(TenantWriteFence.Version))!.IsConcurrencyToken);
        Assert.Equal(nameof(TenantWriteFence.TenantId), Assert.Single(fence.FindPrimaryKey()!.Properties).Name);
        Assert.Equal(new[] { nameof(AdministrativeAuditHandoff.TenantId), nameof(AdministrativeAuditHandoff.EventId) },
            audit.FindPrimaryKey()!.Properties.Select(property => property.Name));
        Assert.Contains("[AdministrativeAudit]", context.AdministrativeAudit.ToQueryString(), StringComparison.Ordinal);
        Assert.Contains("WHERE", context.AdministrativeAudit.ToQueryString(), StringComparison.Ordinal);
    }
}
