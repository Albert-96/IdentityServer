using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.U2.IntegrationTests;

public sealed class CredentialRolloutTests(AccountSqlFixture fixture) : IClassFixture<AccountSqlFixture>
{
    [Fact]
    public async Task APreResetRestoreRequiresFreshRecoveryAndCannotRollBackTheVersionCutoff()
    {
        var tenant = Guid.NewGuid();
        var owner = new TenantAccountId(tenant, Guid.NewGuid());
        await using var database = fixture.Open(tenant);
        await database.Database.MigrateAsync();
        database.Users.Add(new(tenant, owner.UserId, "restored@example.test", "RESTORED", UserStatus.Active,
            AccountKind.Human, "legacy-fixture-verifier"));
        await database.SaveChangesAsync();
        var path = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"u2-credential-{Guid.NewGuid():N}")).FullName;
        try
        {
            var provider = new EphemeralDataProtectionProvider();
            var clock = new AccountTestClock(DateTimeOffset.UtcNow);
            var ledger = new ProtectedErasureLedger(path, provider);
            await ledger.InitializeAsync(tenant, default);
            var restore = new AccountRestore(ledger, new(provider, clock),
                new(new Dictionary<(Guid, string), PrivacyPolicy>(), new Dictionary<Guid, string>()));
            var backup = new RecoveryCheckpoint(tenant, "fixture-before-reset", 0, 0);
            var projection = new CredentialRecoveryEvidence(Guid.NewGuid(), owner.UserId, 1);
            var checkpoint = restore.ProtectCheckpoint(backup, clock.Now.AddMinutes(1));
            var evidence = new RestoreEvidence(backup.BackupCheckpoint, 0, 1, [projection]);
            var sealedEvidence = restore.ProtectAuthoritativeEvidence(tenant, evidence, clock.Now.AddMinutes(1));
            var target = new PrivacyStore(database, AccountStoreTests.Binding(tenant));
            var authorization = new AuthorizationSubjectData(database, AccountStoreTests.Binding(tenant));
            var marker = await restore.ReconcileAsync(tenant, backup.BackupCheckpoint, checkpoint, sealedEvidence, target,
                authorization, clock, clock.Now.AddMinutes(1), default);
            var recovered = await database.Users.AsNoTracking().SingleAsync();
            Assert.Equal(UserStatus.RecoveryRequired, recovered.Status);
            Assert.Equal(2L, recovered.CredentialVersion);
            Assert.Null(recovered.CredentialReference);
            Assert.True(restore.IsAdmitted(backup with { CredentialWatermark = 1 }, marker));
            Assert.False(restore.IsAdmitted(backup, marker));

            var missingCommit = restore.ProtectAuthoritativeEvidence(tenant, evidence with { CredentialChanges = [] }, clock.Now.AddMinutes(1));
            Assert.Null(await restore.InspectAsync(tenant, backup.BackupCheckpoint, checkpoint, missingCommit, default));
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
