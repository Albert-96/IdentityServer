using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Application.Authorization;
using Microsoft.AspNetCore.Identity;

namespace IdentityServer.Application.Identity;

public enum ActivationStatus { Complete, InvalidOrExpired, InvalidFields, Unavailable }
public sealed record InvitationResult(ActivationStatus Status, AccountDeliveryStatus? Delivery, Guid? AuditRecoveryId = null);
public sealed record SupportInvitationActor(Guid LocalSubjectId, Guid EmployeeId, string TraceId, DateTimeOffset Timestamp);
public sealed record PreparedAccountInvitation(Invitation Invitation, TenantUser User, AccountMessage Message);

public sealed class AccountActivation(IAccountActivationStore store, ITenantAccounts accounts,
    AccountProofProtection proofs, AccountPolicies policies, IPasswordHasher<TenantUser> hasher,
    IAccountMessageSender messages, TimeProvider clock)
{
    public const string InvitationPurpose = "invitation";

    public Task<InvitationResult> CreateInvitationAsync(Guid tenantId, Guid invitationId, string? email,
        CancellationToken cancellationToken) => CreateInvitationCoreAsync(tenantId, invitationId, email, null, cancellationToken);

    public Task<InvitationResult> CreateSupportInvitationAsync(Guid tenantId, Guid invitationId, string? email,
        SupportInvitationActor actor, CancellationToken cancellationToken) =>
        CreateInvitationCoreAsync(tenantId, invitationId, email, actor, cancellationToken);

    private async Task<InvitationResult> CreateInvitationCoreAsync(Guid tenantId, Guid invitationId, string? email,
        SupportInvitationActor? actor, CancellationToken cancellationToken)
    {
        if (PrepareInvitation(tenantId, invitationId, email, actor?.LocalSubjectId) is not { } prepared)
        {
            return new(ActivationStatus.InvalidFields, null);
        }

        var stored = actor is null
            ? await store.TryCreateInvitationAsync(prepared.Invitation, prepared.User, cancellationToken)
            : await store.TryCreateSupportInvitationAsync(prepared.Invitation, prepared.User, actor, cancellationToken);
        if (!stored)
        {
            return new(ActivationStatus.InvalidOrExpired, null);
        }

        var delivery = await DeliverInvitationAsync(prepared, cancellationToken);
        return new(ActivationStatus.Complete, delivery);
    }

    public PreparedAccountInvitation? PrepareInvitation(Guid tenantId, Guid invitationId, string? email,
        Guid? localSupportSubject = null)
    {
        if (tenantId == Guid.Empty || invitationId == Guid.Empty || AccountPolicies.NormalizeEmail(email) is not { } address)
        {
            return null;
        }

        var user = new TenantUser(tenantId, Guid.NewGuid(), address, address.ToUpperInvariant(),
            UserStatus.Invited, AccountKind.Human, null);
        var secret = proofs.NewProof();
        var expiry = clock.GetUtcNow().AddDays(1);
        var invitation = new Invitation(tenantId, invitationId, address, user.UserId, expiry, proofs.Verifier(InvitationPurpose, secret))
        {
            CreatedByUserId = localSupportSubject,
        };
        var action = new AccountActionProof(tenantId, user.UserId, invitationId, secret);
        var message = new AccountMessage(AccountProofProtection.StableIdentity(invitationId, $"{tenantId:N}:{InvitationPurpose}"),
            AccountMessageKind.Invitation, address, action, expiry);
        return new(invitation, user, message);
    }

    public Task<AccountDeliveryStatus> DeliverInvitationAsync(PreparedAccountInvitation invitation, CancellationToken cancellationToken) =>
        messages.DeliverAsync(invitation.Message, cancellationToken);

    public async Task<ActivationStatus> RedeemLocallyAsync(AccountActionProof action, string? password,
        CancellationToken cancellationToken)
    {
        if (await GetInvitationAsync(action, cancellationToken) is not { } invitation ||
            await accounts.FindByIdAsync(action.TenantId, invitation.PendingUserId, cancellationToken) is not
                { Status: UserStatus.Invited, AccountKind: AccountKind.Human, CredentialReference: null } pending ||
            pending.TenantId != action.TenantId)
        {
            return ActivationStatus.InvalidOrExpired;
        }

        if (!policies.AllowsPassword(action.TenantId, password))
        {
            return ActivationStatus.InvalidFields;
        }

        var verifier = hasher.HashPassword(pending, password!);
        return await store.TryRedeemAsync(invitation, clock.GetUtcNow(), verifier, null, cancellationToken)
            ? ActivationStatus.Complete : ActivationStatus.InvalidOrExpired;
    }

    public async Task<ActivationStatus> RedeemAtProviderAsync(AccountActionProof action, ValidatedExternalIdentity identity,
        CancellationToken cancellationToken)
    {
        if (action.TenantId != identity.TenantId || !ValidIdentity(identity) ||
            await GetInvitationAsync(action, cancellationToken) is not { } invitation ||
            !string.Equals(identity.VerifiedEmail, invitation.InviteeEmail, StringComparison.OrdinalIgnoreCase))
        {
            return ActivationStatus.InvalidOrExpired;
        }

        return await store.TryRedeemAsync(invitation, clock.GetUtcNow(), null, identity, cancellationToken)
            ? ActivationStatus.Complete : ActivationStatus.InvalidOrExpired;
    }

    public Task<TenantUser?> ResolveFederatedAccountAsync(ValidatedExternalIdentity identity, CancellationToken cancellationToken) =>
        ValidIdentity(identity) ? store.FindExternalAccountAsync(identity, cancellationToken) : Task.FromResult<TenantUser?>(null);

    public Task<bool> LinkExistingAccountAsync(SharedSession session, ValidatedExternalIdentity identity,
        AccountSessions sessions, CancellationToken cancellationToken) =>
        session.TenantId == identity.TenantId && ValidIdentity(identity)
            ? LinkAuthorizedAccountAsync(session, identity, sessions, cancellationToken)
            : Task.FromResult(false);

    public async Task<Invitation?> GetInvitationAsync(AccountActionProof action, CancellationToken cancellationToken)
    {
        var invitation = await store.ReadInvitationAsync(action.TenantId, action.OperationId, clock.GetUtcNow(), cancellationToken);
        return invitation is not null && invitation.PendingUserId == action.UserId &&
            proofs.Verify(InvitationPurpose, action.Proof, invitation.ProofVerifier) ? invitation : null;
    }

    private async Task<bool> LinkAuthorizedAccountAsync(SharedSession session, ValidatedExternalIdentity identity,
        AccountSessions sessions, CancellationToken cancellationToken) =>
        await sessions.IsSensitiveAccessAsync(session, cancellationToken) &&
        await store.TryLinkAsync(new(session.TenantId, session.UserId), session.CredentialVersion, identity, cancellationToken);

    private static bool ValidIdentity(ValidatedExternalIdentity identity) => identity.TenantId != Guid.Empty &&
        identity.ProviderId != Guid.Empty && identity.ProviderRevision > 0 &&
        identity.Issuer is { Length: > 0 and <= 512 } &&
        identity.Subject is { Length: > 0 and <= 255 } && identity.Subject.All(character => char.IsAscii(character) && !char.IsControl(character));
}
