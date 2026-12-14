using System.Security.Cryptography;
using System.Text.Json;

namespace IdentityServer.Migrations;

public sealed record MigrationManifest(string Context, string DataSource, string Database, string HostVersion,
    string ArtifactSha256, string? Predecessor, string[] Migrations)
{
    public static async Task<(MigrationManifest Manifest, string Digest)> ReadAsync(string path,
        CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        var manifest = JsonSerializer.Deserialize<MigrationManifest>(bytes, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("The migration manifest is empty.");
        return (manifest, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    internal void Validate(string context, string source, string database, string hostVersion, string artifactDigest,
        string[] available)
    {
        var predecessorIndex = Predecessor is null ? -1 : Array.IndexOf(available, Predecessor);
        if (Context != context || string.IsNullOrEmpty(Database) ||
            !string.Equals(DataSource, source, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Database, database, StringComparison.OrdinalIgnoreCase) ||
            HostVersion != hostVersion || !string.Equals(ArtifactSha256, artifactDigest, StringComparison.OrdinalIgnoreCase) ||
            Migrations is not { Length: > 0 } || Predecessor is not null && predecessorIndex < 0 ||
            !available.Skip(predecessorIndex + 1).Take(Migrations.Length).SequenceEqual(Migrations))
        {
            throw new InvalidDataException("The target, version, integrity digest or migration sequence does not match the manifest.");
        }
    }
}
