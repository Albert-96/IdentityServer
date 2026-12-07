using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace IdentityServer.Application.Identity;

public enum ResetState { Unavailable, InvalidFields, Pending, Complete }
public sealed record ResetCapability(string Value);

public sealed class AccountRecovery(ITenantAccounts accounts, IAccountProofStore store, AccountProofProtection proofs,
    AccountPolicies policies, IPasswordHasher<TenantUser> hasher, IAccountMessageSender messages,
    AccountSessions sessions, TimeProvider clock)
{
    private const string StatusPurpose = "password-reset-status";
    private static readonly TimeSpan ResetWindow = TimeSpan.FromMinutes(20);

    public async Task StartResetAsync(Guid tenantId, string? email, CancellationToken cancellationToken)
    {
        if (AccountPolicies.NormalizeEmail(email) is not { } address ||
            await accounts.FindByEmailAsync(tenantId, address.ToUpperInvariant(), cancellationToken) is not { } member ||
            member.TenantId != tenantId || !CanReset(member))
        {
            return;
        }

        await StartResetForMemberAsync(member, cancellationToken);
    }

    public async Task<ResetCapability?> VerifyResetAsync(AccountActionProof action, CancellationToken cancellationToken)
    {
        if (await VerifyProofAsync(action, AccountProofPurpose.ResetPassword, cancellationToken) is not { } verified)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var token = new StatusTicket(action.UserId, action.OperationId, StatusVerifier(action));
        var candidate = new RecoveryOperation(action.TenantId, action.OperationId, action.UserId, token.Verifier,
            verified.Proof.ExpiresAt) { CredentialVersionCutoff = verified.Member.CredentialVersion };
        var stored = await store.TryOpenRecoveryAsync(verified.Proof, candidate, now, cancellationToken);
        return stored is { Status: RecoveryOperationStatus.Verified } && stored.StatusVerifier == token.Verifier
            ? new(proofs.Seal(action.TenantId, StatusPurpose, token, stored.ExpiresAt)) : null;
    }

    public async Task<ResetState> CompleteResetAsync(AccountActionProof action, string? capability, string? password,
        CancellationToken cancellationToken)
    {
        if (await ReadStatusAsync(action.TenantId, capability, cancellationToken) is not
                { Status: RecoveryOperationStatus.Verified } operation ||
            operation.OperationId != action.OperationId || operation.UserId != action.UserId ||
            operation.StatusVerifier != StatusVerifier(action) ||
            await VerifyProofAsync(action, AccountProofPurpose.ResetPassword, cancellationToken) is not { } verified)
        {
            return ResetState.Unavailable;
        }

        if (!policies.AllowsPassword(action.TenantId, password))
        {
            return ResetState.InvalidFields;
        }

        var passwordVerifier = hasher.HashPassword(verified.Member, password!);
        if (!await store.TryCommitPasswordResetAsync(operation, verified.Member.Email, passwordVerifier, clock.GetUtcNow(), cancellationToken))
        {
            return ResetState.Unavailable;
        }

        return await GetResetStatusAsync(action.TenantId, capability, cancellationToken);
    }

    public async Task<ResetState> GetResetStatusAsync(Guid tenantId, string? capability, CancellationToken cancellationToken)
    {
        var operation = await ReadStatusAsync(tenantId, capability, cancellationToken);
        return operation?.Status switch
        {
            RecoveryOperationStatus.Complete => ResetState.Complete,
            RecoveryOperationStatus.RevocationPending => await store.TryCompleteRevocationAsync(operation,
                clock.GetUtcNow(), TimeSpan.FromMinutes(1), cancellationToken) ? ResetState.Complete : ResetState.Pending,
            RecoveryOperationStatus.Verified => ResetState.Pending,
            _ => ResetState.Unavailable,
        };
    }

    public async Task<AccountDeliveryStatus> StartEmailChangeAsync(SharedSession session, string? newEmail,
        CancellationToken cancellationToken)
    {
        if (!await sessions.IsSensitiveAccessAsync(session, cancellationToken) ||
            await accounts.FindByIdAsync(session.TenantId, session.UserId, cancellationToken) is not { } member)
        {
            return AccountDeliveryStatus.Rejected;
        }

        return await StartEmailChangeForAccountAsync(member, newEmail, cancellationToken);
    }

    public async Task<AccountDeliveryStatus> StartEmailChangeForAccountAsync(TenantUser member, string? newEmail,
        CancellationToken cancellationToken, Guid? requestId = null)
    {
        if (member is not { Status: UserStatus.Active, AccountKind: AccountKind.Human } ||
            AccountPolicies.NormalizeEmail(newEmail) is not { } destination ||
            string.Equals(member.Email, destination, StringComparison.OrdinalIgnoreCase))
        {
            return AccountDeliveryStatus.Rejected;
        }

        var operation = requestId ?? Guid.NewGuid();
        var expiry = clock.GetUtcNow() + ResetWindow;
        var oldProof = BuildProof(member, operation, AccountProofPurpose.ConfirmOldEmail, member.Email, expiry);
        var newProof = BuildProof(member, operation, AccountProofPurpose.ConfirmNewEmail, destination, expiry);
        if (!await store.TryCreateProofsAsync(new(member.TenantId, member.UserId), member.CredentialVersion,
            [oldProof.Stored, newProof.Stored], cancellationToken))
        {
            return AccountDeliveryStatus.Unavailable;
        }

        var oldDelivery = await DeliverAsync(oldProof, AccountMessageKind.ConfirmOldEmail, member.Email, cancellationToken);
        var newDelivery = await DeliverAsync(newProof, AccountMessageKind.ConfirmNewEmail, destination, cancellationToken);
        return oldDelivery == AccountDeliveryStatus.Accepted && newDelivery == AccountDeliveryStatus.Accepted
            ? AccountDeliveryStatus.Accepted : AccountDeliveryStatus.Unavailable;
    }

    public async Task<bool> ConfirmEmailChangeAsync(AccountActionProof action, AccountProofPurpose purpose,
        CancellationToken cancellationToken)
    {
        if (purpose is not (AccountProofPurpose.ConfirmOldEmail or AccountProofPurpose.ConfirmNewEmail))
        {
            return false;
        }

        var pending = await store.ReadEmailProofsAsync(new(action.TenantId, action.UserId), action.OperationId,
            clock.GetUtcNow(), cancellationToken);
        var candidate = pending.SingleOrDefault(proof => proof.Purpose == purpose && proof.Status == AccountProofStatus.Pending);
        if (candidate is null || !proofs.Verify(purpose.ToString(), action.Proof, candidate.ProofVerifier) ||
            EmailBinding(pending, AccountProofPurpose.ConfirmOldEmail) is not { } oldAddress ||
            EmailBinding(pending, AccountProofPurpose.ConfirmNewEmail) is not { } newAddress)
        {
            return false;
        }

        return await store.TryConfirmEmailAsync(candidate, oldAddress, newAddress, newAddress.ToUpperInvariant(),
            clock.GetUtcNow(), cancellationToken);
    }

    private async Task StartResetForMemberAsync(TenantUser member, CancellationToken cancellationToken)
    {
        var proof = BuildProof(member, Guid.NewGuid(), AccountProofPurpose.ResetPassword, member.Email, clock.GetUtcNow() + ResetWindow);
        if (await store.TryCreateProofsAsync(new(member.TenantId, member.UserId), member.CredentialVersion,
            [proof.Stored], cancellationToken))
        {
            await DeliverAsync(proof, AccountMessageKind.PasswordReset, member.Email, cancellationToken);
        }
    }

    private async Task<(AccountProof Proof, TenantUser Member)?> VerifyProofAsync(AccountActionProof action,
        AccountProofPurpose purpose, CancellationToken cancellationToken)
    {
        var proof = await store.ReadProofAsync(new(action.TenantId, action.UserId), action.OperationId,
            purpose, clock.GetUtcNow(), cancellationToken);
        if (proof is null || !proofs.Verify(purpose.ToString(), action.Proof, proof.ProofVerifier) ||
            await accounts.FindByIdAsync(action.TenantId, action.UserId, cancellationToken) is not { } member || !CanReset(member) ||
            member.TenantId != action.TenantId || member.UserId != action.UserId ||
            !string.Equals(proofs.Open<Destination>(action.TenantId, purpose.ToString(), proof.DestinationBinding)?.Email,
                member.Email, StringComparison.Ordinal))
        {
            return null;
        }

        return (proof, member);
    }

    private async Task<RecoveryOperation?> ReadStatusAsync(Guid tenantId, string? capability, CancellationToken cancellationToken)
    {
        var ticket = proofs.Open<StatusTicket>(tenantId, StatusPurpose, capability);
        if (ticket is null)
        {
            return null;
        }

        var stored = await store.ReadRecoveryAsync(tenantId, ticket.OperationId, clock.GetUtcNow(), cancellationToken);
        return stored?.UserId == ticket.UserId && stored.StatusVerifier == ticket.Verifier ? stored : null;
    }

    private (AccountProof Stored, AccountActionProof Action) BuildProof(TenantUser member, Guid operationId,
        AccountProofPurpose purpose, string destination, DateTimeOffset expiresAt)
    {
        var secret = proofs.NewProof();
        var binding = proofs.Seal(member.TenantId, purpose.ToString(), new Destination(destination), expiresAt);
        return (new(member.TenantId, member.UserId, operationId, purpose, binding, proofs.Verifier(purpose.ToString(), secret), expiresAt),
            new(member.TenantId, member.UserId, operationId, secret));
    }

    private Task<AccountDeliveryStatus> DeliverAsync((AccountProof Stored, AccountActionProof Action) proof,
        AccountMessageKind kind, string recipient, CancellationToken cancellationToken) =>
        messages.DeliverAsync(new(AccountProofProtection.StableIdentity(proof.Action.OperationId, $"{proof.Action.TenantId:N}:{kind}"),
            kind, recipient, proof.Action, proof.Stored.ExpiresAt), cancellationToken);

    private string? EmailBinding(IReadOnlyList<AccountProof> pending, AccountProofPurpose purpose)
    {
        var proof = pending.SingleOrDefault(item => item.Purpose == purpose);
        return proof is null ? null : proofs.Open<Destination>(proof.TenantId, purpose.ToString(), proof.DestinationBinding)?.Email;
    }

    private string StatusVerifier(AccountActionProof action) =>
        proofs.Verifier(StatusPurpose, $"{action.TenantId:N}:{action.UserId:N}:{action.OperationId:N}:{action.Proof}");

    private static bool CanReset(TenantUser member) => member.AccountKind == AccountKind.Human &&
        (member.Status == UserStatus.RecoveryRequired ||
         member is { Status: UserStatus.Active, CredentialReference.Length: > 0 });

    private sealed record Destination(string Email);
    private sealed record StatusTicket(Guid UserId, Guid OperationId, string Verifier);
}
