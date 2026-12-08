using System.Text.Json;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class AccountAuthorizationStore(TenantDbContext database, TenantBinding binding) : IAccountAuthorizationStore
{
    private const int PageSize = 50;

    public async Task<bool> TryRecordConsentAsync(AccountConsent consent, DateTimeOffset now, CancellationToken cancellationToken)
    {
        CheckRoute(consent.Owner);
        await using var transaction = database.Database.CurrentTransaction is null
            ? await database.Database.BeginTransactionAsync(cancellationToken) : null;
        var active = await database.Users.Where(user => user.TenantId == consent.Owner.TenantId &&
            user.UserId == consent.Owner.UserId && user.Status == UserStatus.Active && user.AccountKind == AccountKind.Human &&
            (consent.CredentialVersion == null || consent.CredentialVersion == user.CredentialVersion))
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.CredentialVersion, user => user.CredentialVersion), cancellationToken);
        if (active != 1 || consent.Scopes.Length == 0 || !await database.Applications.AnyAsync(
            application => application.TenantId == consent.Owner.TenantId && application.Id == consent.ApplicationId, cancellationToken))
        {
            return false;
        }

        if (await Grants(consent.Owner).AnyAsync(grant => grant.Id == consent.OperationId, cancellationToken))
        {
            return await IsGrantActiveAsync(consent, cancellationToken);
        }

        database.Grants.Add(new TenantGrant
        {
            Id = consent.OperationId,
            TenantId = consent.Owner.TenantId,
            UserId = consent.Owner.UserId,
            Subject = consent.Owner.UserId.ToString(),
            Status = Statuses.Valid,
            Type = AuthorizationTypes.Permanent,
            CreationDate = now.UtcDateTime,
            ConcurrencyToken = Guid.NewGuid().ToString("N"),
            Scopes = JsonSerializer.Serialize(consent.Scopes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)),
        });
        database.Entry(database.Grants.Local.Single(grant => grant.Id == consent.OperationId))
            .Property<Guid?>("ApplicationId").CurrentValue = consent.ApplicationId;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
            return true;
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            database.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<bool> IsGrantActiveAsync(AccountConsent consent, CancellationToken cancellationToken)
    {
        var grant = await Grants(consent.Owner).AsNoTracking().SingleOrDefaultAsync(value =>
            value.Id == consent.OperationId && EF.Property<Guid?>(value, "ApplicationId") == consent.ApplicationId &&
            value.Status == Statuses.Valid, cancellationToken);
        return grant is not null && ScopeSet(grant.Scopes).ToHashSet(StringComparer.Ordinal).SetEquals(consent.Scopes);
    }

    public async Task<AccountGrantPage> ReadGrantsAsync(TenantAccountId owner, Guid? cursor, CancellationToken cancellationToken)
    {
        var rows = from grant in Grants(owner).AsNoTracking()
                   join client in database.Applications.AsNoTracking()
                       on new { grant.TenantId, Id = EF.Property<Guid?>(grant, "ApplicationId") }
                       equals new { client.TenantId, Id = (Guid?)client.Id }
                   where grant.Type == AuthorizationTypes.Permanent && (cursor == null || grant.Id.CompareTo(cursor.Value) > 0)
                   orderby grant.Id
                   select new { grant.Id, ApplicationId = client.Id, client.ClientId, client.DisplayName, grant.Scopes, grant.Status };
        var grants = await rows.Take(PageSize + 1).ToArrayAsync(cancellationToken);
        return new(grants.Take(PageSize).Select(grant => new AccountGrant(grant.Id, grant.ApplicationId, grant.ClientId ?? "",
            grant.DisplayName, ScopeSet(grant.Scopes), grant.Status != Statuses.Valid)).ToArray(),
            grants.Length > PageSize ? grants[PageSize - 1].Id : null);
    }

    public async Task<bool> RevokeGrantAsync(TenantAccountId owner, Guid grantId, CancellationToken cancellationToken)
    {
        CheckRoute(owner);
        var grant = Grants(owner).Where(value => value.Id == grantId);
        var concurrency = Guid.NewGuid().ToString("N");
        return await grant.Where(value => value.Status == Statuses.Valid).ExecuteUpdateAsync(
            set => set.SetProperty(value => value.Status, Statuses.Revoked)
                .SetProperty(value => value.ConcurrencyToken, concurrency), cancellationToken) == 1 ||
            await grant.AnyAsync(value => value.Status == Statuses.Revoked, cancellationToken);
    }

    public async Task RevokeSessionRefreshAsync(TenantAccountId owner, Guid sessionId, CancellationToken cancellationToken)
    {
        CheckRoute(owner);
        var concurrency = Guid.NewGuid().ToString("N");
        var subject = owner.UserId.ToString();
        await database.Tokens.Where(token => token.TenantId == owner.TenantId && token.Subject == subject &&
            token.SessionId == sessionId && token.Type == TokenTypeIdentifiers.RefreshToken && token.Status != Statuses.Revoked)
            .ExecuteUpdateAsync(set => set.SetProperty(value => value.Status, Statuses.Revoked)
                .SetProperty(value => value.ConcurrencyToken, concurrency), cancellationToken);
    }

    public Task<bool> IsRefreshBindingActiveAsync(TenantAccountId owner, Guid grantId, Guid sessionId, long credentialVersion,
        CancellationToken cancellationToken)
    {
        var subject = owner.UserId.ToString();
        return (from token in database.Tokens
                join grant in Grants(owner) on EF.Property<Guid?>(token, "AuthorizationId") equals (Guid?)grant.Id
                join user in database.Users on new { grant.TenantId, grant.UserId } equals new { user.TenantId, user.UserId }
                where grant.Id == grantId && grant.Status == Statuses.Valid && user.Status == UserStatus.Active &&
                      user.AccountKind == AccountKind.Human && user.CredentialVersion == credentialVersion &&
                      token.TenantId == owner.TenantId && token.Subject == subject && token.SessionId == sessionId &&
                      token.CredentialVersion == credentialVersion && token.Status == Statuses.Valid &&
                      token.Type == TokenTypeIdentifiers.RefreshToken
                select token.Id).AnyAsync(cancellationToken);
    }

    private IQueryable<TenantGrant> Grants(TenantAccountId owner) =>
        database.Grants.Where(grant => grant.TenantId == owner.TenantId && grant.UserId == owner.UserId);

    private static string[] ScopeSet(string? value) => value is null ? [] : JsonSerializer.Deserialize<string[]>(value) ?? [];

    private void CheckRoute(TenantAccountId owner)
    {
        if (owner.TenantId == Guid.Empty || owner.UserId == Guid.Empty || binding.TenantId != owner.TenantId)
        {
            throw new UnauthorizedAccessException("The account grant does not match the tenant route.");
        }
    }
}
