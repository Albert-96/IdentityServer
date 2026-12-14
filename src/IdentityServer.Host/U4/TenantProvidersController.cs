using System.Text.Json.Serialization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Identity;
using IdentityServer.Host.U2;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProviderMutation = IdentityServer.Host.U4.TenantCatalogMutation.Mutation<IdentityServer.Host.U4.TenantProvidersController.Provider>;

namespace IdentityServer.Host.U4;

[ApiController]
[Route("api/v1/identity-providers")]
public sealed class TenantProvidersController(IAccountProviderApproval approval, IConfiguration configuration) : ControllerBase
{
    private const string DefaultClaimMapping = """{"email":"email","verified":"email_verified"}""";
    private TenantDbContext Database => HttpContext.RequestServices.GetRequiredService<TenantDbContext>();
    private AccountModuleOptions Options => HttpContext.RequestServices.GetRequiredService<IOptions<AccountModuleOptions>>().Value;
    private CancellationToken CancellationToken => HttpContext.RequestAborted;

    [HttpGet]
    public async Task<IResult> ListAsync([FromQuery] string? cursor, [FromQuery] int limit = 50)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageProviders) is not { } actor) return Denied();
        if (limit is < 1 or > 100 || !TenantApiAccess.TryReadCursor(HttpContext, actor, "identity-providers", cursor, out var after))
            return TenantApiAccess.Problem(400, "invalid_page");
        var query = Database.IdentityProviders.AsNoTracking().Where(row => row.TenantId == actor.TenantId);
        if (after != Guid.Empty) query = query.Where(row => row.ProviderId.CompareTo(after) > 0);
        var page = await query.OrderBy(row => row.ProviderId).Take(limit + 1).ToArrayAsync(CancellationToken);
        var items = page.Take(limit).Select(Describe).ToArray();
        return page.Length > limit
            ? Results.Ok(new { items, nextCursor = TenantApiAccess.WriteCursor(HttpContext, actor, "identity-providers", page[limit - 1].ProviderId) })
            : Results.Ok(new { items });
    }

    [HttpGet("{id:guid}")]
    public async Task<IResult> ReadAsync(Guid id)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageProviders) is not { } actor) return Denied();
        var row = await FindAsync(actor.TenantId, id);
        return new TenantCatalogMutation(HttpContext, actor, "identity-providers").Write(row is null ? Missing() : Detail(row), false);
    }

    [HttpPost]
    public async Task<IResult> CreateAsync([FromBody] Input input)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageProviders) is not { } actor) return Denied();
        if (!Options.CredentialWritesReady) return TenantApiAccess.Problem(503, "account_writes_unavailable");
        var tenant = actor.TenantId;
        return await new TenantCatalogMutation(HttpContext, actor, "identity-providers").CreateAsync(input,
            AuditObjectType.IdentityProvider, async () =>
            {
                var matched = Options.ApprovedProviders.GetValueOrDefault(tenant.ToString("D"))?
                    .Where(pair => pair.Value.Issuer == input.Issuer).Select(pair => pair.Key).ToArray();
                if (matched is not [var configuredId] || !Guid.TryParseExact(configuredId, "D", out var id) ||
                    Map(tenant, id, input, DefaultClaimMapping, 1) is not { } row)
                {
                    return new ProviderMutation(Status: 400, Error: "invalid_provider_fields");
                }
                if (await FindAsync(tenant, id) is not null)
                    return new ProviderMutation(Status: 409, Error: "provider_exists");
                Database.IdentityProviders.Add(row);
                return Detail(row);
            });
    }

    [HttpPut("{id:guid}")]
    public Task<IResult> ReplaceAsync(Guid id, [FromBody] Input input) => ChangeAsync(id, input);

    [HttpDelete("{id:guid}")]
    public Task<IResult> DeleteAsync(Guid id) => ChangeAsync(id, null);

    private async Task<IResult> ChangeAsync(Guid id, Input? input)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageProviders) is not { } actor) return Denied();
        if (!Options.CredentialWritesReady) return TenantApiAccess.Problem(503, "account_writes_unavailable");
        var tenant = actor.TenantId;
        return await new TenantCatalogMutation(HttpContext, actor, "identity-providers").ChangeAsync(id,
            AuditObjectType.IdentityProvider, input is null ? AuditAction.Delete : AuditAction.Update, async revision =>
            {
                var row = await FindAsync(tenant, id);
                if (row is null) return Missing();
                if (Version(row) != revision) return new(Status: 412, Error: "stale_version");
                var hasLinks = await Database.UserLogins.AnyAsync(login => login.TenantId == tenant &&
                    login.ProviderId == id, CancellationToken);
                if (input is null)
                {
                    if (hasLinks) return new(Status: 409, Error: "provider_in_use");
                    Database.IdentityProviders.Remove(row);
                    return new(id);
                }
                if (hasLinks && (row.Authority != input.Issuer || row.ClientId != input.ClientId))
                    return new(Status: 409, Error: "provider_in_use");
                if (row.Revision == long.MaxValue || Map(tenant, id, input, row.ClaimMapping, row.Revision + 1) is not { } changed)
                    return new(Status: 400, Error: "invalid_provider_fields");
                Database.Entry(row).CurrentValues.SetValues(changed);
                return Detail(changed);
            });
    }

    private TenantIdentityProvider? Map(Guid tenant, Guid id, Input input, string claimMapping, long revision)
    {
        if (string.IsNullOrWhiteSpace(input.DisplayName) || input.DisplayName.Length > 200 ||
            input.DisplayName.Any(char.IsControl) || input.Issuer is not { Length: > 0 and <= 512 } ||
            input.ClientId is not { Length: > 0 and <= 200 }) return null;
        if (input.ClientCredentialRef is { } reference && !ProviderSecretReference.IsApproved(configuration, tenant, id, reference))
            return null;
        var row = new TenantIdentityProvider(tenant, id, input.Issuer, input.ClientId, input.ClientCredentialRef,
            claimMapping, input.Enabled ? IdentityProviderStatus.Enabled : IdentityProviderStatus.Disabled, revision)
        {
            DisplayName = input.DisplayName,
        };
        return approval.Permits(row) ? row : null;
    }

    private Task<TenantIdentityProvider?> FindAsync(Guid tenant, Guid id) => Database.IdentityProviders
        .SingleOrDefaultAsync(row => row.TenantId == tenant && row.ProviderId == id, CancellationToken);

    private static string Version(TenantIdentityProvider row) => TenantCatalogMutation.Digest(row);
    private static Provider Describe(TenantIdentityProvider row) => new(row.ProviderId, row.DisplayName ?? row.Authority,
        row.Authority, row.ClientId, row.Status == IdentityProviderStatus.Enabled);
    private static ProviderMutation Detail(TenantIdentityProvider row) => new(row.ProviderId, Describe(row), Version(row));
    private static ProviderMutation Missing() => new(Status: 404, Error: "provider_not_found");
    private IResult Denied() => TenantApiAccess.Denied(HttpContext, "provider_access_denied");

    public sealed record Provider(Guid Id, string DisplayName, string Issuer, string ClientId, bool Enabled);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record Input(string DisplayName, string Issuer, string ClientId, bool Enabled, string? ClientCredentialRef);
}

internal static class ProviderSecretReference
{
    internal static bool IsApproved(IConfiguration configuration, Guid tenant, Guid provider, string reference) =>
        reference is { Length: > 0 and <= 128 } &&
        reference.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_') &&
        configuration[$"IdentityServer:Accounts:ProviderSecrets:{tenant:D}:{provider:D}:{reference}"] is { Length: > 0 };
}
