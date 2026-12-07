using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed partial class TenantAccountStore
{
    public Task<bool> TryCreateInvitationAsync(Invitation invitation, TenantUser pendingAccount, CancellationToken cancellationToken)
    {
        CheckRoute(invitation.TenantId);
        if (pendingAccount.TenantId != invitation.TenantId || invitation.PendingUserId != pendingAccount.UserId ||
            pendingAccount.Status != UserStatus.Invited || pendingAccount.AccountKind != AccountKind.Human ||
            pendingAccount.CredentialReference is not null || pendingAccount.Email != invitation.InviteeEmail)
        {
            return Task.FromResult(false);
        }

        database.Users.Add(pendingAccount);
        database.Invitations.Add(invitation);
        return TrySaveAsync(cancellationToken);
    }

    public Task<Invitation?> ReadInvitationAsync(Guid tenantId, Guid invitationId, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        database.Invitations.AsNoTracking().SingleOrDefaultAsync(value => value.TenantId == tenantId &&
            value.InvitationId == invitationId && value.Status == InvitationStatus.Pending && value.ExpiresAt > now, cancellationToken);

    public async Task<bool> TryRedeemAsync(Invitation invitation, DateTimeOffset now, string? passwordVerifier,
        ValidatedExternalIdentity? externalIdentity, CancellationToken cancellationToken)
    {
        CheckRoute(invitation.TenantId);
        if ((passwordVerifier is null) == (externalIdentity is null))
        {
            return false;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (externalIdentity is not null && (externalIdentity.TenantId != invitation.TenantId ||
            !string.Equals(externalIdentity.VerifiedEmail, invitation.InviteeEmail, StringComparison.OrdinalIgnoreCase) ||
            !await LockProviderAsync(externalIdentity, cancellationToken)))
        {
            return false;
        }

        var account = new TenantAccountId(invitation.TenantId, invitation.PendingUserId);
        var claimed = await database.Invitations.Where(value => value.TenantId == invitation.TenantId &&
            value.InvitationId == invitation.InvitationId && value.PendingUserId == account.UserId &&
            value.Status == InvitationStatus.Pending && value.ExpiresAt > now && value.ProofVerifier == invitation.ProofVerifier)
            .ExecuteUpdateAsync(set => set.SetProperty(value => value.Status, InvitationStatus.Redeemed)
                .SetProperty(value => value.RedeemedUserId, account.UserId), cancellationToken);
        if (claimed != 1 || await ActivateAsync(account, invitation.InviteeEmail, passwordVerifier, cancellationToken) != 1)
        {
            return false;
        }

        if (externalIdentity is not null && !await AddLoginAsync(account, externalIdentity, cancellationToken))
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<TenantIdentityProvider?> ReadProviderAsync(Guid tenantId, Guid providerId, CancellationToken cancellationToken) =>
        database.IdentityProviders.AsNoTracking().SingleOrDefaultAsync(value => value.TenantId == tenantId &&
            value.ProviderId == providerId && value.Status == IdentityProviderStatus.Enabled, cancellationToken);

    public async Task<IReadOnlyList<TenantIdentityProvider>> ReadEnabledProvidersAsync(Guid tenantId, CancellationToken cancellationToken) =>
        await database.IdentityProviders.AsNoTracking().Where(value => value.TenantId == tenantId &&
            value.Status == IdentityProviderStatus.Enabled).OrderBy(value => value.ProviderId).Take(50).ToArrayAsync(cancellationToken);

    public async Task<bool> TrySaveProviderAsync(TenantIdentityProvider provider, long? expectedRevision,
        CancellationToken cancellationToken)
    {
        CheckRoute(provider.TenantId);
        if (expectedRevision is null && provider.Revision == 1)
        {
            database.IdentityProviders.Add(provider);
            return await TrySaveAsync(cancellationToken);
        }

        if (expectedRevision is null or < 1 or long.MaxValue || provider.Revision != expectedRevision + 1)
        {
            return false;
        }

        return await database.IdentityProviders.Where(value => value.TenantId == provider.TenantId &&
            value.ProviderId == provider.ProviderId && value.Revision == expectedRevision)
            .ExecuteUpdateAsync(set => set.SetProperty(value => value.Status, provider.Status)
                .SetProperty(value => value.Authority, provider.Authority)
                .SetProperty(value => value.ClientId, provider.ClientId)
                .SetProperty(value => value.SecretReference, provider.SecretReference)
                .SetProperty(value => value.ClaimMapping, provider.ClaimMapping)
                .SetProperty(value => value.Revision, provider.Revision), cancellationToken) == 1;
    }

    public Task<TenantUser?> FindExternalAccountAsync(ValidatedExternalIdentity identity, CancellationToken cancellationToken) =>
        (from login in database.UserLogins.AsNoTracking()
         join provider in database.IdentityProviders.AsNoTracking()
             on new { login.TenantId, login.ProviderId } equals new { provider.TenantId, provider.ProviderId }
         join user in database.Users.AsNoTracking()
             on new { login.TenantId, login.UserId } equals new { user.TenantId, user.UserId }
         where login.TenantId == identity.TenantId && login.ProviderId == identity.ProviderId &&
               login.ValidatedIssuer == identity.Issuer && login.ExternalSubject == identity.Subject &&
               provider.Authority == identity.Issuer && provider.Revision == identity.ProviderRevision &&
               provider.Status == IdentityProviderStatus.Enabled && user.Status == UserStatus.Active &&
               user.AccountKind == AccountKind.Human
         select user).SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> TryLinkAsync(TenantAccountId owner, long credentialVersion, ValidatedExternalIdentity identity,
        CancellationToken cancellationToken)
    {
        CheckRoute(owner.TenantId);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (identity.TenantId != owner.TenantId || !await LockProviderAsync(identity, cancellationToken) ||
            await LockAccountAsync(owner, credentialVersion, cancellationToken) != 1 ||
            !await AddLoginAsync(owner, identity, cancellationToken))
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private Task<int> ActivateAsync(TenantAccountId account, string inviteeEmail, string? passwordVerifier,
        CancellationToken cancellationToken) =>
        User(account).Where(user => user.Status == UserStatus.Invited && user.AccountKind == AccountKind.Human &&
            user.CredentialReference == null && user.Email == inviteeEmail)
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.Status, UserStatus.Active)
                .SetProperty(user => user.CredentialReference, passwordVerifier), cancellationToken);

    private async Task<bool> LockProviderAsync(ValidatedExternalIdentity identity, CancellationToken cancellationToken) =>
        await database.IdentityProviders.Where(value => value.TenantId == identity.TenantId &&
            value.ProviderId == identity.ProviderId && value.Status == IdentityProviderStatus.Enabled &&
            value.Revision == identity.ProviderRevision && value.Authority == identity.Issuer)
            .ExecuteUpdateAsync(set => set.SetProperty(provider => provider.Revision, provider => provider.Revision),
                cancellationToken) == 1;

    private Task<bool> AddLoginAsync(TenantAccountId owner, ValidatedExternalIdentity identity, CancellationToken cancellationToken)
    {
        database.UserLogins.Add(new(owner.TenantId, Guid.NewGuid(), owner.UserId,
            identity.ProviderId, identity.Issuer, identity.Subject));
        return TrySaveAsync(cancellationToken);
    }
}
