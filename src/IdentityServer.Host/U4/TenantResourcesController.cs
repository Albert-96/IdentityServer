using System.Text.Json.Serialization;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.ClientRegistry;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ResourceMutation = IdentityServer.Host.U4.TenantCatalogMutation.Mutation<IdentityServer.Host.U4.TenantResourcesController.Resource>;

namespace IdentityServer.Host.U4;

[ApiController]
[Route("api/v1/resources")]
public sealed class TenantResourcesController(IssuerSettings settings, TimeProvider clock) : ControllerBase
{
    private TenantDbContext Database => HttpContext.RequestServices.GetRequiredService<TenantDbContext>();
    private CancellationToken CancellationToken => HttpContext.RequestAborted;

    [HttpGet]
    public async Task<IResult> ListAsync([FromQuery] string? cursor, [FromQuery] int limit = 50)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } actor) return Denied();
        if (limit is < 1 or > 100 || !TenantApiAccess.TryReadCursor(HttpContext, actor, "resources", cursor, out var after))
            return TenantApiAccess.Problem(400, "invalid_page");
        var query = Database.ApiResources.AsNoTracking().Where(row => row.TenantId == actor.TenantId);
        if (after != Guid.Empty) query = query.Where(row => row.ResourceId.CompareTo(after) > 0);
        var page = await query.OrderBy(row => row.ResourceId).Take(limit + 1).ToArrayAsync(CancellationToken);
        var items = page.Take(limit).Select(Describe).ToArray();
        return page.Length > limit
            ? Results.Ok(new { items, nextCursor = TenantApiAccess.WriteCursor(HttpContext, actor, "resources", page[limit - 1].ResourceId) })
            : Results.Ok(new { items });
    }

    [HttpGet("{id:guid}")]
    public async Task<IResult> ReadAsync(Guid id)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } actor) return Denied();
        var row = await FindAsync(actor.TenantId, id);
        return new TenantCatalogMutation(HttpContext, actor, "resources").Write(row is null ? NotFoundResource() : Detail(row), false);
    }

    [HttpPost]
    public async Task<IResult> CreateAsync([FromBody] Input input)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } actor) return Denied();
        return await new TenantCatalogMutation(HttpContext, actor, "resources").CreateAsync(input, AuditObjectType.ApiResource,
            () =>
            {
                var row = Map(actor.TenantId, Guid.NewGuid(), input, false);
                if (row is null) return Task.FromResult(new ResourceMutation(Status: 400, Error: "invalid_resource_fields"));
                Database.ApiResources.Add(row);
                return Task.FromResult(Detail(row));
            });
    }

    [HttpPut("{id:guid}")]
    public Task<IResult> ReplaceAsync(Guid id, [FromBody] Input input) => ChangeAsync(id, input);

    [HttpDelete("{id:guid}")]
    public Task<IResult> DeleteAsync(Guid id) => ChangeAsync(id, null);

    private async Task<IResult> ChangeAsync(Guid id, Input? input)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } actor) return Denied();
        var tenant = actor.TenantId;
        return await new TenantCatalogMutation(HttpContext, actor, "resources").ChangeAsync(id, AuditObjectType.ApiResource,
            input is null ? AuditAction.Delete : AuditAction.Update, async version =>
            {
                var row = await FindAsync(tenant, id);
                if (row is null) return NotFoundResource();
                if (Reserved(row.Name)) return new(Status: 403, Error: "resource_access_denied");
                if (Detail(row).Version != version) return new(Status: 412, Error: "stale_version");
                if (input is null)
                {
                    if (await Database.Scopes.AnyAsync(scope => scope.TenantId == tenant &&
                        scope.ResourceId == id, CancellationToken))
                    {
                        return new(Status: 409, Error: "resource_in_use");
                    }

                    Database.ApiResources.Remove(row);
                    return new(id);
                }

                var changed = Map(tenant, id, input, row.RequireDPoP);
                if (changed is null) return new(Status: 400, Error: "invalid_resource_fields");
                if (row.Name != changed.Name && await Database.Scopes.AnyAsync(scope => scope.TenantId == tenant &&
                     scope.ResourceId == id, CancellationToken)) return new(Status: 409, Error: "resource_in_use");
                Database.Entry(row).CurrentValues.SetValues(changed);
                return Detail(changed);
            });
    }

    private Task<ApiResource?> FindAsync(Guid tenant, Guid id) => Database.ApiResources
        .SingleOrDefaultAsync(row => row.TenantId == tenant && row.ResourceId == id, CancellationToken);

    private ApiResource? Map(Guid tenant, Guid id, Input input, bool requireDPoP)
    {
        var policy = input.TokenFormat switch { "jwt" => "signed", "jwe" => "encrypted", "opaque" => "opaque", _ => null };
        if (policy is null || !Text(input.Name) || !Text(input.Audience) || Reserved(input.Audience) ||
            input.Audience.Any(char.IsWhiteSpace) ||
            policy == "encrypted" && HttpContext.RequestServices.GetRequiredService<ResourceEncryptionKeys>()
                .Find(tenant, input.Audience, clock.GetUtcNow()) is null) return null;
        return new(id, tenant, input.Audience, policy) { DisplayName = input.Name, RequireDPoP = requireDPoP };
    }

    private bool Reserved(string audience) => new[] { settings.TenantManagementAudience, settings.InternalTenantOperationsAudience,
        settings.EmployeePortalAudience }.Contains(audience, StringComparer.OrdinalIgnoreCase);

    private static bool Text(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200 && !value.Any(char.IsControl);

    private static Resource Describe(ApiResource row) => new(row.ResourceId, row.DisplayName ?? row.Name, row.Name,
        row.TokenPolicy switch { "signed" => "jwt", "encrypted" => "jwe", _ => row.TokenPolicy });

    private static ResourceMutation Detail(ApiResource row) => new(row.ResourceId, Describe(row), TenantCatalogMutation.Digest(row));
    private static ResourceMutation NotFoundResource() => new(Status: 404, Error: "resource_not_found");
    private IResult Denied() => TenantApiAccess.Denied(HttpContext, "resource_access_denied");

    public sealed record Resource(Guid Id, string Name, string Audience, string TokenFormat);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record Input(string Name, string Audience, string TokenFormat);
}
