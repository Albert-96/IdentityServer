using System.Data.Common;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IdentityServer.Migrations;

public sealed class MigrationRun(DbContext context)
{
    public async Task<string> ExecuteAsync(Guid runId, MigrationManifest manifest, string manifestDigest,
        string hostVersion, string artifactDigest, CancellationToken cancellationToken)
    {
        if (runId == Guid.Empty || manifestDigest is not { Length: 64 } || !manifestDigest.All(char.IsAsciiHexDigit))
        {
            throw new InvalidDataException("The run requires an operation ID and a SHA-256 manifest digest.");
        }

        var available = context.Database.GetMigrations().ToArray();
        var connection = context.Database.GetDbConnection();
        await using var lease = await PhysicalMaintenanceLease.TryAcquireAsync(context, cancellationToken);
        if (lease is null)
        {
            return "resumable_failure";
        }

        manifest.Validate(context is CatalogDbContext ? "catalog" : "tenant", connection.DataSource,
            connection.Database, hostVersion, artifactDigest, available);
        var applied = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
        var predecessorCount = manifest.Predecessor is null ? 0 : Array.IndexOf(available, manifest.Predecessor) + 1;
        var targetCount = predecessorCount + manifest.Migrations.Length;
        if (applied.Length < predecessorCount || applied.Length > targetCount ||
            !available.Take(applied.Length).SequenceEqual(applied))
        {
            return "incompatible";
        }

        var target = $"{connection.DataSource}/{connection.Database}";
        await ExecuteAsync("""
            IF OBJECT_ID(N'dbo.IdentityServerMigrationJournal', N'U') IS NULL
                CREATE TABLE dbo.IdentityServerMigrationJournal(
                    RunId uniqueidentifier NOT NULL,
                    Step int NOT NULL,
                    Target nvarchar(512) NOT NULL,
                    ManifestDigest char(64) NOT NULL,
                    MigrationId nvarchar(150) NOT NULL,
                    Predecessor nvarchar(150) NULL,
                    Outcome nvarchar(24) NOT NULL,
                    [Checkpoint] datetimeoffset NOT NULL,
                    CONSTRAINT PK_IdentityServerMigrationJournal PRIMARY KEY(RunId, Step));
            """, cancellationToken);

        var recorded = await ReadRunAsync(runId, cancellationToken);
        if (recorded.Any(row => row.Target != target || row.Digest != manifestDigest ||
            row.Step < 0 || row.Step >= manifest.Migrations.Length || row.Migration != manifest.Migrations[row.Step] ||
            row.Predecessor != (row.Step == 0 ? manifest.Predecessor : manifest.Migrations[row.Step - 1]) ||
            row.Outcome is not ("started" or "completed") ||
            row.Outcome == "completed" && predecessorCount + row.Step >= applied.Length))
        {
            return "recovery_required";
        }

        for (var step = 0; step < manifest.Migrations.Length; step++)
        {
            var migration = manifest.Migrations[step];
            var predecessor = step == 0 ? manifest.Predecessor : manifest.Migrations[step - 1];
            var appliedInHistory = predecessorCount + step < applied.Length;
            if (!appliedInHistory)
            {
                await RecordAsync(runId, step, target, manifestDigest, migration, predecessor, "started", cancellationToken);
                await context.GetService<IMigrator>().MigrateAsync(migration, cancellationToken);
                var current = await context.Database.GetAppliedMigrationsAsync(cancellationToken);
                if (!current.SequenceEqual(available.Take(predecessorCount + step + 1)))
                {
                    return "recovery_required";
                }
            }

            await RecordAsync(runId, step, target, manifestDigest, migration, predecessor, "completed", cancellationToken);
        }

        return applied.Length == targetCount ? "already_applied" : "completed";
    }

    private async Task<List<JournalStep>> ReadRunAsync(Guid runId, CancellationToken cancellationToken)
    {
        await using var command = Command("""
            SELECT Step, Target, ManifestDigest, MigrationId, Predecessor, Outcome
            FROM dbo.IdentityServerMigrationJournal WHERE RunId = @run
            """, ("@run", runId));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        List<JournalStep> rows = [];
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new(reader.GetInt32(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetString(5)));
        }

        return rows;
    }

    private Task RecordAsync(Guid runId, int step, string target, string digest, string migration,
        string? predecessor, string outcome, CancellationToken cancellationToken) =>
        ExecuteAsync("""
            UPDATE dbo.IdentityServerMigrationJournal
            SET Outcome = @outcome, [Checkpoint] = SYSUTCDATETIME()
            WHERE RunId = @run AND Step = @step;
            IF @@ROWCOUNT = 0
                INSERT dbo.IdentityServerMigrationJournal
                    (RunId, Step, Target, ManifestDigest, MigrationId, Predecessor, Outcome, [Checkpoint])
                VALUES (@run, @step, @target, @digest, @migration, @predecessor, @outcome, SYSUTCDATETIME());
            """, cancellationToken, ("@run", runId), ("@step", step), ("@target", target), ("@digest", digest),
            ("@migration", migration), ("@predecessor", predecessor), ("@outcome", outcome));

    private async Task ExecuteAsync(string sql, CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = Command(sql, parameters);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand Command(string sql, params (string Name, object? Value)[] parameters)
    {
        var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        return command;
    }

    private sealed record JournalStep(int Step, string Target, string Digest, string Migration, string? Predecessor,
        string Outcome);
}
