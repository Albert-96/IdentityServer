using System.Security.Cryptography;
using IdentityServer.Application.ClientRegistry;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class ClientCredentialStore(TenantDbContext database, TenantBinding binding,
    IOpenIddictApplicationManager applications, TimeProvider clock) : IClientCredentials
{
    public async Task<ClientCredentialView?> ReadAsync(Guid tenantId, string clientId, Guid? operationId,
        CancellationToken cancellationToken)
    {
        CheckRoute(tenantId);
        if (await applications.FindByClientIdAsync(clientId, cancellationToken) is not TenantApplication app)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var eligible = Eligible(app);
        var rows = await Records(app).AsNoTracking().Where(credential => credential.Status == ClientCredentialStatus.Current ||
                credential.Status == ClientCredentialStatus.Overlap && credential.ExpiresAt > now)
            .Select(credential => new ClientCredentialMetadata(credential.CredentialId, credential.Status, credential.ExpiresAt))
            .ToListAsync(cancellationToken);
        if (eligible && rows.All(credential => credential.Status != ClientCredentialStatus.Current))
        {
            rows.Add(new(app.Id, ClientCredentialStatus.Current, null));
        }

        ClientCredentialOperation? operation = null;
        if (operationId is { } expected)
        {
            var recorded = await Records(app).AsNoTracking().SingleOrDefaultAsync(
                credential => credential.OperationId == expected, cancellationToken);
            operation = new(expected, recorded?.CredentialId, recorded?.Status == ClientCredentialStatus.Current);
        }

        return new(Version(app), app.Id, rows, operation);
    }

    public Task<ClientCredentialChange> RotateAsync(Guid tenantId, string clientId, string version, Guid operationId,
        TimeSpan overlap, CancellationToken cancellationToken)
    {
        if (overlap <= TimeSpan.Zero || overlap > ClientCredentialPolicy.MaximumOverlap)
        {
            throw new ArgumentOutOfRangeException(nameof(overlap));
        }

        return ChangeAsync(tenantId, clientId, version, operationId, overlap, null, cancellationToken);
    }

    public Task<ClientCredentialChange> RecoverAsync(Guid tenantId, string clientId, string version, Guid operationId,
        Guid lostOperationId, CancellationToken cancellationToken) =>
        ChangeAsync(tenantId, clientId, version, operationId, null, lostOperationId, cancellationToken);

    private async Task<ClientCredentialChange> ChangeAsync(Guid tenantId, string clientId, string version,
        Guid operationId, TimeSpan? overlap, Guid? lostOperationId, CancellationToken cancellationToken)
    {
        CheckRoute(tenantId);
        if (operationId == Guid.Empty || lostOperationId == Guid.Empty)
        {
            throw new ArgumentException("Credential operation IDs must be nonempty.");
        }

        await using var transaction = database.Database.CurrentTransaction is null
            ? await database.Database.BeginTransactionAsync(cancellationToken) : null;
        if (await applications.FindByClientIdAsync(clientId, cancellationToken) is not TenantApplication app)
        {
            return new(ClientCredentialResult.NotFound);
        }

        var records = Records(app);
        if (await records.AnyAsync(credential => credential.OperationId == operationId, cancellationToken))
        {
            return new(ClientCredentialResult.AlreadyRecorded);
        }

        if (!Eligible(app))
        {
            return new(ClientCredentialResult.ClientIneligible);
        }

        if (!string.Equals(Version(app), version, StringComparison.Ordinal))
        {
            return new(ClientCredentialResult.VersionConflict);
        }

        var now = clock.GetUtcNow();
        var live = await records.Where(credential => credential.Status != ClientCredentialStatus.Revoked)
            .ToListAsync(cancellationToken);
        var current = live.SingleOrDefault(credential => credential.Status == ClientCredentialStatus.Current);
        var predecessor = live.SingleOrDefault(credential => credential.Status == ClientCredentialStatus.Overlap);
        if (predecessor is { ExpiresAt: { } deadline } && deadline <= now)
        {
            predecessor.Revoke();
            predecessor = null;
        }

        if (lostOperationId is { } lost)
        {
            if (current is null || current.OperationId != lost)
            {
                return new(ClientCredentialResult.StateConflict);
            }

            current.Revoke();
        }
        else
        {
            if (predecessor is not null)
            {
                return new(ClientCredentialResult.StateConflict);
            }

            if (current is null)
            {
                current = new() { TenantId = tenantId, ApplicationId = app.Id, CredentialId = app.Id, ActivatesAt = now };
                database.ClientCredentials.Add(current);
            }

            current.Status = ClientCredentialStatus.Overlap;
            current.VerificationMaterial = app.ClientSecret;
            current.ExpiresAt = now + overlap;
            predecessor = current;
        }

        var issued = new TenantClientCredential
        {
            TenantId = tenantId, ApplicationId = app.Id, CredentialId = Guid.NewGuid(), OperationId = operationId,
            Status = ClientCredentialStatus.Current, ActivatesAt = now,
        };
        database.ClientCredentials.Add(issued);
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        try
        {
            // The native manager hashes the secret and advances the application's
            // concurrency token. Its scoped EF store commits all tracked changes.
            await applications.UpdateAsync(app, secret, cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (Exception error) when (error is OpenIddictExceptions.ConcurrencyException or DbUpdateConcurrencyException ||
            error is DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } })
        {
            if (transaction is null)
            {
                throw;
            }

            await transaction.RollbackAsync(cancellationToken);
            await transaction.DisposeAsync();
            database.ChangeTracker.Clear();
            return await records.AsNoTracking().AnyAsync(credential => credential.OperationId == operationId, cancellationToken)
                ? new(ClientCredentialResult.AlreadyRecorded)
                : new(ClientCredentialResult.VersionConflict);
        }

        return new(ClientCredentialResult.Success,
            new(app.Id, issued.CredentialId, secret, operationId, Version(app), predecessor?.ExpiresAt));
    }

    private IQueryable<TenantClientCredential> Records(TenantApplication app) => database.ClientCredentials.Where(credential =>
        credential.TenantId == app.TenantId && credential.ApplicationId == app.Id);

    private static bool Eligible(TenantApplication app) => app.ClientType == ClientTypes.Confidential &&
        !string.IsNullOrEmpty(app.ClientSecret) && string.IsNullOrEmpty(app.JsonWebKeySet);

    private static string Version(TenantApplication app) => app.ConcurrencyToken ?? app.Id.ToString("N");

    private void CheckRoute(Guid tenantId)
    {
        if (tenantId == Guid.Empty || binding.TenantId != tenantId)
        {
            throw new InvalidOperationException("Credential management requires a matching tenant route.");
        }
    }
}
