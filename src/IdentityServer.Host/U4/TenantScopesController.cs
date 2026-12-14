using System.Text.Json;
using System.Text.Json.Serialization;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ScopeMutation = IdentityServer.Host.U4.TenantCatalogMutation.Mutation<IdentityServer.Host.U4.TenantScopesController.Scope>;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Host.U4;

[ApiController]
[Route("api/v1/scopes")]
public sealed class TenantScopesController(IssuerSettings settings) : ControllerBase
{
    private const string Required = "required";
    private const string TenantPolicy = "skip_when_tenant_policy_allows";
    private TenantDbContext Database => HttpContext.RequestServices.GetRequiredService<TenantDbContext>();
    private CancellationToken CancellationToken => HttpContext.RequestAborted;

    [HttpGet]
    public async Task<IResult> ListAsync([FromQuery] string? cursor, [FromQuery] int limit = 50)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } actor) return Denied();
        if (limit is < 1 or > 100 || !TenantApiAccess.TryReadCursor(HttpContext, actor, "scopes", cursor, out var after))
            return TenantApiAccess.Problem(400, "invalid_page");
        var query = Database.Scopes.AsNoTracking().Where(row => row.TenantId == actor.TenantId && row.Name != null);
        if (after != Guid.Empty) query = query.Where(row => row.Id.CompareTo(after) > 0);
        var page = await query.OrderBy(row => row.Id).Take(limit + 1).ToArrayAsync(CancellationToken);
        var items = page.Take(limit).Select(Describe).ToArray();
        return page.Length > limit
            ? Results.Ok(new { items, nextCursor = TenantApiAccess.WriteCursor(HttpContext, actor, "scopes", page[limit - 1].Id) })
            : Results.Ok(new { items });
    }

    [HttpGet("{id:guid}")]
    public async Task<IResult> ReadAsync(Guid id)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } actor) return Denied();
        var row = await FindAsync(actor.TenantId, id);
        return new TenantCatalogMutation(HttpContext, actor, "scopes").Write(row is null ? Missing() : Detail(row), false);
    }

    [HttpPost]
    public async Task<IResult> CreateAsync([FromBody] Input input)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } actor) return Denied();
        return await new TenantCatalogMutation(HttpContext, actor, "scopes").CreateAsync(input, AuditObjectType.Scope, async () =>
        {
            var row = new TenantScope { Id = Guid.NewGuid(), TenantId = actor.TenantId };
            if (!await ApplyAsync(row, input)) return new ScopeMutation(Status: 400, Error: "invalid_scope_fields");
            Database.Scopes.Add(row);
            return Detail(row);
        });
    }

    [HttpPut("{id:guid}")]
    public Task<IResult> ReplaceAsync(Guid id, [FromBody] Input input) => ChangeAsync(id, input);

    [HttpDelete("{id:guid}")]
    public Task<IResult> DeleteAsync(Guid id) => ChangeAsync(id, null);

    private async Task<IResult> ChangeAsync(Guid id, Input? input)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } actor) return Denied();
        return await new TenantCatalogMutation(HttpContext, actor, "scopes").ChangeAsync(id, AuditObjectType.Scope,
            input is null ? AuditAction.Delete : AuditAction.Update, async revision =>
            {
                var row = await FindAsync(actor.TenantId, id);
                if (row is null) return Missing();
                if (Reserved(row.Name!)) return new(Status: 403, Error: "scope_access_denied");
                if (row.ConcurrencyToken != revision) return new(Status: 412, Error: "stale_version");
                if (input is null || row.Name != input.Name || row.ResourceId != input.ResourceId)
                {
                    var permission = JsonSerializer.Serialize(Permissions.Prefixes.Scope + row.Name);
                    if (await Database.Applications.AnyAsync(app => app.TenantId == actor.TenantId && app.Permissions != null &&
                         app.Permissions.Contains(permission), CancellationToken)) return new(Status: 409, Error: "scope_in_use");
                }
                if (input is null)
                {
                    Database.Scopes.Remove(row);
                    return new(id);
                }
                return await ApplyAsync(row, input) ? Detail(row) : new(Status: 400, Error: "invalid_scope_fields");
            });
    }

    private async Task<bool> ApplyAsync(TenantScope row, Input input)
    {
        if (input.Name is not { Length: > 0 and <= 200 } ||
            input.Name.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('.' or ':' or '_' or '-')) ||
            Reserved(input.Name) || input.Description is { Length: > 1024 } ||
            input.ClaimNames is not { Length: <= 2 } || input.ClaimNames.Distinct(StringComparer.Ordinal).Count() != input.ClaimNames.Length ||
            input.ClaimNames.Any(name => name is not (Claims.Email or Claims.PreferredUsername)) ||
            input.ConsentPolicy is not (Required or TenantPolicy)) return false;
        var audience = await Database.ApiResources.Where(resource => resource.TenantId == row.TenantId &&
            resource.ResourceId == input.ResourceId).Select(resource => resource.Name).SingleOrDefaultAsync(CancellationToken);
        if (audience is null || new[] { settings.TenantManagementAudience, settings.InternalTenantOperationsAudience,
             settings.EmployeePortalAudience }.Contains(audience, StringComparer.OrdinalIgnoreCase)) return false;
        row.Name = input.Name;
        row.Description = input.Description;
        row.Claims = input.ClaimNames;
        row.ResourceId = input.ResourceId;
        row.Resources = JsonSerializer.Serialize(new[] { audience });
        row.AlwaysRequireConsent = input.ConsentPolicy == Required;
        row.ConcurrencyToken = Guid.NewGuid().ToString("N");
        return true;
    }

    private Task<TenantScope?> FindAsync(Guid tenant, Guid id) => Database.Scopes.SingleOrDefaultAsync(row =>
        row.TenantId == tenant && row.Id == id && row.Name != null, CancellationToken);

    private static bool Reserved(string name) => name.ToLowerInvariant() is Scopes.OpenId or Scopes.OfflineAccess or
        "tenant-admin" or "employee-support";

    private static Scope Describe(TenantScope row) => new(row.Id, row.Name!, row.Description, row.Claims, row.ResourceId,
        row.AlwaysRequireConsent ? Required : TenantPolicy);
    private static ScopeMutation Detail(TenantScope row) => new(row.Id, Describe(row), row.ConcurrencyToken);
    private static ScopeMutation Missing() => new(Status: 404, Error: "scope_not_found");
    private IResult Denied() => TenantApiAccess.Denied(HttpContext, "scope_access_denied");

    public sealed record Scope(Guid Id, string Name, string? Description, string[] ClaimNames, Guid ResourceId, string ConsentPolicy);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record Input(string Name, string? Description, string[] ClaimNames, Guid ResourceId, string ConsentPolicy);
}
