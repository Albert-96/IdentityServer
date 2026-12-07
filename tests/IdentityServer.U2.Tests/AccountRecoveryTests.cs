using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace IdentityServer.U2.Tests;

public sealed class AccountRecoveryTests
{
    [Fact]
    public async Task AVerifiedAttemptCanBeQueriedAfterASinglePasswordWrite()
    {
        var setup = new Setup();
        var action = await setup.StartAsync();
        var capability = Assert.IsType<ResetCapability>(await setup.Recovery.VerifyResetAsync(action, default));
        Assert.Equal(ResetState.Pending, await setup.Recovery.GetResetStatusAsync(action.TenantId, capability.Value, default));
        Assert.Equal(ResetState.Complete, await setup.Recovery.CompleteResetAsync(action, capability.Value, "a new fixture passphrase", default));
        Assert.Equal(ResetState.Complete, await setup.Recovery.GetResetStatusAsync(action.TenantId, capability.Value, default));
        Assert.Equal(ResetState.Unavailable, await setup.Recovery.CompleteResetAsync(action, capability.Value, "another fixture password", default));
        Assert.Equal(1, setup.PasswordWrites);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("changed-tenant")]
    [InlineData("changed-proof")]
    [InlineData("blocked-password")]
    public async Task InvalidResetInputsCannotWriteThePassword(string change)
    {
        var setup = new Setup();
        var action = await setup.StartAsync();
        var capability = Assert.IsType<ResetCapability>(await setup.Recovery.VerifyResetAsync(action, default));
        var password = "a new fixture passphrase";
        switch (change)
        {
            case "expired": setup.Fixture.Clock.Now = setup.Fixture.Clock.Now.AddMinutes(20); break;
            case "changed-tenant": action = action with { TenantId = Guid.NewGuid() }; break;
            case "changed-proof": action = action with { Proof = "different" }; break;
            case "blocked-password": password = "known leaked credential"; break;
        }

        var expected = change == "blocked-password" ? ResetState.InvalidFields : ResetState.Unavailable;
        Assert.Equal(expected, await setup.Recovery.CompleteResetAsync(action, capability.Value, password, default));
        Assert.Equal(0, setup.PasswordWrites);
    }

    [Fact]
    public async Task UnknownAndFederatedUsersReceiveNoLocalResetMessage()
    {
        var setup = new Setup();
        await setup.Recovery.StartResetAsync(setup.Fixture.Owner.TenantId, "unknown@example.test", default);
        setup.Fixture.Account = setup.Fixture.Account with { CredentialReference = null };
        await setup.Recovery.StartResetAsync(setup.Fixture.Owner.TenantId, setup.Fixture.Account.Email, default);
        Assert.Empty(setup.Messages);
    }

    private sealed class Setup : IAccountProofStore, IAccountMessageSender
    {
        public PolicyFixture Fixture { get; } = new();
        public List<AccountMessage> Messages { get; } = [];
        public int PasswordWrites { get; private set; }
        public AccountRecovery Recovery => new(Fixture, this, Fixture.Proofs, Fixture.Policies,
            new PasswordHasher<TenantUser>(), this, Fixture.Sessions, Fixture.Clock);
        private AccountProof? proof;
        private RecoveryOperation? operation;

        public async Task<AccountActionProof> StartAsync()
        {
            await Recovery.StartResetAsync(Fixture.Owner.TenantId, Fixture.Account.Email, default);
            return Assert.Single(Messages).Action;
        }

        public Task<AccountDeliveryStatus> DeliverAsync(AccountMessage message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Task.FromResult(AccountDeliveryStatus.Accepted);
        }

        public Task<bool> TryCreateProofsAsync(TenantAccountId account, long credentialVersion,
            IReadOnlyList<AccountProof> proofs, CancellationToken cancellationToken)
        {
            proof = Assert.Single(proofs);
            return Task.FromResult(true);
        }

        public Task<AccountProof?> ReadProofAsync(TenantAccountId account, Guid operationId, AccountProofPurpose purpose,
            DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(proof is { } saved &&
                saved.TenantId == account.TenantId && saved.UserId == account.UserId && saved.OperationId == operationId &&
                saved.Purpose == purpose && saved.ExpiresAt > now && saved.Status == AccountProofStatus.Pending ? saved : null);

        public Task<RecoveryOperation?> TryOpenRecoveryAsync(AccountProof candidate, RecoveryOperation created,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            operation ??= created;
            return Task.FromResult<RecoveryOperation?>(operation);
        }

        public Task<RecoveryOperation?> ReadRecoveryAsync(Guid tenantId, Guid operationId, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult(operation is { } current && current.TenantId == tenantId &&
                current.OperationId == operationId && current.ExpiresAt > now ? current : null);

        public Task<IReadOnlyList<RecoveryOperation>> ReadPendingRevocationsAsync(Guid tenantId, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> TryCommitPasswordResetAsync(RecoveryOperation current, string currentEmail, string passwordVerifier,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            PasswordWrites++;
            current.Status = RecoveryOperationStatus.RevocationPending;
            proof!.Status = AccountProofStatus.Consumed;
            return Task.FromResult(true);
        }

        public Task<bool> TryCompleteRevocationAsync(RecoveryOperation current, DateTimeOffset now, TimeSpan lease,
            CancellationToken cancellationToken)
        {
            current.Status = RecoveryOperationStatus.Complete;
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<AccountProof>> ReadEmailProofsAsync(TenantAccountId account, Guid operationId,
            DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> TryConfirmEmailAsync(AccountProof candidate, string expectedEmail, string newEmail,
            string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
