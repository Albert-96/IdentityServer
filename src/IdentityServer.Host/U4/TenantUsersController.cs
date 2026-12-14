using System.Text.Json;
using System.Text.Json.Serialization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Identity;
using IdentityServer.Host.U1;
using IdentityServer.Host.U2;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UserMutation = IdentityServer.Host.U4.TenantCatalogMutation.Mutation<IdentityServer.Infrastructure.Persistence.ManagedUser>;

namespace IdentityServer.Host.U4;

[ApiController]
[Route("api/v1/users")]
public sealed class TenantUsersController : ControllerBase
{
    private CancellationToken CancellationToken => HttpContext.RequestAborted;
    private IServiceProvider Services => HttpContext.RequestServices;
    private TenantDbContext Database => Services.GetRequiredService<TenantDbContext>();
    private TimeProvider Clock => Services.GetRequiredService<TimeProvider>();
    private bool WritesReady => Services.GetRequiredService<IOptions<AccountModuleOptions>>().Value.CredentialWritesReady;

    [HttpGet]
    public async Task<IResult> ListAsync([FromQuery] string? cursor, [FromQuery] int limit = 50)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageAccounts) is not { } administrator)
        {
            return TenantApiAccess.Denied(HttpContext, "account_access_denied");
        }

        if (limit is < 1 or > 100 || !TenantApiAccess.TryReadCursor(HttpContext, administrator, "users", cursor, out var after))
        {
            return TenantApiAccess.Problem(400, "invalid_page");
        }

        var page = await HttpContext.RequestServices.GetRequiredService<TenantApiUserAdministration>()
            .ListAsync(administrator.TenantId, after, limit + 1, HttpContext.RequestAborted);
        return page.Length > limit
            ? Results.Ok(new { items = page[..limit], nextCursor = TenantApiAccess.WriteCursor(HttpContext, administrator, "users", page[limit - 1].Id) })
            : Results.Ok(new { items = page });
    }

    [HttpGet("{userId:guid}")]
    public async Task<IResult> ReadAsync(Guid userId)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageAccounts) is not { } administrator)
        {
            return TenantApiAccess.Denied(HttpContext, "account_access_denied");
        }

        var state = await HttpContext.RequestServices.GetRequiredService<TenantApiUserAdministration>()
            .ReadAsync(administrator.TenantId, userId, HttpContext.RequestAborted);
        return state is null ? TenantApiAccess.Problem(404, "account_not_found") : Write(state);
    }

    [HttpPost]
    public async Task<IResult> CreateAsync([FromBody] UserInput input)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageAccounts) is not { } administrator)
            return TenantApiAccess.Denied(HttpContext, "account_access_denied");
        if (!WritesReady) return TenantApiAccess.Problem(503, "account_writes_unavailable");
        if (input.DisplayName is { } name && !ValidDisplayName(name)) return TenantApiAccess.Problem(400, "invalid_account_fields");
        var activation = Services.GetRequiredService<AccountActivation>();
        return await new TenantCatalogMutation(HttpContext, administrator, "users").CreateAsync(input,
            AuditObjectType.Account, () =>
            {
                if (activation.PrepareInvitation(administrator.TenantId, Guid.NewGuid(), input.Email) is not { } prepared)
                    return Task.FromResult(new UserMutation(Status: 400, Error: "invalid_account_fields"));
                prepared.User.DisplayName = input.DisplayName;
                Database.Users.Add(prepared.User);
                Database.Invitations.Add(prepared.Invitation);
                var state = TenantApiUserAdministration.DescribeState(prepared.User, Clock.GetUtcNow());
                return Task.FromResult(new UserMutation(prepared.User.UserId, state.User, state.Revision[1..^1],
                    DeferredWork: JsonSerializer.Serialize(prepared.Message)));
            }, async work => JsonSerializer.Deserialize<AccountMessage>(work) is { } message &&
                await TenantApiUserAdministration.VisibleUsers(Database, administrator.TenantId)
                    .AnyAsync(user => user.UserId == message.Action.UserId, CancellationToken) &&
                await Services.GetRequiredService<IAccountMessageSender>().DeliverAsync(message, CancellationToken) == AccountDeliveryStatus.Accepted);
    }

    [HttpPut("{userId:guid}")]
    public async Task<IResult> ReplaceAsync(Guid userId, [FromBody] UserUpdate input)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageAccounts) is not { } administrator)
            return TenantApiAccess.Denied(HttpContext, "account_access_denied");
        if (!WritesReady) return TenantApiAccess.Problem(503, "account_writes_unavailable");
        if (!ValidDisplayName(input.DisplayName)) return TenantApiAccess.Problem(400, "invalid_account_fields");
        return await new TenantCatalogMutation(HttpContext, administrator, "users").ChangeAsync(userId,
            AuditObjectType.Account, AuditAction.Update, async revision =>
            {
                var account = await FindUserAsync(administrator.TenantId, userId);
                if (account is null) return new UserMutation(Status: 404, Error: "account_not_found");
                var now = Clock.GetUtcNow();
                if (TenantApiUserAdministration.DescribeState(account, now).Revision[1..^1] != revision)
                    return new UserMutation(Status: 412, Error: "stale_version");
                account.DisplayName = input.DisplayName;
                var updated = TenantApiUserAdministration.DescribeState(account, now);
                return new UserMutation(userId, updated.User, updated.Revision[1..^1]);
            });
    }

    [HttpDelete("{userId:guid}")]
    public async Task<IResult> DeleteAsync(Guid userId)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageAccounts) is not { } administrator)
            return TenantApiAccess.Denied(HttpContext, "account_access_denied");
        if (!WritesReady) return TenantApiAccess.Problem(503, "account_writes_unavailable");
        var matches = Request.Headers.IfMatch;
        if (matches.Count == 0) return TenantApiAccess.Problem(428, "version_required");
        if (matches.Count != 1 || matches[0] is not { Length: 66 } revision || revision[0] != '"' ||
            revision[^1] != '"' || !revision[1..^1].All(char.IsAsciiHexDigit))
            return TenantApiAccess.Problem(400, "invalid_version");
        var tenant = administrator.TenantId;
        var account = await FindUserAsync(tenant, userId);
        if (account is null) return TenantApiAccess.Problem(404, "account_not_found");
        if (TenantApiUserAdministration.DescribeState(account, Clock.GetUtcNow()).Revision != revision)
            return TenantApiAccess.Problem(412, "stale_version");

        var requestId = await Database.PrivacyRequests.AsNoTracking().Where(row => row.TenantId == tenant &&
            row.SubjectId == userId && row.Operation == PrivacyOperation.Erase && row.VerifiedAt != null && row.PolicyRevision != null &&
            (row.Status == PrivacyRequestStatus.Verified || row.Status == PrivacyRequestStatus.RetryRequired ||
             row.Status == PrivacyRequestStatus.Processing))
            .OrderByDescending(row => row.VerifiedAt).ThenBy(row => row.RequestId)
            .Select(row => (Guid?)row.RequestId).FirstOrDefaultAsync(CancellationToken);
        if (requestId is null) return TenantApiAccess.Problem(409, "verified_erasure_required");

        var result = await Services.GetRequiredService<IAccountAdministration>().ManageUserAsync(administrator.Session,
            new(requestId.Value, userId, AccountUserCommand.Delete, ExpectedVersion: account.CredentialVersion), CancellationToken);
        return result.Status switch
        {
            AccountManagementStatus.Completed => Results.NoContent(),
            AccountManagementStatus.Denied => TenantApiAccess.Problem(403, "account_access_denied"),
            AccountManagementStatus.VersionConflict => TenantApiAccess.Problem(412, "stale_version"),
            AccountManagementStatus.NotFound => TenantApiAccess.Problem(404, "account_not_found"),
            _ => TenantApiAccess.Problem(503, "account_erasure_pending"),
        };
    }

    [HttpPost("{userId:guid}/disable")]
    public Task<IResult> DisableAsync(Guid userId) => ChangeAsync(userId, AccountUserCommand.Disable);

    [HttpPost("{userId:guid}/enable")]
    public Task<IResult> EnableAsync(Guid userId) => ChangeAsync(userId, AccountUserCommand.Enable);

    [HttpPost("{userId:guid}/unlock")]
    public Task<IResult> UnlockAsync(Guid userId) => ChangeAsync(userId, AccountUserCommand.Unlock);

    [HttpPost("{userId:guid}/require-password-reset")]
    public Task<IResult> RequirePasswordResetAsync(Guid userId) => ChangeAsync(userId, AccountUserCommand.RequirePasswordReset);

    private async Task<IResult> ChangeAsync(Guid userId, AccountUserCommand command)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageAccounts) is not { } administrator)
        {
            return TenantApiAccess.Denied(HttpContext, "account_access_denied");
        }

        var matches = Request.Headers.IfMatch;
        if (matches.Count == 0)
        {
            return TenantApiAccess.Problem(428, "version_required");
        }

        var keys = Request.Headers["Idempotency-Key"];
        if (matches.Count != 1 || matches[0] is not { Length: 66 } tag || tag[0] != '"' || tag[^1] != '"' ||
            !tag[1..^1].All(char.IsAsciiHexDigit) || keys.Count != 1 || keys[0] is not { Length: > 0 and <= 128 } key ||
            !key.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'))
        {
            return TenantApiAccess.Problem(400, "invalid_request_precondition");
        }

        var actor = new AdministrativeActor(administrator.Session.UserId, BrowserResponses.TraceId());
        if (!WritesReady)
        {
            return TenantApiAccess.Problem(503, "account_writes_unavailable");
        }

        var outcome = await HttpContext.RequestServices.GetRequiredService<TenantApiUserAdministration>()
            .ChangeAsync(administrator.TenantId, actor, administrator.ClientId, userId, command, tag, key, HttpContext.RequestAborted);
        return outcome.Result is { } result ? Write(result) : TenantApiAccess.Problem(outcome.Status, outcome.Error!);
    }

    private IResult Write(ManagedUserState state)
    {
        Response.Headers.ETag = state.Revision;
        return Results.Ok(state.User);
    }

    private Task<TenantUser?> FindUserAsync(Guid tenant, Guid id) =>
        TenantApiUserAdministration.VisibleUsers(Database, tenant).SingleOrDefaultAsync(row => row.UserId == id, CancellationToken);

    private static bool ValidDisplayName(string value) => value is { Length: <= 200 } && !value.Any(char.IsControl);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record UserInput(string Email, string? DisplayName);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record UserUpdate(string DisplayName);
}
