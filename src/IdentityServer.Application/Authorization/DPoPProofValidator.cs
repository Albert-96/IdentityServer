using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace IdentityServer.Application.Authorization;

public interface IDPoPReplayStore
{
    Task<bool> TryReserveAsync(string proofKey, string proofId, TimeSpan lifetime, CancellationToken cancellationToken);
}

public sealed class DPoPProofValidator(IDPoPReplayStore replayStore, TimeProvider clock)
{
    private static readonly TimeSpan MaxProofAge = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromSeconds(5);

    public async Task<string?> ValidateAsync(string proof, string method, Uri target, string? accessToken,
        string? expectedThumbprint, CancellationToken cancellationToken)
    {
        if (proof.Length is 0 or > 4096 ||
            proof.Split('.') is not [var header, var payload, var signature])
        {
            return null;
        }

        string thumbprint;
        string proofId;
        TimeSpan remaining;
        try
        {
            using var headers = JsonDocument.Parse(Decode(header));
            using var claims = JsonDocument.Parse(Decode(payload));
            var jose = headers.RootElement;
            var body = claims.RootElement;
            if (!UniqueObject(jose) || !UniqueObject(body) ||
                String(jose, "typ") != "dpop+jwt" || String(jose, "alg") != "ES256" ||
                jose.TryGetProperty("crit", out _) ||
                !jose.TryGetProperty("jwk", out var jwk) || !UniqueObject(jwk) ||
                String(jwk, "kty") != "EC" || String(jwk, "crv") != "P-256" || jwk.TryGetProperty("d", out _) ||
                String(jwk, "x") is not { } x || String(jwk, "y") is not { } y ||
                Decode(x) is not { Length: 32 } pointX || Decode(y) is not { Length: 32 } pointY ||
                Decode(signature) is not { Length: 64 } signedProof ||
                String(body, "jti") is not { Length: > 0 and <= 128 } id || String(body, "htm") != method ||
                String(body, "htu") != target.GetLeftPart(UriPartial.Path) ||
                !body.TryGetProperty("iat", out var issued) || issued.ValueKind != JsonValueKind.Number ||
                !issued.TryGetInt64(out var issuedAt))
            {
                return null;
            }

            var time = DateTimeOffset.FromUnixTimeSeconds(issuedAt);
            var now = clock.GetUtcNow();
            if (time > now + ClockTolerance || time <= now - MaxProofAge ||
                (accessToken is null ? body.TryGetProperty("ath", out _) : !MatchesHash(String(body, "ath"), accessToken)))
            {
                return null;
            }

            using var key = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = pointX, Y = pointY },
            });
            if (!key.VerifyData(Encoding.ASCII.GetBytes($"{header}.{payload}"), signedProof,
                HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            {
                return null;
            }

            thumbprint = Hash($"{{\"crv\":\"P-256\",\"kty\":\"EC\",\"x\":\"{x}\",\"y\":\"{y}\"}}");
            if (expectedThumbprint is not null && !Equal(thumbprint, expectedThumbprint))
            {
                return null;
            }

            proofId = Hash(id);
            remaining = time + MaxProofAge - now + ClockTolerance;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentException or CryptographicException)
        {
            return null;
        }

        return await replayStore.TryReserveAsync(thumbprint, proofId, remaining, cancellationToken) ? thumbprint : null;
    }

    private static string? String(JsonElement source, string name) =>
        source.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool UniqueObject(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        return body.EnumerateObject().All(property => names.Add(property.Name));
    }

    private static byte[] Decode(string segment)
    {
        var bytes = WebEncoders.Base64UrlDecode(segment);
        return WebEncoders.Base64UrlEncode(bytes) == segment ? bytes : throw new FormatException("Invalid base64url encoding.");
    }

    private static bool Equal(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));

    private static bool MatchesHash(string? actual, string expected) => actual is not null && Equal(actual, Hash(expected));

    private static string Hash(string value) => WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
