using System.Security.Cryptography.X509Certificates;
using Microsoft.IdentityModel.Tokens;

namespace IdentityServer.Host.U1;

internal sealed class ResourceEncryptionKeys : IDisposable
{
    private readonly Dictionary<(Guid TenantId, string Audience), X509SecurityKey> keys = [];

    public ResourceEncryptionKeys(IEnumerable<ResourceEncryptionCertificate> certificates,
        X509Certificate2 issuerSigning, X509Certificate2 issuerEncryption)
    {
        try
        {
            foreach (var configuration in certificates)
            {
                if (configuration.TenantId == Guid.Empty || configuration.Audience is not { Length: > 0 and <= 128 } ||
                    string.IsNullOrWhiteSpace(configuration.PublicCertificatePath) ||
                    keys.ContainsKey((configuration.TenantId, configuration.Audience)))
                {
                    throw new InvalidOperationException("Each resource encryption certificate requires a unique tenant and audience.");
                }

                var certificate = X509CertificateLoader.LoadCertificateFromFile(configuration.PublicCertificatePath);
                using var rsa = certificate.GetRSAPublicKey();
                if (certificate.HasPrivateKey || rsa is null || rsa.KeySize < 2048 ||
                    certificate.PublicKey.ExportSubjectPublicKeyInfo().SequenceEqual(issuerSigning.PublicKey.ExportSubjectPublicKeyInfo()) ||
                    certificate.PublicKey.ExportSubjectPublicKeyInfo().SequenceEqual(issuerEncryption.PublicKey.ExportSubjectPublicKeyInfo()) ||
                    certificate.Extensions.OfType<X509KeyUsageExtension>().Any(extension =>
                        !extension.KeyUsages.HasFlag(X509KeyUsageFlags.KeyEncipherment)))
                {
                    certificate.Dispose();
                    throw new InvalidOperationException("Resource encryption requires a separate public RSA certificate approved for key encipherment.");
                }

                keys.Add((configuration.TenantId, configuration.Audience), new X509SecurityKey(certificate));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public EncryptingCredentials? Find(Guid tenantId, string audience, DateTimeOffset now)
    {
        return keys.TryGetValue((tenantId, audience), out var key) &&
            now.UtcDateTime >= key.Certificate.NotBefore.ToUniversalTime() && now.UtcDateTime < key.Certificate.NotAfter.ToUniversalTime()
            ? new EncryptingCredentials(key, SecurityAlgorithms.RsaOAEP, SecurityAlgorithms.Aes256CbcHmacSha512)
            : null;
    }

    public void Dispose()
    {
        foreach (var key in keys.Values)
        {
            key.Certificate.Dispose();
        }

        keys.Clear();
    }
}
