using System.Security.Cryptography;
using IdentityServer.Infrastructure.Audit;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Migrations;

internal static class AuditReconciliation
{
    internal static async Task<int> RunAsync(string batch, string disposition, CancellationToken cancellationToken)
    {
        var settings = Environment.GetEnvironmentVariable("IDENTITYSERVER_AUDIT_OPERATOR_CONNECTION");
        if (!Guid.TryParseExact(batch, "D", out var batchId) || batchId == Guid.Empty ||
            disposition is not ("stored" or "lost" or "closed") || string.IsNullOrWhiteSpace(settings) ||
            new SqlConnectionStringBuilder(settings).InitialCatalog.Length == 0)
        {
            Console.Error.WriteLine("An explicit operator database, batch ID and disposition are required.");
            return 2;
        }

        await using var database = new CatalogDbContext(
            new DbContextOptionsBuilder<CatalogDbContext>().UseSqlServer(settings).Options);
        await database.Database.OpenConnectionAsync(cancellationToken);
        await using var authorization = database.Database.GetDbConnection().CreateCommand();
        authorization.CommandText = """
            SELECT CASE WHEN IS_ROLEMEMBER(N'identityserver_audit_operator') = 1
                THEN SUSER_SID(ORIGINAL_LOGIN()) ELSE NULL END
            """;
        if (await authorization.ExecuteScalarAsync(cancellationToken) is not byte[] { Length: > 0 } sid)
        {
            Console.Error.WriteLine("Audit reconciliation requires the designated SQL operator role.");
            return 1;
        }

        var actor = new Guid(SHA256.HashData(sid).AsSpan(0, 16));
        var count = await AuditSpoolDelivery.ReconcileAsync(database, batchId, actor, disposition, DateTimeOffset.UtcNow,
            cancellationToken);
        Console.WriteLine(count == 0 ? "No unresolved records for this batch." : $"Reconciled {count} audit records.");
        return count == 0 ? 1 : 0;
    }
}
