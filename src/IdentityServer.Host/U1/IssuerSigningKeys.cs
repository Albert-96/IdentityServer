using System.Security.Cryptography.X509Certificates;
using IdentityServer.Domain.Authorization;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class IssuerSigningKeys : IDisposable
{
    private static readonly TimeSpan VerificationOverlap = RefreshTokenWindow.Sliding + TokenValidationParameters.DefaultClockSkew;
    private readonly List<(SigningKeyVersion Version, X509SecurityKey Key)> additional = [];
    private readonly X509SecurityKey activeKey;

    public IssuerSigningKeys(IssuerSettings settings, X509Certificate2 active, DateTimeOffset now)
    {
        ValidateCertificate(active, now, requirePrivateKey: true);
        activeKey = new X509SecurityKey(active);
        var knownKeys = new HashSet<string>(StringComparer.Ordinal) { activeKey.KeyId };
        if (settings.SigningCertificatePublishedAt is { } published && settings.SigningCertificateActivatedAt is { } activated)
        {
            var version = new SigningKeyVersion(active.Thumbprint, SecurityAlgorithms.RsaSha256, published, activated, null);
            if (activated <= published || !version.CanSign(now))
            {
                throw new InvalidOperationException("The active signing key was not published before activation.");
            }
        }
        else if (settings.SigningCertificatePublishedAt.HasValue || settings.SigningCertificateActivatedAt.HasValue ||
            settings.AdditionalSigningKeys.Any(entry => entry.RetiredAt.HasValue))
        {
            throw new InvalidOperationException("A signing-key promotion requires publication and activation times.");
        }

        try
        {
            foreach (var entry in settings.AdditionalSigningKeys)
            {
                if (string.IsNullOrWhiteSpace(entry.CertificatePath) || entry.PublishedAt == default || entry.PublishedAt > now ||
                    entry.RetiredAt.HasValue != entry.RetireAfter.HasValue ||
                    (entry.RetiredAt is { } retired && (retired < entry.PublishedAt || retired > now ||
                    retired < settings.SigningCertificateActivatedAt ||
                    entry.RetireAfter < retired + VerificationOverlap)))
                {
                    throw new InvalidOperationException("An additional signing key has an invalid publication or verification interval.");
                }

                var certificate = X509CertificateLoader.LoadCertificateFromFile(entry.CertificatePath);
                try
                {
                    ValidateCertificate(certificate, now, requirePrivateKey: false);
                    var key = new X509SecurityKey(certificate);
                    if (!knownKeys.Add(key.KeyId))
                    {
                        throw new InvalidOperationException("Signing key identifiers must be unique.");
                    }

                    additional.Add((new(key.KeyId, SecurityAlgorithms.RsaSha256,
                        entry.PublishedAt, null, entry.RetireAfter), key));
                }
                catch
                {
                    certificate.Dispose();
                    throw;
                }
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public IEnumerable<X509SecurityKey> PublishedKeys(DateTimeOffset now) =>
        additional.Where(entry => entry.Version.CanVerify(now)).Select(entry => entry.Key);

    public IEnumerable<X509SecurityKey> RetainedVerificationKeys(DateTimeOffset now) =>
        additional.Where(entry => entry.Version.RetireAfter.HasValue && entry.Version.CanVerify(now))
            .Select(entry => entry.Key);

    public IEnumerable<X509SecurityKey> AllVerificationKeys(DateTimeOffset now) =>
        RetainedVerificationKeys(now).Prepend(activeKey);

    private static void ValidateCertificate(X509Certificate2 certificate, DateTimeOffset now, bool requirePrivateKey)
    {
        using var publicKey = certificate.GetRSAPublicKey();
        if (publicKey is null || publicKey.KeySize < 2048 || (requirePrivateKey &&
            (!certificate.HasPrivateKey || now.UtcDateTime < certificate.NotBefore.ToUniversalTime() ||
            now.UtcDateTime >= certificate.NotAfter.ToUniversalTime())))
        {
            throw new InvalidOperationException("Signing certificates require an RSA key of at least 2048 bits and a currently valid private key for signing.");
        }
    }

    public void Dispose()
    {
        foreach (var entry in additional)
        {
            entry.Key.Certificate.Dispose();
        }

        additional.Clear();
    }
}

internal sealed class PublishIssuerSigningKeys(IssuerSigningKeys keys, TimeProvider clock)
    : IOpenIddictServerHandler<HandleJsonWebKeySetRequestContext>,
      IOpenIddictServerHandler<ValidateTokenContext>
{
    public ValueTask HandleAsync(HandleJsonWebKeySetRequestContext context)
    {
        foreach (var signingKey in keys.PublishedKeys(clock.GetUtcNow()))
        {
            var publicKey = JsonWebKeyConverter.ConvertFromX509SecurityKey(signingKey, representAsRsaKey: true);
            publicKey.Kid = signingKey.KeyId;
            publicKey.Use = "sig";
            publicKey.Alg = SecurityAlgorithms.RsaSha256;
            context.Keys.Add(publicKey);
        }

        return default;
    }

    public ValueTask HandleAsync(ValidateTokenContext context)
    {
        var parameters = context.TokenValidationParameters;
        if (parameters is not null && !context.ValidTokenTypes.Contains(TokenTypeIdentifiers.Private.ClientAssertion))
        {
            parameters.IssuerSigningKeys = (parameters.IssuerSigningKeys ?? [])
                .Concat(keys.RetainedVerificationKeys(clock.GetUtcNow())).ToArray();
        }

        return default;
    }
}
