using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Tenants;

namespace IdentityServer.U1.Tests;

public sealed class TenantDiscoveryTests
{
    [Fact]
    public async Task ValidHintPrecedesEmailAndOrganizationCode()
    {
        var useCase = new TenantDiscovery(new FixtureCatalog { Unavailable = true });
        Assert.Equal(FixtureCatalog.Tenant, await useCase.ResolveAsync(" SAMPLE ", "user@example.test", "unknown", default));
    }

    [Fact]
    public async Task UniqueActiveDomainResolvesOrganization()
    {
        var useCase = new TenantDiscovery(new FixtureCatalog());
        Assert.Equal(FixtureCatalog.Tenant, await useCase.ResolveAsync(null, "user@EXAMPLE.TEST", null, default));
    }

    [Fact]
    public async Task AmbiguousDomainFallsBackToOrganizationCode()
    {
        var useCase = new TenantDiscovery(new FixtureCatalog
        {
            DomainMatches = [FixtureCatalog.Tenant, FixtureCatalog.Tenant with { TenantId = Guid.NewGuid(), Slug = "other" }],
        });
        Assert.Null(await useCase.ResolveAsync(null, "user@example.test", null, default));
        Assert.Equal(FixtureCatalog.Tenant, await useCase.ResolveAsync(null, "user@example.test", "sample", default));
    }

    [Fact]
    public async Task UnknownOrganizationCodeRemainsUnresolved()
    {
        var useCase = new TenantDiscovery(new FixtureCatalog());
        Assert.Null(await useCase.ResolveAsync(null, "user@unknown.test", "unknown", default));
    }

    [Fact]
    public async Task SuspendedTenantIsUnavailable()
    {
        var useCase = new TenantDiscovery(new FixtureCatalog { SlugMatch = FixtureCatalog.Tenant with { Status = TenantStatus.Suspended } });
        Assert.Null(await useCase.ResolveAsync("sample", null, null, default));
    }

    [Fact]
    public async Task CatalogFailurePreventsTenantSelection()
    {
        var useCase = new TenantDiscovery(new FixtureCatalog { Unavailable = true });
        await Assert.ThrowsAsync<InvalidOperationException>(() => useCase.ResolveAsync(null, "user@example.test", "sample", default));
    }
}
