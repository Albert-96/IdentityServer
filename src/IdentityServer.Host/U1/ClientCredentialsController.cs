using System.Security.Cryptography;
using System.Text;
using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Authorization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace IdentityServer.Host.U1;

[ApiController]
[Route("api/u1/admin/clients/{clientId}")]
public sealed class ClientCredentialsController(
    ISharedAuthorizationState sessions, TimeProvider clock, IssuerSettings settings,
    IAntiforgery antiforgery, AuditSubmissionService audit) : ControllerBase
{
    [HttpGet]
    public async Task<IResult> ReadAsync(string clientId, Guid? credentialOperationId = null)
    {
        Response.Headers.CacheControl = "no-store";
        var (session, failure) = await AuthorizeAsync();
        if (session is null)
        {
            return failure!;
        }

        if (credentialOperationId == Guid.Empty)
        {
            return Error(StatusCodes.Status400BadRequest, "invalid_operation_id");
        }

        var credentials = HttpContext.RequestServices.GetRequiredService<IClientCredentials>();
        var view = await credentials.ReadAsync(session.TenantId, clientId, credentialOperationId, HttpContext.RequestAborted);
        if (view is null)
        {
            return Error(StatusCodes.Status404NotFound, "client_not_found");
        }

        Response.Headers.ETag = Quote(view.Version);
        return Results.Ok(new
        {
            clientId,
            activeCredentials = view.Credentials.Select(credential => new
            {
                secretId = credential.CredentialId,
                state = credential.Status == ClientCredentialStatus.Current ? "current" : "overlap",
                expiresAt = credential.ExpiresAt,
            }),
            queriedOperation = view.Operation is { } operation ? new
            {
                id = operation.Id,
                status = operation.CredentialId.HasValue ? "committed" : "not_recorded",
                secretId = operation.CredentialId,
                recoveryEligible = operation.RecoveryEligible,
            } : null,
        });
    }

    [HttpPost("rotate-secret")]
    public Task<IResult> RotateAsync(string clientId) => ChangeAsync(clientId, null);

    [HttpPost("recover-secret")]
    public Task<IResult> RecoverAsync(string clientId, SecretRecoveryInput input) =>
        ChangeAsync(clientId, input.LostOperationId);

    private async Task<IResult> ChangeAsync(string clientId, Guid? lostOperationId)
    {
        Response.Headers.CacheControl = "no-store";
        var (session, failure) = await AuthorizeAsync();
        if (session is null)
        {
            return failure!;
        }

        if (!await BrowserResponses.HasAntiforgeryAsync(HttpContext, antiforgery))
        {
            return BrowserResponses.AntiforgeryRejected();
        }

        var versions = Request.Headers.IfMatch;
        if (versions.Count == 0)
        {
            return Error(StatusCodes.Status428PreconditionRequired, "version_required");
        }

        var operations = Request.Headers["Credential-Operation-Id"];
        if (versions.Count != 1 || versions[0] is not { Length: > 2 and <= 128 } version ||
            version[0] != '"' || version[^1] != '"' || version.AsSpan(1, version.Length - 2).Contains('"') ||
            operations.Count != 1 || !Guid.TryParseExact(operations[0], "D", out var operationId) ||
            operationId == Guid.Empty || lostOperationId == Guid.Empty || lostOperationId == operationId)
        {
            return Error(StatusCodes.Status400BadRequest, "invalid_credential_precondition");
        }

        var credentials = HttpContext.RequestServices.GetRequiredService<IClientCredentials>();
        var cancellationToken = HttpContext.RequestAborted;
        ClientCredentialChange change;
        if (lostOperationId is { } lost)
        {
            change = await credentials.RecoverAsync(session.TenantId, clientId, version[1..^1], operationId, lost, cancellationToken);
        }
        else if (settings.ClientCredentialOverlap is { } overlap)
        {
            change = await credentials.RotateAsync(session.TenantId, clientId, version[1..^1], operationId, overlap, cancellationToken);
        }
        else
        {
            return Error(StatusCodes.Status503ServiceUnavailable, "credential_rotation_unavailable");
        }

        if (change.Issue is not { } issued)
        {
            return change.Result switch
            {
                ClientCredentialResult.NotFound => Error(StatusCodes.Status404NotFound, "client_not_found"),
                ClientCredentialResult.VersionConflict => Error(StatusCodes.Status412PreconditionFailed, "credential_version_conflict"),
                ClientCredentialResult.AlreadyRecorded => Error(StatusCodes.Status409Conflict, "credential_operation_already_recorded"),
                _ => Error(StatusCodes.Status409Conflict, "credential_state_conflict"),
            };
        }

        var eventKey = SHA256.HashData(Encoding.ASCII.GetBytes($"{session.TenantId:N}{issued.ApplicationId:N}{issued.OperationId:N}"));
        var entry = new AuditEvent(new Guid(eventKey.AsSpan(0, 16)), AuditScope.Tenant, AuditEventType.ClientCredentialChanged,
            AuditOutcome.Succeeded, clock.GetUtcNow(), BrowserResponses.TraceId(), session.TenantId, session.UserId,
            issued.ApplicationId, null, null, AuditAction.Update, AuditObjectType.Client);
        var outcome = await audit.SubmitAsync(entry, CancellationToken.None);
        Response.Headers.ETag = Quote(issued.Version);
        return Results.Ok(new
        {
            secretId = issued.CredentialId,
            clientSecret = issued.Secret,
            credentialOperationId = issued.OperationId,
            previousSecretExpiresAt = issued.OverlapDeadline,
            auditRecoveryId = outcome == AuditSubmission.Accepted ? (Guid?)null : entry.EventId,
        });
    }

    private async Task<(SharedSession? Session, IResult? Failure)> AuthorizeAsync()
    {
        var services = HttpContext.RequestServices;
        var cancellationToken = HttpContext.RequestAborted;
        var session = await BrowserResponses.SignedInSessionAsync(HttpContext, sessions, clock);
        if (session is null)
        {
            return (null, Results.Unauthorized());
        }

        if (!await services.GetRequiredService<ITenantAccounts>()
            .HasClientCredentialPermissionAsync(session.TenantId, session.UserId, cancellationToken) ||
            !services.GetRequiredService<AccountSessions>().Satisfies(session,
                services.GetRequiredService<AccountPolicies>().RequiredAssurance(session.TenantId, null), null))
        {
            return (null, Error(StatusCodes.Status403Forbidden, "credential_permission_required"));
        }

        return (session, null);
    }

    private static IResult Error(int statusCode, string code) => Results.Json(new { error = code }, statusCode: statusCode);
    private static string Quote(string value) => $"\"{value}\"";

    public sealed record SecretRecoveryInput(Guid LostOperationId);
}
