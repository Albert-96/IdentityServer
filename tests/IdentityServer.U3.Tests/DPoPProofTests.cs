using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdentityServer.Application.Authorization;
using Microsoft.AspNetCore.WebUtilities;

namespace IdentityServer.U3.Tests;

public sealed class DPoPProofTests
{
    private static readonly Uri Endpoint = new("https://issuer.example.test/connect/token");
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ValidProofIsReservedOnceAcrossValidators()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var replay = new ReplayStore();
        var first = new DPoPProofValidator(replay, new FixedClock());
        var second = new DPoPProofValidator(replay, new FixedClock());
        var proof = Sign(key, Endpoint, "POST", Now);

        Assert.NotNull(await first.ValidateAsync(proof, "POST", Endpoint, null, null, default));
        Assert.Null(await second.ValidateAsync(proof, "POST", Endpoint, null, null, default));
    }

    [Theory]
    [InlineData("GET", 0)]
    [InlineData("POST", -60)]
    [InlineData("POST", 6)]
    public async Task WrongMethodAndOutOfWindowProofsAreDenied(string method, int offset)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var validator = new DPoPProofValidator(new ReplayStore(), new FixedClock());
        var proof = Sign(key, Endpoint, method, Now.AddSeconds(offset));

        Assert.Null(await validator.ValidateAsync(proof, "POST", Endpoint, null, null, default));
    }

    [Fact]
    public async Task WrongUriAndWrongTokenHashAreDenied()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var validator = new DPoPProofValidator(new ReplayStore(), new FixedClock());
        var proof = Sign(key, Endpoint, "POST", Now, "original-token");

        Assert.Null(await validator.ValidateAsync(proof, "POST", new Uri(Endpoint, "/wrong"), "original-token", null, default));
        Assert.Null(await validator.ValidateAsync(proof, "POST", Endpoint, "other-token", null, default));
        Assert.NotNull(await validator.ValidateAsync(proof, "POST", Endpoint, "original-token", null, default));
    }

    [Fact]
    public async Task WrongProofKeyAndUnavailableReplayStateAreDenied()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var validator = new DPoPProofValidator(new ReplayStore(), new FixedClock());
        var unavailable = new DPoPProofValidator(new ReplayStore { Available = false }, new FixedClock());
        var proof = Sign(key, Endpoint, "POST", Now);

        Assert.Null(await validator.ValidateAsync(proof, "POST", Endpoint, null, "wrong-key", default));
        Assert.Null(await unavailable.ValidateAsync(proof, "POST", Endpoint, null, null, default));
    }

    private static string Sign(ECDsa key, Uri endpoint, string method, DateTimeOffset issued, string? token = null)
    {
        var point = key.ExportParameters(false).Q;
        var header = Encode(new { typ = "dpop+jwt", alg = "ES256", jwk = new
        {
            kty = "EC",
            crv = "P-256",
            x = WebEncoders.Base64UrlEncode(point.X!),
            y = WebEncoders.Base64UrlEncode(point.Y!),
        } });
        var values = new Dictionary<string, object>
        {
            ["htm"] = method,
            ["htu"] = endpoint.AbsoluteUri,
            ["iat"] = issued.ToUnixTimeSeconds(),
            ["jti"] = Guid.NewGuid().ToString("N"),
        };
        if (token is not null)
        {
            values["ath"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
        }

        var message = $"{header}.{Encode(values)}";
        var signature = key.SignData(Encoding.ASCII.GetBytes(message), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"{message}.{WebEncoders.Base64UrlEncode(signature)}";
    }

    private static string Encode<T>(T data) => WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(data));

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ReplayStore : IDPoPReplayStore
    {
        private readonly HashSet<(string Key, string ProofId)> seen = [];
        public bool Available { get; init; } = true;

        public Task<bool> TryReserveAsync(string proofKey, string proofId, TimeSpan lifetime, CancellationToken cancellationToken) =>
            Task.FromResult(Available && seen.Add((proofKey, proofId)));
    }
}
