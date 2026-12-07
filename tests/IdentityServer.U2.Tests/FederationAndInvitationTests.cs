using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace IdentityServer.U2.Tests;

public sealed class FederationAndInvitationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActivationWritesOnlyTheCredentialOwnedByItsSelectedPath(bool external)
    {
        var fixture = new PolicyFixture();
        var store = new ActivationFixture(fixture);
        var activation = store.Service;
        var action = await store.InviteAsync();
        var identity = new ValidatedExternalIdentity(action.TenantId, Guid.NewGuid(), 1, "https://provider.example.test/",
            "opaque", fixture.Account.Email);
        var result = external
            ? await activation.RedeemAtProviderAsync(action, identity, default)
            : await activation.RedeemLocallyAsync(action, "a fixture passphrase for activation", default);
        Assert.Equal(ActivationStatus.Complete, result);
        Assert.Equal(external, store.PasswordVerifier is null);
        Assert.Equal(external ? identity : null, store.ExternalIdentity);
    }

    [Theory]
    [InlineData("tenant")]
    [InlineData("email")]
    [InlineData("expiry")]
    [InlineData("proof")]
    public async Task MismatchedExternalIdentityOrInviteNeverActivates(string boundary)
    {
        var fixture = new PolicyFixture();
        var store = new ActivationFixture(fixture);
        var action = await store.InviteAsync();
        var identity = new ValidatedExternalIdentity(action.TenantId, Guid.NewGuid(), 1, "https://provider.example.test/",
            "opaque", fixture.Account.Email);
        switch (boundary)
        {
            case "tenant": identity = identity with { TenantId = Guid.NewGuid() }; break;
            case "email": identity = identity with { VerifiedEmail = "other@example.test" }; break;
            case "expiry": fixture.Clock.Now = fixture.Clock.Now.AddDays(1); break;
            case "proof": action = action with { Proof = "wrong" }; break;
        }

        Assert.Equal(ActivationStatus.InvalidOrExpired, await store.Service.RedeemAtProviderAsync(action, identity, default));
        Assert.Null(store.ExternalIdentity);
    }

    [Fact]
    public async Task MatchingEmailCannotTurnAnActiveAccountIntoAnInvitedAccount()
    {
        var fixture = new PolicyFixture();
        var store = new ActivationFixture(fixture);
        var action = await store.InviteAsync();
        fixture.Account = fixture.Account with { Status = UserStatus.Active };
        Assert.Equal(ActivationStatus.InvalidOrExpired,
            await store.Service.RedeemLocallyAsync(action, "a fixture passphrase", default));
        Assert.Null(store.PasswordVerifier);
    }

    private sealed class ActivationFixture(PolicyFixture fixture) : IAccountActivationStore, IAccountMessageSender
    {
        private Invitation? invitation;
        private AccountMessage? delivered;
        public string? PasswordVerifier { get; private set; }
        public ValidatedExternalIdentity? ExternalIdentity { get; private set; }
        public AccountActivation Service => new(this, fixture, fixture.Proofs, fixture.Policies,
            new PasswordHasher<TenantUser>(), this, fixture.Clock);

        public async Task<AccountActionProof> InviteAsync()
        {
            var result = await Service.CreateInvitationAsync(fixture.Owner.TenantId, Guid.NewGuid(), fixture.Account.Email, default);
            Assert.Equal(new InvitationResult(ActivationStatus.Complete, AccountDeliveryStatus.Accepted), result);
            return delivered!.Action;
        }

        public Task<bool> TryCreateInvitationAsync(Invitation created, TenantUser pendingAccount, CancellationToken cancellationToken)
        {
            invitation = created;
            fixture.Account = pendingAccount;
            return Task.FromResult(true);
        }

        public Task<Invitation?> ReadInvitationAsync(Guid tenantId, Guid invitationId, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult(invitation is { } current && current.TenantId == tenantId &&
            current.InvitationId == invitationId && current.ExpiresAt > now ? current : null);

        public Task<bool> TryRedeemAsync(Invitation current, DateTimeOffset now, string? passwordVerifier,
            ValidatedExternalIdentity? externalIdentity, CancellationToken cancellationToken)
        {
            PasswordVerifier = passwordVerifier;
            ExternalIdentity = externalIdentity;
            return Task.FromResult(true);
        }

        public Task<AccountDeliveryStatus> DeliverAsync(AccountMessage message, CancellationToken cancellationToken)
        {
            delivered = message;
            return Task.FromResult(AccountDeliveryStatus.Accepted);
        }

        public Task<TenantIdentityProvider?> ReadProviderAsync(Guid tenantId, Guid providerId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<TenantIdentityProvider>> ReadEnabledProvidersAsync(Guid tenantId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<bool> TrySaveProviderAsync(TenantIdentityProvider provider, long? expectedRevision,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<TenantUser?> FindExternalAccountAsync(ValidatedExternalIdentity identity, CancellationToken cancellationToken) =>
            Task.FromResult<TenantUser?>(null);
        public Task<bool> TryLinkAsync(TenantAccountId owner, long credentialVersion, ValidatedExternalIdentity identity,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
