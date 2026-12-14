using OpenIddict.EntityFrameworkCore.Models;

namespace IdentityServer.Infrastructure.Persistence;

internal interface ITenantProtocolEntity
{
    Guid TenantId { get; set; }
}

public sealed class TenantApplication : OpenIddictEntityFrameworkCoreApplication<Guid, TenantGrant, TenantToken>, ITenantProtocolEntity
{
    public Guid TenantId { get; set; }
    public bool FirstParty { get; set; }
}

public sealed class TenantGrant : OpenIddictEntityFrameworkCoreAuthorization<Guid, TenantApplication, TenantToken>, ITenantProtocolEntity
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
}

public sealed class TenantToken : OpenIddictEntityFrameworkCoreToken<Guid, TenantApplication, TenantGrant>, ITenantProtocolEntity
{
    public Guid TenantId { get; set; }
    public Guid? SessionId { get; set; }
    public long? CredentialVersion { get; set; }
}

public sealed class TenantScope : OpenIddictEntityFrameworkCoreScope<Guid>, ITenantProtocolEntity
{
    public Guid TenantId { get; set; }
    public bool AlwaysRequireConsent { get; set; }
    public string[] Claims { get; set; } = [];
    public Guid ResourceId { get; set; }
}
