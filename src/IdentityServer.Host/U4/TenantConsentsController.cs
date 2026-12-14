using System.Text.Json;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Host.U4;

[ApiController]
[Route("api/v1/consents")]
public sealed class TenantConsentsController : ControllerBase
{
    [HttpGet]
    public async Task<IResult> ListAsync([FromQuery] string? cursor, [FromQuery] int limit = 50)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageConsents) is not { } administrator)
        {
            return TenantApiAccess.Denied(HttpContext, "consent_access_denied");
        }

        if (limit is < 1 or > 100 || !TenantApiAccess.TryReadCursor(HttpContext, administrator, "consents", cursor, out var after))
        {
            return TenantApiAccess.Problem(400, "invalid_page");
        }

        var database = HttpContext.RequestServices.GetRequiredService<TenantDbContext>();
        var cancellationToken = HttpContext.RequestAborted;
        var query = database.Grants.AsNoTracking().Where(row => row.TenantId == administrator.TenantId &&
            row.Type == AuthorizationTypes.Permanent && row.Status == Statuses.Valid && row.CreationDate != null &&
            row.Application != null && row.Application.ClientId != null);
        if (after != Guid.Empty) query = query.Where(row => row.Id.CompareTo(after) > 0);
        var page = await query.OrderBy(row => row.Id).Take(limit + 1)
            .Select(row => new { row.Id, row.UserId, row.Application!.ClientId, row.Scopes, row.CreationDate })
            .ToArrayAsync(cancellationToken);
        var rows = page.Take(limit).Select(row => new
        {
            Grant = row,
            ScopeNames = JsonSerializer.Deserialize<string[]>(row.Scopes ?? "[]") ?? [],
        }).ToArray();
        var names = rows.SelectMany(row => row.ScopeNames).Distinct(StringComparer.Ordinal).ToArray();
        var scopeIds = await database.Scopes.AsNoTracking().Where(row => row.TenantId == administrator.TenantId &&
            names.Contains(row.Name!)).ToDictionaryAsync(row => row.Name!, row => row.Id, StringComparer.Ordinal, cancellationToken);
        var items = rows.Select(row => new
        {
            row.Grant.Id, row.Grant.UserId, row.Grant.ClientId, createdAt = row.Grant.CreationDate,
            scopeIds = row.ScopeNames.Where(scopeIds.ContainsKey).Select(name => scopeIds[name]).ToArray(),
        }).ToArray();
        return page.Length > limit
            ? Results.Ok(new { items, nextCursor = TenantApiAccess.WriteCursor(HttpContext, administrator, "consents", page[limit - 1].Id) })
            : Results.Ok(new { items });
    }

    [HttpGet("{consentId:guid}")]
    public async Task<IResult> ReadAsync(Guid consentId)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageConsents) is not { } administrator)
        {
            return TenantApiAccess.Denied(HttpContext, "consent_access_denied");
        }

        var database = HttpContext.RequestServices.GetRequiredService<TenantDbContext>();
        var cancellationToken = HttpContext.RequestAborted;
        var grant = await database.Grants.AsNoTracking().Where(row => row.TenantId == administrator.TenantId &&
            row.Id == consentId && row.Type == AuthorizationTypes.Permanent && row.Status == Statuses.Valid).Select(row => new
            {
                row.Id, row.UserId, ClientId = row.Application == null ? null : row.Application.ClientId,
                row.Scopes, row.CreationDate, row.ConcurrencyToken,
            }).SingleOrDefaultAsync(cancellationToken);
        if (grant?.ConcurrencyToken is not { Length: > 0 } revision || grant.ClientId is null || grant.CreationDate is null)
        {
            return TenantApiAccess.Problem(404, "consent_not_found");
        }

        var scopeNames = JsonSerializer.Deserialize<string[]>(grant.Scopes ?? "[]") ?? [];
        var scopeIds = await database.Scopes.Where(row => row.TenantId == administrator.TenantId && scopeNames.Contains(row.Name!))
            .Select(row => row.Id).ToArrayAsync(cancellationToken);
        Response.Headers.ETag = $"\"{revision}\"";
        return Results.Ok(new { grant.Id, grant.UserId, grant.ClientId, scopeIds, createdAt = grant.CreationDate });
    }

    [HttpDelete("{consentId:guid}")]
    public async Task<IResult> RevokeAsync(Guid consentId)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageConsents) is not { } administrator)
        {
            return TenantApiAccess.Denied(HttpContext, "consent_access_denied");
        }

        var match = Request.Headers.IfMatch;
        if (match.Count == 0)
        {
            return TenantApiAccess.Problem(428, "version_required");
        }
        if (match.Count != 1 || match[0] is not { Length: > 2 and <= 132 } tag || tag[0] != '"' || tag[^1] != '"')
        {
            return TenantApiAccess.Problem(400, "invalid_version");
        }

        var services = HttpContext.RequestServices;
        var database = services.GetRequiredService<TenantDbContext>();
        var cancellationToken = HttpContext.RequestAborted;
        var tenant = administrator.TenantId;
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var target = database.Grants.Where(row => row.TenantId == tenant && row.Id == consentId &&
            row.Type == AuthorizationTypes.Permanent);
        var requestedRevision = tag[1..^1];
        var nextVersion = Guid.NewGuid().ToString("N");
        if (await target.Where(row => row.ConcurrencyToken == requestedRevision && row.Status != Statuses.Revoked)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Status, Statuses.Revoked)
                    .SetProperty(row => row.ConcurrencyToken, nextVersion), cancellationToken) != 1)
        {
            var existing = await target.Select(row => new { row.Status, row.ConcurrencyToken }).SingleOrDefaultAsync(cancellationToken);
            if (existing is null) return TenantApiAccess.Problem(404, "consent_not_found");
            return existing.ConcurrencyToken == requestedRevision && existing.Status == Statuses.Revoked
                ? Results.NoContent() : TenantApiAccess.Problem(412, "stale_version");
        }

        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var audit = new AuditEvent(Guid.NewGuid(), AuditScope.Tenant, AuditEventType.TokenRevocation, AuditOutcome.Succeeded,
            now, BrowserResponses.TraceId(), tenant, administrator.Session.UserId, consentId, null, null,
            AuditAction.Revoke, AuditObjectType.AuthorizationGrant);
        database.AdministrativeAudit.Add(new() { TenantId = tenant, EventId = audit.EventId,
            SafePayload = JsonSerializer.Serialize(audit), CreatedAt = now });
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }
}
