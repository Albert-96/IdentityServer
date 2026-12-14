using System.Security.Cryptography;
using System.Text.Json;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Host.U4;

[ApiController]
[Route("api/v1/clients")]
public sealed class TenantClientsController : ControllerBase
{
    [HttpGet]
    public async Task<IResult> ListAsync([FromQuery] string? cursor, [FromQuery] int limit = 50)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } administrator)
        {
            return TenantApiAccess.Denied(HttpContext, "client_access_denied");
        }

        if (limit is < 1 or > 100 || !TenantApiAccess.TryReadCursor(HttpContext, administrator, "clients", cursor, out var after))
        {
            return TenantApiAccess.Problem(400, "invalid_page");
        }

        var database = HttpContext.RequestServices.GetRequiredService<TenantDbContext>();
        var clients = database.Applications.AsNoTracking().Where(row => row.TenantId == administrator.TenantId && row.ClientId != null);
        if (after != Guid.Empty) clients = clients.Where(row => row.Id.CompareTo(after) > 0);
        var page = await clients.OrderBy(row => row.Id).Take(limit + 1).ToArrayAsync(HttpContext.RequestAborted);
        var items = new List<ClientRepresentation>(limit);
        foreach (var row in page.Take(limit))
        {
            if (await DescribeClientAsync(row, database, administrator.TenantId) is { } details) items.Add(details.Client);
        }

        return page.Length > limit
            ? Results.Ok(new { items, nextCursor = TenantApiAccess.WriteCursor(HttpContext, administrator, "clients", page[limit - 1].Id) })
            : Results.Ok(new { items });
    }

    [HttpPost("{clientId}/rotate-secret")]
    public Task<IResult> RotateAsync(string clientId) => ChangeSecretAsync(clientId, null);

    [HttpPost("{clientId}/recover-secret")]
    public Task<IResult> RecoverAsync(string clientId, [FromBody] SecretRecovery request) =>
        ChangeSecretAsync(clientId, request.LostOperationId);

    [HttpPut("{clientId}")]
    public Task<IResult> ReplaceAsync(string clientId, [FromBody] ClientUpdate input) =>
        ChangeRegistrationAsync(clientId, new(clientId, input.ClientType, input.DisplayName, input.RedirectUris,
            input.PostLogoutRedirectUris, input.AllowedGrants, input.AllowedScopeIds, input.FirstParty,
            input.TokenEndpointAuthMethod, input.EnabledFeatures, input.JwksUri));

    [HttpDelete("{clientId}")]
    public Task<IResult> DeleteAsync(string clientId) => ChangeRegistrationAsync(clientId, null);

    private async Task<IResult> ChangeRegistrationAsync(string clientId, ClientInput? input)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } administrator)
        {
            return TenantApiAccess.Denied(HttpContext, "client_access_denied");
        }

        var matches = Request.Headers.IfMatch;
        if (matches.Count == 0)
        {
            return TenantApiAccess.Problem(428, "version_required");
        }
        if (matches.Count != 1 || matches[0] is not { Length: > 2 and <= 128 } quote ||
            quote[0] != '"' || quote[^1] != '"')
        {
            return TenantApiAccess.Problem(400, "invalid_version");
        }

        var services = HttpContext.RequestServices;
        var database = services.GetRequiredService<TenantDbContext>();
        var cancellationToken = HttpContext.RequestAborted;
        var tenant = administrator.TenantId;
        var registry = services.GetRequiredService<IClientRegistry>();
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var target = await database.Applications.AsNoTracking().SingleOrDefaultAsync(app => app.TenantId == tenant &&
                app.ClientId == clientId, cancellationToken);
            if (target is null) return TenantApiAccess.Problem(404, "client_not_found");
            if (target.FirstParty) return TenantApiAccess.Problem(403, "client_access_denied");
            var revision = quote[1..^1];
            if (target.ConcurrencyToken != revision) return TenantApiAccess.Problem(412, "stale_version");

            ClientRead? updated = null;
            if (input is not null)
            {
                var registration = await MapAsync(input, database, tenant, cancellationToken);
                if (registration is null || (await services.GetRequiredService<RegisterClient>()
                        .ValidateAsync(tenant, registration, cancellationToken)).Count != 0)
                {
                    return TenantApiAccess.Problem(400, "invalid_client_fields");
                }

                if (!await registry.TryReplaceAsync(RegisterClient.ToRegistration(tenant, registration), revision, cancellationToken))
                {
                    return TenantApiAccess.Problem(409, "client_state_conflict");
                }

                updated = await ReadClientAsync(tenant, clientId) ??
                    throw new InvalidOperationException("A replaced client did not resolve in its originating tenant.");
            }
            else if (!await registry.TryRemoveAsync(tenant, clientId, revision, cancellationToken))
            {
                return TenantApiAccess.Problem(409, "client_state_conflict");
            }

            var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
            var audit = new AuditEvent(Guid.NewGuid(), AuditScope.Tenant, AuditEventType.PlatformAdministration,
                AuditOutcome.Succeeded, now, BrowserResponses.TraceId(), tenant, administrator.Session.UserId,
                target.Id, null, null, input is null ? AuditAction.Delete : AuditAction.Update, AuditObjectType.Client);
            database.AdministrativeAudit.Add(new() { TenantId = tenant, EventId = audit.EventId,
                SafePayload = JsonSerializer.Serialize(audit), CreatedAt = now });
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return updated is null ? Results.NoContent() : Write(updated, false);
        }
        catch (Exception error) when (error is OpenIddictExceptions.ConcurrencyException or DbUpdateConcurrencyException)
        {
            return TenantApiAccess.Problem(412, "stale_version");
        }
    }

    [HttpGet("{clientId}")]
    public async Task<IResult> ReadAsync(string clientId, Guid? credentialOperationId = null)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } administrator)
        {
            return TenantApiAccess.Denied(HttpContext, "client_access_denied");
        }

        var client = await ReadClientAsync(administrator.TenantId, clientId);
        if (client is null)
        {
            return TenantApiAccess.Problem(404, "client_not_found");
        }

        var services = HttpContext.RequestServices;
        var canReadCredentials = await services.GetRequiredService<TenantDbContext>().AdminRoleGrants.AsNoTracking()
            .AnyAsync(grant => grant.TenantScope == administrator.TenantId &&
                grant.PrincipalId == administrator.Session.UserId && grant.Role == AdminRoleGrant.TenantAdmin &&
                grant.Permissions.Contains(AdminRoleGrant.ManageClientCredentials), HttpContext.RequestAborted);
        if (canReadCredentials && await services.GetRequiredService<IClientCredentials>().ReadAsync(
            administrator.TenantId, clientId, credentialOperationId, HttpContext.RequestAborted) is { } credentials)
        {
            client = client with { Client = client.Client with
            {
                ActiveCredentials = credentials.Credentials.Select(credential => new CredentialStatus(
                    credential.CredentialId, credential.Status == ClientCredentialStatus.Current ? "current" : "overlap",
                    credential.ExpiresAt)).ToArray(),
                QueriedOperation = credentials.Operation is { } operation
                    ? new(operation.Id, operation.CredentialId.HasValue ? "committed" : "not_recorded",
                        operation.CredentialId, operation.RecoveryEligible) : null,
            } };
        }

        return Write(client, false);
    }

    private async Task<IResult> ChangeSecretAsync(string clientId, Guid? lostOperation)
    {
        Response.Headers.CacheControl = "no-store";
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.ManageClientCredentials) is not { } administrator)
        {
            return TenantApiAccess.Denied(HttpContext, "credential_access_denied");
        }

        var versions = Request.Headers.IfMatch;
        if (versions.Count == 0)
        {
            return TenantApiAccess.Problem(428, "version_required");
        }

        var ids = Request.Headers["Credential-Operation-Id"];
        if (versions.Count != 1 || versions[0] is not { Length: > 2 and <= 128 } version ||
            version[0] != '"' || version[^1] != '"' || ids.Count != 1 || !Guid.TryParseExact(ids[0], "D", out var operation) ||
            operation == Guid.Empty || lostOperation == operation || lostOperation == Guid.Empty)
        {
            return TenantApiAccess.Problem(400, "invalid_credential_precondition");
        }

        var services = HttpContext.RequestServices;
        var settings = services.GetRequiredService<IssuerSettings>();
        if (lostOperation is null && settings.ClientCredentialOverlap is null)
        {
            return TenantApiAccess.Problem(503, "credential_rotation_unavailable");
        }

        var credentials = services.GetRequiredService<IClientCredentials>();
        var database = services.GetRequiredService<TenantDbContext>();
        var cancellationToken = HttpContext.RequestAborted;
        var tenant = administrator.TenantId;
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = lostOperation is { } lost ?
                await credentials.RecoverAsync(tenant, clientId, version[1..^1], operation, lost, cancellationToken) :
                await credentials.RotateAsync(tenant, clientId, version[1..^1], operation,
                    settings.ClientCredentialOverlap!.Value, cancellationToken);
            if (result.Issue is not { } issue)
            {
                return result.Result switch
                {
                    ClientCredentialResult.NotFound => TenantApiAccess.Problem(404, "client_not_found"),
                    ClientCredentialResult.VersionConflict => TenantApiAccess.Problem(412, "credential_version_conflict"),
                    ClientCredentialResult.AlreadyRecorded => TenantApiAccess.Problem(409, "credential_operation_already_recorded"),
                    _ => TenantApiAccess.Problem(409, "credential_state_conflict"),
                };
            }

            var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
            var audit = new AuditEvent(Guid.NewGuid(), AuditScope.Tenant, AuditEventType.ClientCredentialChanged,
                AuditOutcome.Succeeded, now, BrowserResponses.TraceId(), tenant, administrator.Session.UserId,
                issue.ApplicationId, null, null, AuditAction.Update, AuditObjectType.Client);
            database.AdministrativeAudit.Add(new() { TenantId = tenant, EventId = audit.EventId,
                SafePayload = JsonSerializer.Serialize(audit), CreatedAt = now });
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            Response.Headers.ETag = $"\"{issue.Version}\"";
            return Results.Ok(new { secretId = issue.CredentialId, clientSecret = issue.Secret,
                credentialOperationId = issue.OperationId, previousSecretExpiresAt = issue.OverlapDeadline });
        }
        catch (Exception error) when (error is OpenIddictExceptions.ConcurrencyException or DbUpdateConcurrencyException ||
            error is DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } })
        {
            return TenantApiAccess.Problem(409, "credential_state_conflict");
        }
    }

    [HttpPost]
    public async Task<IResult> CreateAsync([FromBody] ClientInput input)
    {
        if (await TenantApiAccess.AuthorizeAsync(HttpContext, AdminRoleGrant.RegisterClient) is not { } administrator)
        {
            return TenantApiAccess.Denied(HttpContext, "client_access_denied");
        }

        var key = Request.Headers["Idempotency-Key"];
        if (key.Count != 1 || key[0] is not { Length: > 0 and <= 128 } operation ||
            !operation.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'))
        {
            return TenantApiAccess.Problem(400, "idempotency_key_required");
        }

        var tenant = administrator.TenantId;
        var services = HttpContext.RequestServices;
        var database = services.GetRequiredService<TenantDbContext>();
        var cancellationToken = HttpContext.RequestAborted;
        var operationKey = Digest(new { tenant, administrator.Session.UserId, administrator.ClientId, action = "client-create", operation });
        var requestDigest = Digest(input);
        var protector = services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("IdentityServer.TenantManagement.Replay", tenant.ToString("D"), operationKey);
        var clock = services.GetRequiredService<TimeProvider>();
        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
            var replay = await database.TenantApiReplays.AsNoTracking().SingleOrDefaultAsync(row => row.TenantId == tenant &&
                row.OperationKey == operationKey, cancellationToken);
            if (replay is not null)
            {
                if (replay.RequestDigest != requestDigest || replay.ExpiresAt <= clock.GetUtcNow())
                {
                    return TenantApiAccess.Problem(409, "idempotency_key_conflict");
                }

                try
                {
                    var prior = JsonSerializer.Deserialize<ClientRead>(protector.Unprotect(replay.ProtectedResponse));
                    return prior is null ? TenantApiAccess.Problem(503, "idempotency_reconciliation_required") : Write(prior, true);
                }
                catch (Exception error) when (error is CryptographicException or JsonException)
                {
                    return TenantApiAccess.Problem(503, "idempotency_reconciliation_required");
                }
            }

            var registration = await MapAsync(input, database, tenant, cancellationToken);
            if (registration is null)
            {
                return TenantApiAccess.Problem(400, "invalid_client_fields");
            }

            var result = await services.GetRequiredService<RegisterClient>().ExecuteAsync(tenant,
                administrator.Session.UserId, administrator.Session, registration, cancellationToken);
            if (result.Status is not RegistrationStatus.Registered || result.Client is not { } created)
            {
                if (result.Errors is { Count: > 0 } errors)
                {
                    return Results.Problem(statusCode: 400, extensions: new Dictionary<string, object?>
                    {
                        ["code"] = "invalid_client_fields", ["traceId"] = BrowserResponses.TraceId(),
                        ["errors"] = errors.Select(error => new { field = error.Key, code = "invalid_value", message = error.Value }),
                    });
                }

                return result.Status switch
                {
                    RegistrationStatus.Forbidden => TenantApiAccess.Problem(403, "client_access_denied"),
                    RegistrationStatus.Conflict => TenantApiAccess.Problem(409, "client_already_exists"),
                    _ => TenantApiAccess.Problem(400, "invalid_client_fields"),
                };
            }

            var client = await ReadClientAsync(tenant, created.ClientId)
                ?? throw new InvalidOperationException("A registered client did not resolve in its originating tenant.");
            var eventId = Guid.NewGuid();
            var now = clock.GetUtcNow();
            var audit = new AuditEvent(eventId, AuditScope.Tenant, AuditEventType.ClientRegistration, AuditOutcome.Succeeded,
                now, BrowserResponses.TraceId(), tenant, administrator.Session.UserId, created.ApplicationId, null, null,
                AuditAction.Create, AuditObjectType.Client);
            database.AdministrativeAudit.Add(new() { TenantId = tenant, EventId = eventId,
                SafePayload = JsonSerializer.Serialize(audit), CreatedAt = now });
            database.TenantApiReplays.Add(new()
            {
                TenantId = tenant,
                OperationKey = operationKey,
                RequestDigest = requestDigest,
                ProtectedResponse = protector.Protect(JsonSerializer.Serialize(client)),
                ExpiresAt = now.AddMinutes(15),
            });
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Write(client, true);
        }
        catch (SqlException error) when (error.Number == 1205)
        {
            return TenantApiAccess.Problem(409, "idempotency_in_progress");
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 1205 or 2601 or 2627 })
        {
            return TenantApiAccess.Problem(409, "idempotency_in_progress");
        }
    }

    private async Task<ClientRead?> ReadClientAsync(Guid tenant, string clientId)
    {
        var services = HttpContext.RequestServices;
        var cancellationToken = HttpContext.RequestAborted;
        var database = services.GetRequiredService<TenantDbContext>();
        var app = await database.Applications.AsNoTracking().SingleOrDefaultAsync(row => row.TenantId == tenant &&
            row.ClientId == clientId, cancellationToken);
        return app is null ? null : await DescribeClientAsync(app, database, tenant);
    }

    private async Task<ClientRead?> DescribeClientAsync(TenantApplication app, TenantDbContext database, Guid tenant)
    {
        var services = HttpContext.RequestServices;
        var cancellationToken = HttpContext.RequestAborted;
        if (app.ConcurrencyToken is not { Length: > 0 } revision || app.ClientId is not { } clientId ||
            await services.GetRequiredService<IClientRegistry>().FindAsync(tenant, clientId, cancellationToken) is not { } policy)
        {
            return null;
        }

        var ids = await database.Scopes.AsNoTracking().Where(row => row.TenantId == tenant && policy.Scopes.Contains(row.Name!))
            .Select(row => row.Id).ToArrayAsync(cancellationToken);
        var features = new List<string>();
        if (policy.RequireDPoP) features.Add("dpop");
        if (policy.Grants.Contains(GrantTypes.TokenExchange, StringComparer.Ordinal)) features.Add("token_exchange");
        if (JsonSerializer.Deserialize<string[]>(app.Permissions ?? "[]")!.Contains(Permissions.Endpoints.PushedAuthorization))
            features.Add("par");
        var authentication = app.ClientType == ClientTypes.Public ? "none" :
            string.IsNullOrEmpty(app.JsonWebKeySet) ? "client_secret_post" : "private_key_jwt";
        return new(new(policy.ApplicationId, policy.ClientId, app.ClientType!, policy.DisplayName!, policy.RedirectUris,
            policy.PostLogoutRedirectUris, policy.Grants, ids, policy.FirstParty, authentication, features), $"\"{revision}\"");
    }

    private static async Task<RegisterClientInput?> MapAsync(ClientInput input, TenantDbContext database, Guid tenant,
        CancellationToken cancellationToken)
    {
        if (input.AllowedGrants is not { Length: > 0 } || input.EnabledFeatures is null ||
            input.AllowedScopeIds is not { Length: > 0 and <= 20 } || input.RedirectUris is null ||
            input.PostLogoutRedirectUris is null || input.FirstParty || input.JwksUri is not null ||
            input.EnabledFeatures.Any(feature => feature is not ("dpop" or "par" or "token_exchange")))
        {
            return null;
        }

        var main = input.AllowedGrants.Where(grant => grant != GrantTypes.RefreshToken &&
            grant != GrantTypes.TokenExchange).ToArray();
        if (main is not [var grant])
        {
            return null;
        }

        var profile = (input.ClientType, input.TokenEndpointAuthMethod, grant) switch
        {
            (ClientTypes.Public, "none", GrantTypes.AuthorizationCode) =>
                input.RedirectUris.Any(uri => Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.Scheme is not ("http" or "https")) ? "mobile" : "spa",
            (ClientTypes.Public, "none", GrantTypes.DeviceCode) => "device",
            (ClientTypes.Confidential, "client_secret_post", GrantTypes.AuthorizationCode) => "web",
            (ClientTypes.Confidential, "client_secret_post", GrantTypes.ClientCredentials) => "service",
            _ => null,
        };
        if (profile is null)
        {
            return null;
        }

        var names = await database.Scopes.AsNoTracking().Where(row => row.TenantId == tenant && input.AllowedScopeIds.Contains(row.Id))
            .Select(row => row.Name!).ToListAsync(cancellationToken);
        if (names.Count != input.AllowedScopeIds.Length)
        {
            return null;
        }
        if (profile is not ("service" or "device") && !names.Contains(Scopes.OpenId)) names.Add(Scopes.OpenId);
        if (input.AllowedGrants.Contains(GrantTypes.RefreshToken) && !names.Contains(Scopes.OfflineAccess)) names.Add(Scopes.OfflineAccess);
        return new(input.ClientId, input.DisplayName, input.RedirectUris, input.PostLogoutRedirectUris, grant,
            names.ToArray(), profile, input.EnabledFeatures.Contains("dpop"), input.EnabledFeatures.Contains("par"),
            input.EnabledFeatures.Contains("token_exchange"));
    }

    private IResult Write(ClientRead result, bool created)
    {
        Response.Headers.ETag = result.Revision;
        return created ? Results.Created($"/api/v1/clients/{Uri.EscapeDataString(result.Client.ClientId)}", result.Client) :
            Results.Ok(result.Client);
    }

    private static string Digest<T>(T input) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));

    public sealed record ClientInput(string ClientId, string ClientType, string DisplayName, string[] RedirectUris,
        string[] PostLogoutRedirectUris, string[] AllowedGrants, Guid[] AllowedScopeIds, bool FirstParty,
        string TokenEndpointAuthMethod, string[] EnabledFeatures, string? JwksUri);
    public sealed record SecretRecovery(Guid LostOperationId);
    public sealed record ClientUpdate(string ClientType, string DisplayName, string[] RedirectUris,
        string[] PostLogoutRedirectUris, string[] AllowedGrants, Guid[] AllowedScopeIds, bool FirstParty,
        string TokenEndpointAuthMethod, string[] EnabledFeatures, string? JwksUri);

    private sealed record ClientRead(ClientRepresentation Client, string Revision);
    private sealed record ClientRepresentation(Guid Id, string ClientId, string ClientType, string DisplayName,
        IReadOnlyList<string> RedirectUris, IReadOnlyList<string> PostLogoutRedirectUris, IReadOnlyList<string> AllowedGrants,
        Guid[] AllowedScopeIds, bool FirstParty, string TokenEndpointAuthMethod, IReadOnlyList<string> EnabledFeatures)
    {
        public CredentialStatus[]? ActiveCredentials { get; init; }
        public CredentialOperation? QueriedOperation { get; init; }
    }

    private sealed record CredentialStatus(Guid SecretId, string State, DateTimeOffset? ExpiresAt);
    private sealed record CredentialOperation(Guid Id, string Status, Guid? SecretId, bool RecoveryEligible);
}
