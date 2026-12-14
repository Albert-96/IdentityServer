using System.Security.Cryptography;
using IdentityServer.Infrastructure.Persistence;
using IdentityServer.Migrations;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using var stopping = new CancellationTokenSource();
Console.CancelKeyPress += (_, cancel) => { cancel.Cancel = true; stopping.Cancel(); };
try
{
    if (args is ["--reconcile-audit", var batch, var disposition])
    {
        return await AuditReconciliation.RunAsync(batch, disposition, stopping.Token);
    }

    if (args is not [var manifestPath, var runText] || !Guid.TryParseExact(runText, "D", out var runId) || runId == Guid.Empty)
    {
        Console.Error.WriteLine("Usage: IdentityServer.Migrations <manifest.json> <run-guid>");
        Console.Error.WriteLine("       IdentityServer.Migrations --reconcile-audit <batch-guid> <stored|lost|closed>");
        return 2;
    }

    var (manifest, digest) = await MigrationManifest.ReadAsync(manifestPath, stopping.Token);
    var settings = Environment.GetEnvironmentVariable("IDENTITYSERVER_MIGRATION_CONNECTION");
    if (string.IsNullOrWhiteSpace(settings) ||
        new SqlConnectionStringBuilder(settings).InitialCatalog.Length == 0 ||
        manifest.Context is not ("catalog" or "tenant"))
    {
        Console.Error.WriteLine("Configure an explicit migration database and supported context.");
        return 2;
    }

    var hostVersion = Environment.GetEnvironmentVariable("IDENTITYSERVER_RELEASE_HOST_VERSION") ?? "";
    if (string.IsNullOrWhiteSpace(hostVersion))
    {
        Console.Error.WriteLine("Configure the expected release host version.");
        return 2;
    }

    await using DbContext context = manifest.Context == "catalog"
        ? new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseSqlServer(settings).Options)
        : new TenantDbContext(new DbContextOptionsBuilder<TenantDbContext>().UseSqlServer(settings).Options, new TenantBinding());
    await using var assembly = File.OpenRead(typeof(TenantDbContext).Assembly.Location);
    var artifactDigest = Convert.ToHexString(await SHA256.HashDataAsync(assembly, stopping.Token));
    var result = await new MigrationRun(context).ExecuteAsync(runId, manifest, digest, hostVersion, artifactDigest, stopping.Token);
    Console.WriteLine(result);
    return result is "completed" or "already_applied" ? 0 : 1;
}
catch (Exception error) when (error is IOException or ArgumentException or InvalidOperationException or
    System.Text.Json.JsonException or SqlException or OperationCanceledException)
{
    Console.Error.WriteLine($"Migration stopped ({error.GetType().Name}). Inspect authoritative schema history before resuming.");
    return 1;
}
