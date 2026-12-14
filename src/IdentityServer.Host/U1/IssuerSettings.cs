using IdentityServer.Application.ClientRegistry;

namespace IdentityServer.Host.U1;

public sealed class IssuerSettings
{
    public required string Issuer { get; init; }
    public required string Redis { get; init; }
    public required string Deployment { get; init; }
    public required string KeyRingPath { get; init; }
    public required string SigningCertificatePath { get; init; }
    public required string SigningCertificatePassword { get; init; }
    public DateTimeOffset? SigningCertificatePublishedAt { get; init; }
    public DateTimeOffset? SigningCertificateActivatedAt { get; init; }
    public AdditionalSigningKey[] AdditionalSigningKeys { get; init; } = [];
    public ResourceEncryptionCertificate[] ResourceEncryptionCertificates { get; init; } = [];
    public required string EncryptionCertificatePath { get; init; }
    public required string EncryptionCertificatePassword { get; init; }
    public string InternalTenantOperationsAudience { get; init; } = "urn:identityserver:internal:tenant-operations";
    public string EmployeeSupportScope { get; init; } = "employee-support";
    public string TenantManagementAudience { get; init; } = "urn:identityserver:tenant-management";
    public Guid? ProductTenantId { get; init; }
    public string? EmployeePortalClientId { get; init; }
    public string? EmployeePortalAudience { get; init; }
    public TimeSpan? ClientCredentialOverlap { get; init; }
    public Dictionary<string, string[]> FirstPartyExemptions { get; init; } = new(StringComparer.Ordinal);

    public bool AllowsConsentExemption(Guid tenantId, string clientId) =>
        FirstPartyExemptions.TryGetValue(tenantId.ToString(), out var clients) &&
        clients.Contains(clientId, StringComparer.Ordinal);

    public static IssuerSettings Read(IConfiguration configuration)
    {
        var settings = configuration.GetRequiredSection("IdentityServer").Get<IssuerSettings>()
            ?? throw new InvalidOperationException("Configure the Identity Server issuer and local fixtures.");
        if (!Uri.TryCreate(settings.Issuer, UriKind.Absolute, out var issuer) ||
            issuer.Scheme != Uri.UriSchemeHttps || issuer.AbsolutePath != "/" || issuer.UserInfo != "" ||
            issuer.Query != "" || issuer.Fragment != "" ||
            string.IsNullOrWhiteSpace(settings.Redis) || string.IsNullOrWhiteSpace(settings.Deployment) ||
            string.IsNullOrWhiteSpace(settings.KeyRingPath))
        {
            throw new InvalidOperationException("Configure a fixed HTTPS issuer origin and deployment-scoped backing state.");
        }

        if (settings.ClientCredentialOverlap is { } overlap &&
            (overlap <= TimeSpan.Zero || overlap > ClientCredentialPolicy.MaximumOverlap))
        {
            throw new InvalidOperationException("Configure a positive client credential overlap of no more than seven days.");
        }

        return settings;
    }
}

public sealed record AdditionalSigningKey
{
    public required string CertificatePath { get; init; }
    public required DateTimeOffset PublishedAt { get; init; }
    public DateTimeOffset? RetiredAt { get; init; }
    public DateTimeOffset? RetireAfter { get; init; }
}

public sealed record ResourceEncryptionCertificate
{
    public required Guid TenantId { get; init; }
    public required string Audience { get; init; }
    public required string PublicCertificatePath { get; init; }
}
