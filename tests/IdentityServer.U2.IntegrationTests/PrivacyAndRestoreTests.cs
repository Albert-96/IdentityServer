using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.U2.IntegrationTests;

public sealed class PrivacyAndRestoreTests(AccountSqlFixture fixture) : IClassFixture<AccountSqlFixture>
{
    [Fact]
    public async Task RestoreReconcilesAnErasureMissingFromTheRestoredDatabaseBeforeAdmission()
    {
        var tenant = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var owner = new TenantAccountId(tenant, subject);
        var request = Guid.NewGuid();
        var clock = new AccountTestClock(DateTimeOffset.UtcNow);
        var verifiedAt = clock.Now.AddHours(-4);
        var policy = new PrivacyPolicy("approved-fixture", TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(7), TimeSpan.FromDays(1));
        var cutoff = verifiedAt - policy.AuthorizationRetention;
        await using var restored = fixture.Open(tenant);
        await restored.Database.MigrateAsync();
        restored.Users.Add(User(owner));
        var eligible = AddAuthorization(restored, owner, cutoff.AddHours(-1));
        var retained = AddAuthorization(restored, owner, cutoff.AddHours(1));
        await restored.SaveChangesAsync();
        var otherTenant = Guid.NewGuid();
        await using var other = fixture.Open(otherTenant);
        var otherOwner = owner with { TenantId = otherTenant };
        other.Users.Add(User(otherOwner));
        var unrelated = AddAuthorization(other, otherOwner, cutoff.AddHours(-1));
        await other.SaveChangesAsync();

        var path = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"u2-restore-{Guid.NewGuid():N}")).FullName;
        try
        {
            var provider = new EphemeralDataProtectionProvider();
            var ledger = new ProtectedErasureLedger(path, provider);
            await ledger.InitializeAsync(tenant, default);
            var currentPolicy = policy with { Revision = "new-fixture", AuthorizationRetention = TimeSpan.Zero };
            var active = new Dictionary<Guid, string> { [tenant] = currentPolicy.Revision };
            var policies = new PrivacyPolicies(new Dictionary<(Guid, string), PrivacyPolicy>
            {
                [(tenant, policy.Revision)] = policy, [(tenant, currentPolicy.Revision)] = currentPolicy,
            }, active);
            var restore = new AccountRestore(ledger, new(provider, clock), policies);
            var checkpoint = new RecoveryCheckpoint(tenant, "fixture-before-erasure", 0, 0);
            var protectedCheckpoint = restore.ProtectCheckpoint(checkpoint, clock.Now.AddMinutes(1));
            await ledger.ReserveAsync(new(owner, request), policy.Revision, cutoff, default);
            var entry = await ledger.CommitAsync(new(owner, request), policy.Revision, cutoff, clock.Now, default);
            var evidence = new RestoreEvidence(checkpoint.BackupCheckpoint, entry.CompletionSequence, 0, []);
            var protectedEvidence = restore.ProtectAuthoritativeEvidence(tenant, evidence, clock.Now.AddMinutes(1));
            var target = new PrivacyStore(restored, AccountStoreTests.Binding(tenant));
            var authorization = new AuthorizationSubjectData(restored, AccountStoreTests.Binding(tenant));
            var missingPolicy = new AccountRestore(ledger, new(provider, clock),
                new(new Dictionary<(Guid, string), PrivacyPolicy> { [(tenant, currentPolicy.Revision)] = currentPolicy }, active));
            Assert.Null(await missingPolicy.InspectAsync(tenant, checkpoint.BackupCheckpoint, protectedCheckpoint, protectedEvidence, default));
            Assert.Null(await missingPolicy.ReconcileAsync(tenant, checkpoint.BackupCheckpoint, protectedCheckpoint, protectedEvidence,
                target, authorization, clock, clock.Now.AddMinutes(1), default));
            Assert.Equal(UserStatus.Active, (await restored.Users.AsNoTracking().SingleAsync()).Status);
            Assert.True(await restored.Tokens.AsNoTracking().AnyAsync(token => token.Id == eligible.Token));

            var marker = await restore.ReconcileAsync(tenant, checkpoint.BackupCheckpoint, protectedCheckpoint, protectedEvidence,
                target, authorization, clock, clock.Now.AddMinutes(1), default);
            Assert.NotNull(marker);
            Assert.True(restore.IsAdmitted(checkpoint with { ErasureWatermark = 1 }, marker));
            Assert.False(restore.IsAdmitted(checkpoint with { ErasureWatermark = 2 }, marker));
            var suppressed = await restored.Users.AsNoTracking().SingleAsync();
            Assert.Equal(UserStatus.Disabled, suppressed.Status);
            Assert.Null(suppressed.CredentialReference);
            Assert.DoesNotContain("person@example.test", suppressed.Email);
            Assert.Equal("person@example.test", (await other.Users.AsNoTracking().SingleAsync()).Email);
            Assert.Equal(retained.Grant, (await restored.Grants.AsNoTracking().SingleAsync()).Id);
            var retainedToken = await restored.Tokens.AsNoTracking().SingleAsync();
            Assert.Equal(retained.Token, retainedToken.Id);
            Assert.Equal(Statuses.Revoked, retainedToken.Status);
            Assert.Equal(unrelated.Grant, (await other.Grants.AsNoTracking().SingleAsync()).Id);
            var unrelatedToken = await other.Tokens.AsNoTracking().SingleAsync();
            Assert.Equal(unrelated.Token, unrelatedToken.Id);
            Assert.Equal(Statuses.Valid, unrelatedToken.Status);

            var repeatMarker = await restore.ReconcileAsync(tenant, checkpoint.BackupCheckpoint, protectedCheckpoint, protectedEvidence,
                target, authorization, clock, clock.Now.AddMinutes(1), default);
            Assert.True(restore.IsAdmitted(checkpoint with { ErasureWatermark = 1 }, repeatMarker));
            Assert.Equal(suppressed.CredentialVersion, (await restored.Users.AsNoTracking().SingleAsync()).CredentialVersion);
            Assert.Equal(retainedToken.ConcurrencyToken, (await restored.Tokens.AsNoTracking().SingleAsync()).ConcurrencyToken);

            clock.Now = clock.Now.AddMinutes(1);
            Assert.Null(await restore.InspectAsync(tenant, checkpoint.BackupCheckpoint, protectedCheckpoint, protectedEvidence, default));
            Assert.False(restore.IsAdmitted(checkpoint with { ErasureWatermark = 1 }, marker));
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }

    [Fact]
    public async Task ConcurrentErasuresCompeteForOneDurableSlotAndOnlyTheWinnerCanResume()
    {
        var tenant = Guid.NewGuid();
        var first = new PrivacyOwner(new(tenant, Guid.NewGuid()), Guid.NewGuid());
        var second = new PrivacyOwner(new(tenant, Guid.NewGuid()), Guid.NewGuid());
        var clock = new AccountTestClock(DateTimeOffset.UtcNow);
        var now = clock.Now;
        var policy = new PrivacyPolicy("capacity-fixture", TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(7), TimeSpan.FromDays(1));
        var cutoff = now - policy.AuthorizationRetention;
        await using var seed = fixture.Open(tenant);
        await seed.Database.MigrateAsync();
        foreach (var (owner, index) in new[] { first, second }.Select((owner, index) => (owner, index)))
        {
            var email = $"capacity-{index}@example.test";
            seed.Users.Add(new(tenant, owner.Account.UserId, email, email, UserStatus.Active, AccountKind.Human, "fixture-verifier"));
            AddAuthorization(seed, owner.Account, cutoff.AddDays(-1));
            seed.PrivacyRequests.Add(new(tenant, owner.RequestId, owner.Account.UserId, PrivacyOperation.Erase)
            {
                VerifiedAt = now, Status = PrivacyRequestStatus.Verified, PolicyRevision = policy.Revision,
            });
        }

        await seed.SaveChangesAsync();
        var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"u2-capacity-{Guid.NewGuid():N}"));
        try
        {
            var provider = new EphemeralDataProtectionProvider();
            var protection = new AccountProofProtection(provider, clock);
            var policies = new PrivacyPolicies(new Dictionary<(Guid, string), PrivacyPolicy> { [(tenant, policy.Revision)] = policy },
                new Dictionary<Guid, string> { [tenant] = policy.Revision });
            var sizingPath = root.CreateSubdirectory("sizing").FullName;
            var sizing = new ProtectedErasureLedger(sizingPath, provider);
            await sizing.InitializeAsync(tenant, default);
            await sizing.ReserveAsync(first, policy.Revision, cutoff, default);
            var capacity = checked((int)new FileInfo(Path.Combine(sizingPath, tenant.ToString("N"), "erasure-ledger")).Length);
            var ledgerPath = root.CreateSubdirectory("ledger").FullName;
            var artifacts = new ProtectedAccountFiles(root.CreateSubdirectory("artifacts").FullName, provider, clock);
            await NewLedger().InitializeAsync(tenant, default);
            var results = await Task.WhenAll(ProcessAsync(first, interrupted: true), ProcessAsync(second, interrupted: true));
            Assert.Contains(PrivacyWorkState.Unavailable, results);
            Assert.Contains(PrivacyWorkState.Pending, results);
            var winner = results[0] == PrivacyWorkState.Pending ? first : second;
            var loser = winner == first ? second : first;
            Assert.Equal(UserStatus.Disabled, await seed.Users.Where(user => user.UserId == winner.Account.UserId)
                .Select(user => user.Status).SingleAsync());
            await AssertLoserIntactAsync();

            var restarted = NewLedger();
            await Assert.ThrowsAsync<InvalidDataException>(() => restarted.ReserveAsync(
                winner with { Account = loser.Account }, policy.Revision, cutoff, default));
            var otherTenant = Guid.NewGuid();
            await restarted.InitializeAsync(otherTenant, default);
            await Assert.ThrowsAsync<InvalidDataException>(() => restarted.CommitAsync(
                winner with { Account = winner.Account with { TenantId = otherTenant } }, policy.Revision, cutoff, now, default));
            Assert.Empty(await restarted.ReadAsync(otherTenant, 0, 0, default));
            var restore = new AccountRestore(restarted, protection, policies);
            var checkpoint = new RecoveryCheckpoint(tenant, "before-capacity-fixture", 0, 0);
            var sealedCheckpoint = restore.ProtectCheckpoint(checkpoint, now.AddMinutes(1));
            string Evidence(long watermark) => restore.ProtectAuthoritativeEvidence(tenant,
                new(checkpoint.BackupCheckpoint, watermark, 0, []), now.AddMinutes(1));
            Assert.Null(await restore.InspectAsync(tenant, checkpoint.BackupCheckpoint, sealedCheckpoint, Evidence(0), default));

            Assert.Equal(PrivacyWorkState.Complete, await ProcessAsync(winner, interrupted: false));
            Assert.Equal(PrivacyWorkState.Complete, await ProcessAsync(winner, interrupted: false));
            Assert.Equal(PrivacyWorkState.Unavailable, await ProcessAsync(loser, interrupted: false));
            var replay = Assert.Single(await restarted.ReadAsync(tenant, 0, 1, default));
            Assert.Equal(winner.RequestId, replay.RequestId);
            Assert.Equal(winner.Account.UserId, restarted.ReadSubject(replay));
            Assert.Equal((long)capacity, new FileInfo(Path.Combine(ledgerPath, tenant.ToString("N"), "erasure-ledger")).Length);
            Assert.NotNull(await restore.InspectAsync(tenant, checkpoint.BackupCheckpoint, sealedCheckpoint, Evidence(1), default));
            Assert.False(await seed.Grants.AnyAsync(grant => grant.UserId == winner.Account.UserId));
            Assert.False(await seed.Tokens.AnyAsync(token => token.Subject == winner.Account.UserId.ToString()));
            await AssertLoserIntactAsync();

            ProtectedErasureLedger NewLedger() => new(ledgerPath, provider, capacity);

            async Task<PrivacyWorkState> ProcessAsync(PrivacyOwner owner, bool interrupted)
            {
                await using var database = fixture.Open(tenant);
                var binding = AccountStoreTests.Binding(tenant);
                IAuthorizationSubjectData authorization = interrupted ? new InterruptedAuthorization() : new AuthorizationSubjectData(database, binding);
                var privacy = new AccountPrivacy(new PrivacyStore(database, binding), authorization, artifacts, NewLedger(),
                    null!, protection, policies, clock);
                return await privacy.ProcessAsync(owner, default);
            }

            async Task AssertLoserIntactAsync()
            {
                var user = await seed.Users.AsNoTracking().SingleAsync(user => user.UserId == loser.Account.UserId);
                Assert.Equal(UserStatus.Active, user.Status);
                Assert.Equal("fixture-verifier", user.CredentialReference);
                Assert.Equal(Statuses.Valid, await seed.Grants.Where(grant => grant.UserId == user.UserId)
                    .Select(grant => grant.Status).SingleAsync());
                Assert.Equal(Statuses.Valid, await seed.Tokens.Where(token => token.Subject == user.UserId.ToString())
                    .Select(token => token.Status).SingleAsync());
                Assert.Equal(PrivacyRequestStatus.RetryRequired, await seed.PrivacyRequests.Where(request => request.RequestId == loser.RequestId)
                    .Select(request => request.Status).SingleAsync());
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private sealed class InterruptedAuthorization : IAuthorizationSubjectData
    {
        public Task RevokeAsync(VerifiedSubjectRequest request, CancellationToken cancellationToken) =>
            throw new IOException("Fixture interruption before Authorization erasure.");

        public Task<AuthorizationErasureResult> EraseAsync(VerifiedSubjectRequest request, DateTime retentionCutoffUtc,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<AuthorizationRecordPage> ExportAsync(VerifiedSubjectRequest request, Guid? cursor,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private static (Guid Grant, Guid Token) AddAuthorization(TenantDbContext database, TenantAccountId owner, DateTimeOffset when)
    {
        var grant = new TenantGrant
        {
            Id = Guid.NewGuid(), TenantId = owner.TenantId, UserId = owner.UserId, Subject = owner.UserId.ToString(),
            CreationDate = when.UtcDateTime, Status = Statuses.Valid,
        };
        var token = new TenantToken
        {
            Id = Guid.NewGuid(), TenantId = owner.TenantId, Subject = grant.Subject, Authorization = grant,
            ExpirationDate = when.UtcDateTime, Status = Statuses.Valid,
        };
        database.Grants.Add(grant);
        database.Tokens.Add(token);
        return (grant.Id, token.Id);
    }

    private static TenantUser User(TenantAccountId owner) =>
        new(owner.TenantId, owner.UserId, "person@example.test", "PERSON@EXAMPLE.TEST", UserStatus.Active,
            AccountKind.Human, "fixture-verifier");
}
