using System.Security.Cryptography;
using System.Text;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public sealed record FederationProviderRequest(TenantIdentityProvider Provider, Uri Callback, string Nonce,
    string CodeVerifier, string State);

public interface IAccountFederationProvider
{
    Task<Uri?> BuildAuthorizationUriAsync(FederationProviderRequest request, CancellationToken cancellationToken);
    Task<ValidatedExternalIdentity?> ExchangeAsync(FederationProviderRequest request, string code, CancellationToken cancellationToken);
}

public enum FederationPurpose { BrowserSignIn, Invite, Link }
public sealed record FederationStart(FederationPurpose Purpose, Guid BrowserId, AccountActionProof? Invitation = null);
public sealed record FederationResult(FederationPurpose Purpose, Guid BrowserId, TenantUser? User,
    ValidatedExternalIdentity Identity, ActivationStatus? InviteStatus);

public sealed class AccountFederation(IAccountActivationStore store, AccountActivation activation,
    AccountFactors factors, IAccountFederationProvider provider, AccountProofProtection protection, TimeProvider clock)
{
    private const string Purpose = "external-authentication";

    public async Task<Uri?> BeginAsync(Guid tenantId, Guid providerId, FederationStart start, Uri callback,
        string browserBinding, CancellationToken cancellationToken)
    {
        if (start.BrowserId == Guid.Empty ||
            start.Purpose == FederationPurpose.Invite && (start.Invitation is null ||
                start.Invitation.TenantId != tenantId || await activation.GetInvitationAsync(start.Invitation, cancellationToken) is null) ||
            await store.ReadProviderAsync(tenantId, providerId, cancellationToken) is not { } registration)
        {
            return null;
        }

        var expires = clock.GetUtcNow().AddMinutes(5);
        var ticket = new FederationTicket(Guid.NewGuid(), providerId, registration.Revision, start,
            protection.NewProof(), protection.NewProof(), protection.Verifier(Purpose, browserBinding), callback.AbsoluteUri, expires);
        var state = protection.Seal(tenantId, Purpose, ticket, expires);
        return await provider.BuildAuthorizationUriAsync(new(registration, callback, ticket.Nonce, ticket.CodeVerifier, state),
            cancellationToken);
    }

    public async Task<FederationResult?> CompleteAsync(Guid tenantId, string? state, string? code, Uri callback,
        string browserBinding, CancellationToken cancellationToken)
    {
        var ticket = protection.Open<FederationTicket>(tenantId, Purpose, state);
        if (ticket is null || code is not { Length: > 0 and <= 4096 } || callback.AbsoluteUri != ticket.Callback ||
            !protection.Verify(Purpose, browserBinding, ticket.BrowserBinding) ||
            await store.ReadProviderAsync(tenantId, ticket.ProviderId, cancellationToken) is not { } registration ||
            registration.Revision != ticket.Revision || !await factors.ConsumeOnceAsync(tenantId, ticket.Id, Purpose, ticket.ExpiresAt))
        {
            return null;
        }

        var request = new FederationProviderRequest(registration, callback, ticket.Nonce, ticket.CodeVerifier, state!);
        var identity = await provider.ExchangeAsync(request, code, cancellationToken);
        if (identity is null || identity.TenantId != tenantId || identity.ProviderId != ticket.ProviderId ||
            identity.ProviderRevision != ticket.Revision || identity.Issuer != registration.Authority)
        {
            return null;
        }

        if (ticket.Start.Purpose == FederationPurpose.Invite && ticket.Start.Invitation is { } action)
        {
            var result = await activation.RedeemAtProviderAsync(action, identity, cancellationToken);
            return new(ticket.Start.Purpose, ticket.Start.BrowserId, null, identity, result);
        }

        var user = ticket.Start.Purpose == FederationPurpose.BrowserSignIn
            ? await activation.ResolveFederatedAccountAsync(identity, cancellationToken) : null;
        return new(ticket.Start.Purpose, ticket.Start.BrowserId, user, identity, null);
    }

    public static string CodeChallenge(string verifier) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed record FederationTicket(Guid Id, Guid ProviderId, long Revision, FederationStart Start, string Nonce,
        string CodeVerifier, string BrowserBinding, string Callback, DateTimeOffset ExpiresAt);
}
