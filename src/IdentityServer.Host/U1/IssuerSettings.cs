namespace IdentityServer.Host.U1;

internal sealed class IssuerSettings
{
    public required string Issuer { get; init; }
    public required string Redis { get; init; }
    public required string Deployment { get; init; }
    public required string KeyRingPath { get; init; }
    public required string SigningCertificatePath { get; init; }
    public required string SigningCertificatePassword { get; init; }
    public required string EncryptionCertificatePath { get; init; }
    public required string EncryptionCertificatePassword { get; init; }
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

        return settings;
    }
}
