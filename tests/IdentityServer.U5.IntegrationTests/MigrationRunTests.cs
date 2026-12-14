using IdentityServer.Infrastructure.Persistence;
using IdentityServer.Migrations;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace IdentityServer.U5.IntegrationTests;

public sealed class MigrationRunTests
{
    [Fact]
    public async Task ReconcilesCommittedNativeHistoryAndBindsTheRecordedManifest()
    {
        await using var fixture = new OperationalDatabase("IDENTITYSERVER_CATALOG_TEST_CONNECTION", "Migration");
        await using var database = fixture.Catalog();
        await database.GetService<IRelationalDatabaseCreator>().CreateAsync();
        var connection = new SqlConnectionStringBuilder(fixture.ConnectionString);
        var manifest = new MigrationManifest("catalog", connection.DataSource, connection.InitialCatalog,
            "u5-local", "artifact", null, database.Database.GetMigrations().ToArray());
        var id = Guid.NewGuid();
        const string digest = "1111111111111111111111111111111111111111111111111111111111111111";
        Assert.Equal("completed", await new MigrationRun(database).ExecuteAsync(id, manifest, digest,
            "u5-local", "artifact", CancellationToken.None));

        // Simulate interruption after native migration commit but before journal completion.
        await database.Database.ExecuteSqlAsync(
            $"UPDATE dbo.IdentityServerMigrationJournal SET Outcome = 'started' WHERE RunId = {id}");
        Assert.Equal("already_applied", await new MigrationRun(database).ExecuteAsync(id, manifest, digest,
            "u5-local", "artifact", CancellationToken.None));
        Assert.Equal("recovery_required", await new MigrationRun(database).ExecuteAsync(id, manifest,
            new string('2', 64), "u5-local", "artifact", CancellationToken.None));
        Assert.Equal(manifest.Migrations, await database.Database.GetAppliedMigrationsAsync());
    }

    [Theory]
    [InlineData("target")]
    [InlineData("version")]
    [InlineData("integrity")]
    [InlineData("sequence")]
    public async Task RejectsIncompatibleManifestWithoutApplyingDDL(string mismatch)
    {
        await using var fixture = new OperationalDatabase("IDENTITYSERVER_CATALOG_TEST_CONNECTION", "Migration");
        await using var database = fixture.Catalog();
        await database.GetService<IRelationalDatabaseCreator>().CreateAsync();
        var connection = new SqlConnectionStringBuilder(fixture.ConnectionString);
        var manifest = new MigrationManifest("catalog", connection.DataSource, connection.InitialCatalog,
            "u5-local", "artifact", null, database.Database.GetMigrations().ToArray());
        manifest = mismatch switch
        {
            "target" => manifest with { Database = "wrong_database" },
            "version" => manifest with { HostVersion = "wrong_version" },
            "integrity" => manifest with { ArtifactSha256 = "wrong_digest" },
            _ => manifest with { Migrations = manifest.Migrations.Reverse().ToArray() },
        };
        await Assert.ThrowsAsync<InvalidDataException>(() => new MigrationRun(database)
            .ExecuteAsync(Guid.NewGuid(), manifest, new string('1', 64), "u5-local", "artifact", CancellationToken.None));
        Assert.Empty(await database.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task PhysicalLeaseExcludesAnotherConnectionToTheSameDatabase()
    {
        await using var fixture = new OperationalDatabase("IDENTITYSERVER_CATALOG_TEST_CONNECTION", "Maintenance");
        await using var first = fixture.Catalog();
        await first.GetService<IRelationalDatabaseCreator>().CreateAsync();
        await using var second = fixture.Catalog();
        await using var lease = await PhysicalMaintenanceLease.TryAcquireAsync(first, CancellationToken.None);

        Assert.NotNull(lease);
        Assert.Null(await PhysicalMaintenanceLease.TryAcquireAsync(second, CancellationToken.None));
    }
}
