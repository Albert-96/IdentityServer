using System.Security.Cryptography;
using System.Text;
using IdentityServer.Application.Audit;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Domain.Audit;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class ClientTokenRevocation(TenantBinding binding, TenantDbContext database, IClientRegistry clients,
    AuditSubmissionService audit, TimeProvider clock, ILogger<ClientTokenRevocation> logger)
    : IOpenIddictServerHandler<HandleRevocationRequestContext>
{
    public async ValueTask HandleAsync(HandleRevocationRequestContext context)
    {
        var cancellationToken = context.CancellationToken;
        var principal = context.GenericTokenPrincipal;
        if (principal is null || binding.TenantId is not { } tenantId ||
            !Guid.TryParse(principal.GetClaim(IssuerClaims.Tenant), out var claimedTenant) || claimedTenant != tenantId ||
            !Guid.TryParse(principal.GetTokenId(), out var tokenId) ||
            context.Request.ClientId is not { Length: > 0 } clientId ||
            await clients.FindAsync(tenantId, clientId, cancellationToken) is not { } client)
        {
            context.Reject(Errors.InvalidToken);
            return;
        }

        // Native validation already authenticated the client. The storage query
        // additionally requires that this exact registration owns the token.
        var revision = Guid.NewGuid().ToString("N");
        var changed = await database.Tokens.Where(token => token.TenantId == tenantId && token.Id == tokenId &&
                EF.Property<Guid?>(token, "ApplicationId") == client.ApplicationId &&
                (token.Type == TokenTypeIdentifiers.AccessToken || token.Type == TokenTypeIdentifiers.RefreshToken) &&
                token.Status == Statuses.Valid)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.Status, Statuses.Revoked)
                .SetProperty(token => token.ConcurrencyToken, revision), cancellationToken);
        if (changed != 1)
        {
            // Preserve the same empty success for already-revoked or unknown
            // tokens. OpenIddict applies RFC 7009's response normalization.
            context.Reject(Errors.InvalidToken);
            return;
        }

        var identity = SHA256.HashData(Encoding.ASCII.GetBytes($"protocol-revocation:{tenantId:N}:{tokenId:N}"));
        var entry = new AuditEvent(new Guid(identity.AsSpan(0, 16)), AuditScope.Tenant, AuditEventType.TokenRevocation,
            AuditOutcome.Succeeded, clock.GetUtcNow(), BrowserResponses.TraceId(), tenantId,
            null, tokenId, null, null, AuditAction.Revoke, AuditObjectType.Token);
        if (await audit.SubmitAsync(entry, CancellationToken.None) != AuditSubmission.Accepted)
        {
            logger.LogError("Client token revocation committed with audit delivery failure for event {AuditEventId}.", entry.EventId);
            context.Reject(Errors.TemporarilyUnavailable);
        }
    }
}
