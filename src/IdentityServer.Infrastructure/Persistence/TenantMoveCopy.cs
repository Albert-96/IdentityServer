using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text.Json;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.ClientRegistry;
using IdentityServer.Domain.Identity;
using IdentityServer.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace IdentityServer.Infrastructure.Persistence;

// All reads use TenantDbContext's tenant filters. Data stays closed until the catalog verifies the destination.
internal static class TenantMoveCopy
{
    private const int BatchSize = 100;

    private delegate Task<bool> AnyRows(TenantDbContext database, CancellationToken cancellationToken);
    private delegate Task CopyRows(TenantDbContext source, TenantDbContext? target, IncrementalHash digest,
        CancellationToken cancellationToken);

    private static readonly (Type Type, AnyRows Any, CopyRows Copy)[] Tables =
    [
        Table<TenantUser>(), Table<AdminRoleGrant>(), Table<ApiResource>(), Table<TenantApplication>(),
        Table<TenantScope>(), Table<TenantGrant>(), Table<TenantToken>(), Table<TenantClientCredential>(),
        Table<TenantIdentityProvider>(), Table<UserLogin>(), Table<Invitation>(), Table<Authenticator>(),
        Table<AccountProof>(), Table<RecoveryOperation>(), Table<PrivacyRequest>(), Table<PrivacyArtifact>(),
        Table<DeviceAuthorizationTransaction>(), Table<AdministrativeAuditHandoff>(), Table<TenantApiReplay>(),
    ];

    internal static async Task<string> CopyAsync(TenantDbContext source, TenantDbContext destination,
        Guid tenantId, Guid operationId, long generation, CancellationToken cancellationToken)
    {
        EnsureCoverage(source);
        EnsureCoverage(destination);
        var sourceFence = await source.WriteFences.SingleOrDefaultAsync(cancellationToken);
        if (sourceFence is null)
        {
            sourceFence = new TenantWriteFence { TenantId = tenantId };
            source.WriteFences.Add(sourceFence);
        }
        else if (sourceFence.Generation > generation ||
                 sourceFence.Closed && sourceFence.OperationId != operationId && sourceFence.Generation == generation)
        {
            throw new InvalidOperationException("The source database has a conflicting tenant fence.");
        }

        sourceFence.OperationId = operationId;
        sourceFence.Generation = generation;
        sourceFence.Closed = true;
        await source.SaveChangesAsync(cancellationToken);
        source.ChangeTracker.Clear();

        await using var transaction = await destination.Database.BeginTransactionAsync(cancellationToken);
        var destinationFence = await destination.WriteFences.SingleOrDefaultAsync(cancellationToken);
        if (destinationFence is not null)
        {
            if (destinationFence.OperationId != operationId || destinationFence.Generation != generation ||
                destinationFence.VerificationDigest is not { } prior ||
                !string.Equals(await DigestAsync(source, null, cancellationToken), prior, StringComparison.Ordinal) ||
                !string.Equals(await DigestAsync(destination, null, cancellationToken), prior, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The destination already contains incompatible move data.");
            }

            return prior;
        }

        foreach (var table in Tables)
        {
            if (await table.Any(destination, cancellationToken))
            {
                throw new InvalidOperationException("The destination already contains tenant records.");
            }
        }

        var expected = await DigestAsync(source, destination, cancellationToken);
        var actual = await DigestAsync(destination, null, cancellationToken);
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The tenant source and destination digests differ.");
        }

        destination.WriteFences.Add(new TenantWriteFence
        {
            TenantId = tenantId,
            OperationId = operationId,
            Generation = generation,
            Closed = true,
            VerificationDigest = expected,
        });
        await destination.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return expected;
    }

    private static void EnsureCoverage(TenantDbContext database)
    {
        var mapped = database.Model.GetEntityTypes().Select(entity => entity.ClrType).ToHashSet();
        if (!mapped.SetEquals(Tables.Select(table => table.Type).Append(typeof(TenantWriteFence))))
        {
            throw new InvalidOperationException("The move inventory does not cover all tenant tables.");
        }
    }

    private static async Task<string> DigestAsync(TenantDbContext source, TenantDbContext? target,
        CancellationToken cancellationToken)
    {
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var table in Tables)
        {
            digest.AppendData(JsonSerializer.SerializeToUtf8Bytes(table.Type.FullName));
            await table.Copy(source, target, digest, cancellationToken);
        }

        return Convert.ToHexString(digest.GetHashAndReset());
    }

    private static (Type, AnyRows, CopyRows) Table<TEntity>() where TEntity : class =>
        (typeof(TEntity), (database, cancellationToken) => database.Set<TEntity>().AnyAsync(cancellationToken),
            CopyAsync<TEntity>);

    private static async Task CopyAsync<TEntity>(TenantDbContext source, TenantDbContext? target,
        IncrementalHash digest, CancellationToken cancellationToken) where TEntity : class
    {
        var type = source.Model.FindEntityType(typeof(TEntity))!;
        var columns = type.GetProperties().Where(property => property.ValueGenerated != ValueGenerated.OnAddOrUpdate)
            .OrderBy(property => property.Name, StringComparer.Ordinal).ToArray();
        var query = OrderByKey(source.Set<TEntity>(), type.FindPrimaryKey()!.Properties);
        var pending = 0;
        await foreach (var row in query.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            var values = source.Entry(row).CurrentValues;
            digest.AppendData(JsonSerializer.SerializeToUtf8Bytes(columns.Select(column => values[column.Name]).ToArray()));
            if (target is not null)
            {
                var entry = target.Entry(row);
                entry.State = EntityState.Added;
                foreach (var column in columns.Where(column => column.IsShadowProperty()))
                {
                    entry.Property(column.Name).CurrentValue = values[column.Name];
                }

                if (++pending == BatchSize)
                {
                    await target.SaveChangesAsync(cancellationToken);
                    target.ChangeTracker.Clear();
                    pending = 0;
                }
            }

            source.Entry(row).State = EntityState.Detached;
        }

        if (target is not null && pending > 0)
        {
            await target.SaveChangesAsync(cancellationToken);
            target.ChangeTracker.Clear();
        }
    }

    private static IQueryable<TEntity> OrderByKey<TEntity>(IQueryable<TEntity> source,
        IReadOnlyList<IProperty> keys) where TEntity : class
    {
        var row = Expression.Parameter(typeof(TEntity));
        for (var index = 0; index < keys.Count; index++)
        {
            var key = keys[index];
            var value = Expression.Call(typeof(EF), nameof(EF.Property), [key.ClrType], row, Expression.Constant(key.Name));
            var sort = Expression.Call(typeof(Queryable), index == 0 ? nameof(Queryable.OrderBy) : nameof(Queryable.ThenBy),
                [typeof(TEntity), key.ClrType], source.Expression, Expression.Quote(Expression.Lambda(value, row)));
            source = source.Provider.CreateQuery<TEntity>(sort);
        }

        return source;
    }
}
