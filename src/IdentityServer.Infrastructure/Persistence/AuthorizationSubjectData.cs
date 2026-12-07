using System.Data;
using IdentityServer.Application.Authorization;
using Microsoft.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class AuthorizationSubjectData(TenantDbContext database, TenantBinding binding) : IAuthorizationSubjectData
{
    private const int PageSize = 100;

    public async Task<AuthorizationRecordPage> ExportAsync(
        VerifiedSubjectRequest request, Guid? cursor, CancellationToken cancellationToken)
    {
        VerifyScope(request);
        var grants = Grants(request).Select(grant => new { grant.Id, Kind = "grant", grant.Status, Expiry = (DateTime?)null });
        var tokens = Tokens(request).Select(token => new { token.Id, Kind = "token", token.Status, Expiry = token.ExpirationDate });
        var query = grants.Concat(tokens);
        if (cursor is { } after)
        {
            query = query.Where(record => record.Id.CompareTo(after) > 0);
        }

        var records = await query.OrderBy(record => record.Id).Take(PageSize + 1)
            .Select(record => new AuthorizationRecord(record.Id, record.Kind, record.Status, record.Expiry))
            .ToListAsync(cancellationToken);
        Guid? nextCursor = records.Count > PageSize ? records[PageSize - 1].Id : null;
        return new AuthorizationRecordPage(records.Take(PageSize).ToArray(), nextCursor);
    }

    public async Task<AuthorizationErasureResult> EraseAsync(
        VerifiedSubjectRequest request, DateTime retentionCutoffUtc, CancellationToken cancellationToken)
    {
        VerifyScope(request);
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var tokens = await Tokens(request).Where(token => token.ExpirationDate <= retentionCutoffUtc).ExecuteDeleteAsync(cancellationToken);
        var grants = await Grants(request)
            .Where(grant => grant.CreationDate <= retentionCutoffUtc && !grant.Tokens.Any())
            .ExecuteDeleteAsync(cancellationToken);
        var retained = await Tokens(request).AnyAsync(cancellationToken) || await Grants(request).AnyAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new AuthorizationErasureResult(request.RequestId, grants, tokens, retained);
    }

    public async Task RevokeAsync(VerifiedSubjectRequest request, CancellationToken cancellationToken)
    {
        VerifyScope(request);
        var revision = Guid.NewGuid().ToString("N");
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await Grants(request).Where(grant => grant.Status != Statuses.Revoked).ExecuteUpdateAsync(
            set => set.SetProperty(grant => grant.Status, Statuses.Revoked)
                .SetProperty(grant => grant.ConcurrencyToken, revision), cancellationToken);
        await Tokens(request).Where(token => token.Status != Statuses.Revoked).ExecuteUpdateAsync(
            set => set.SetProperty(token => token.Status, Statuses.Revoked)
                .SetProperty(token => token.ConcurrencyToken, revision), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private IQueryable<TenantGrant> Grants(VerifiedSubjectRequest request) =>
        database.Grants.Where(grant => grant.TenantId == request.TenantId && grant.UserId == request.SubjectId);

    private IQueryable<TenantToken> Tokens(VerifiedSubjectRequest request)
    {
        var subject = request.SubjectId.ToString();
        return database.Tokens.Where(token => token.TenantId == request.TenantId && token.Subject == subject);
    }

    private void VerifyScope(VerifiedSubjectRequest request)
    {
        if (request.RequestId == Guid.Empty || request.SubjectId == Guid.Empty || binding.TenantId != request.TenantId)
        {
            throw new UnauthorizedAccessException("The verified privacy scope does not match the resolved tenant and subject.");
        }
    }
}
