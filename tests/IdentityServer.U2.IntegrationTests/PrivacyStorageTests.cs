using System.Text;
using System.Text.Json;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.U2.IntegrationTests;

public sealed class PrivacyStorageTests(AccountSqlFixture fixture) : IClassFixture<AccountSqlFixture>
{
    [Fact]
    public async Task PrivacyPublishesOnceAndDeniesReadsAtTheIndependentDeadlines()
    {
        var subject = new TenantAccountId(Guid.NewGuid(), Guid.NewGuid());
        await using var database = fixture.Open(subject.TenantId);
        await database.Database.MigrateAsync();
        var store = new PrivacyStore(database, AccountStoreTests.Binding(subject.TenantId));
        var now = DateTimeOffset.UtcNow;
        var export = await PublishAsync(store, subject, PrivacyOperation.Export, PrivacyArtifactKind.Export, now, TimeSpan.FromMinutes(1));
        var receipt = await PublishAsync(store, subject, PrivacyOperation.Erase, PrivacyArtifactKind.ErasureReceipt, now, TimeSpan.FromMinutes(3));

        Assert.NotNull(await store.ReadPublishedAsync(export, PrivacyArtifactKind.Export, now.AddMinutes(1).AddTicks(-1), default));
        Assert.Null(await store.ReadPublishedAsync(export, PrivacyArtifactKind.Export, now.AddMinutes(1), default));
        Assert.NotNull(await store.ReadPublishedAsync(receipt, PrivacyArtifactKind.ErasureReceipt, now.AddMinutes(1), default));
        Assert.Null(await store.ReadPublishedAsync(receipt, PrivacyArtifactKind.ErasureReceipt, now.AddMinutes(3), default));
        Assert.Null(await store.ReadPublishedAsync(receipt with { Account = subject with { UserId = Guid.NewGuid() } },
            PrivacyArtifactKind.ErasureReceipt, now, default));

        var expired = await store.ExpiredArtifactsAsync(subject.TenantId, now.AddMinutes(3), default);
        var receiptArtifact = Assert.Single(expired, item => item.Kind == PrivacyArtifactKind.ErasureReceipt);
        Assert.True(await store.TryStartDeletionAsync(receiptArtifact, now.AddMinutes(3), default));
        Assert.True(await store.TryFinishDeletionAsync(receiptArtifact, default));
        Assert.Null(await store.ReadRequestAsync(receipt, default));
        Assert.NotNull(await store.ReadRequestAsync(export, default));
    }

    [Fact]
    public async Task PrivateFilesCannotBeReadBeforePublicationAndExpiryKeepsDeletionRetryable()
    {
        var owner = new TenantAccountId(Guid.NewGuid(), Guid.NewGuid());
        await using var database = fixture.Open(owner.TenantId);
        await database.Database.MigrateAsync();
        var store = new PrivacyStore(database, AccountStoreTests.Binding(owner.TenantId));
        using var files = new FixtureDirectory();
        var now = DateTimeOffset.UtcNow;
        var clock = new AccountTestClock(now);
        var objects = new ProtectedAccountFiles(files.Path, new EphemeralDataProtectionProvider(), clock);
        var export = await StartAsync(store, owner, PrivacyOperation.Export, PrivacyArtifactKind.Export, now);
        var contents = Encoding.UTF8.GetBytes("fixture account export");
        await objects.StoreOnceAsync(export.Artifact, contents, default);

        Assert.Null(await objects.ReadAsync(export.Artifact, default));
        Assert.Null(await store.ReadPublishedAsync(export.Lease.Owner, PrivacyArtifactKind.Export, now, default));
        Assert.True(await store.TryPublishAsync(export.Lease, export.Artifact, now, TimeSpan.FromMinutes(1), PrivacyStoreProgress.None, default));
        var published = await store.ReadPublishedAsync(export.Lease.Owner, PrivacyArtifactKind.Export, now, default);
        Assert.Equal(contents, await objects.ReadAsync(published!, default));
        Assert.DoesNotContain("fixture account export", await File.ReadAllTextAsync(
            System.IO.Path.Combine(files.Path, owner.TenantId.ToString("N"), export.Artifact.PrivateStorageReference)));

        clock.Now = now.AddMinutes(1);
        Assert.Null(await objects.ReadAsync(published!, default));
        var expired = Assert.Single(await store.ExpiredArtifactsAsync(owner.TenantId, clock.Now, default));
        Assert.True(await store.TryStartDeletionAsync(expired, clock.Now, default));
        Assert.Equal(PrivacyArtifactDeletionStatus.Deleting,
            Assert.Single(await store.ExpiredArtifactsAsync(owner.TenantId, clock.Now, default)).DeletionStatus);
        await objects.DeleteAsync(expired, default);
        await objects.DeleteAsync(expired, default);
        Assert.True(await store.TryFinishDeletionAsync(expired, default));
        Assert.Empty(await store.ExpiredArtifactsAsync(owner.TenantId, clock.Now, default));
    }

    [Fact]
    public async Task IndependentLedgerCommitsAnErasureOnceAndRequiresTheExactWatermark()
    {
        using var files = new FixtureDirectory();
        var protection = new EphemeralDataProtectionProvider();
        var first = new ProtectedErasureLedger(files.Path, protection);
        var second = new ProtectedErasureLedger(files.Path, protection);
        var owner = new PrivacyOwner(new(Guid.NewGuid(), Guid.NewGuid()), Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        await first.InitializeAsync(owner.Account.TenantId, default);
        var cutoff = now.AddDays(-1);
        await Task.WhenAll(first.ReserveAsync(owner, "approved-1", cutoff, default),
            second.ReserveAsync(owner, "approved-1", cutoff, default));
        var commits = await Task.WhenAll(first.CommitAsync(owner, "approved-1", cutoff, now, default),
            second.CommitAsync(owner, "approved-1", cutoff, now, default));

        Assert.Equal(commits[0], commits[1]);
        var entry = Assert.Single(await second.ReadAsync(owner.Account.TenantId, 0, 1, default));
        Assert.Equal(owner.Account.UserId, first.ReadSubject(entry));
        Assert.DoesNotContain(owner.Account.UserId.ToString("N"), entry.ProtectedSubjectReference);
        await Assert.ThrowsAsync<InvalidDataException>(() => second.ReadAsync(owner.Account.TenantId, 0, 2, default));
        await Assert.ThrowsAsync<InvalidDataException>(() => first.CommitAsync(owner, "unknown", cutoff, now, default));
        await Assert.ThrowsAsync<InvalidDataException>(() => first.CommitAsync(owner, "approved-1", now, now, default));
    }

    [Fact]
    public async Task LedgerPreservesCompletedLegacyEntriesWhenWritingItsFirstReservation()
    {
        using var files = new FixtureDirectory();
        var provider = new EphemeralDataProtectionProvider();
        var tenant = Guid.NewGuid();
        var legacyRequest = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var cutoff = now.AddDays(-1);
        const string revision = "approved-1";
        var ledger = new ProtectedErasureLedger(files.Path, provider);
        await ledger.InitializeAsync(tenant, default);
        var protectedSubject = provider.CreateProtector("IdentityServer.ErasureSubject.v1", tenant.ToString("N"),
            legacyRequest.ToString("N")).Protect(subject.ToString("N"));
        var legacy = new ErasureReplayEntry(legacyRequest, tenant, protectedSubject, revision, 1, now, cutoff);
        var bytes = provider.CreateProtector("IdentityServer.ErasureLedger.v1", tenant.ToString("N"))
            .Protect(JsonSerializer.SerializeToUtf8Bytes(new[] { legacy }));
        await File.WriteAllBytesAsync(Path.Combine(files.Path, tenant.ToString("N"), "erasure-ledger"), bytes);

        Assert.Equal(legacy, Assert.Single(await ledger.ReadAsync(tenant, 0, 1, default)));
        var owner = new PrivacyOwner(new(tenant, Guid.NewGuid()), Guid.NewGuid());
        await ledger.ReserveAsync(owner, revision, cutoff, default);
        await Assert.ThrowsAsync<InvalidDataException>(() => ledger.ReadAsync(tenant, 0, 1, default));
        var completed = await ledger.CommitAsync(owner, revision, cutoff, now, default);
        Assert.Equal(2, completed.CompletionSequence);
        Assert.Equal(new[] { legacy, completed }, await ledger.ReadAsync(tenant, 0, 2, default));
    }

    private static async Task<PrivacyOwner> PublishAsync(PrivacyStore store, TenantAccountId owner, PrivacyOperation operation,
        PrivacyArtifactKind kind, DateTimeOffset now, TimeSpan retention)
    {
        var (lease, artifact) = await StartAsync(store, owner, operation, kind, now);
        Assert.True(await store.TryPublishAsync(lease, artifact, now, retention, PrivacyStoreProgress.None, default));
        Assert.False(await store.TryPublishAsync(lease, artifact, now.AddTicks(1), retention, PrivacyStoreProgress.None, default));
        return lease.Owner;
    }

    private static async Task<(PrivacyLease Lease, PrivacyArtifact Artifact)> StartAsync(PrivacyStore store, TenantAccountId owner,
        PrivacyOperation operation, PrivacyArtifactKind kind, DateTimeOffset now)
    {
        var request = new PrivacyRequest(owner.TenantId, Guid.NewGuid(), owner.UserId, operation)
        {
            Status = PrivacyRequestStatus.Verified, PolicyRevision = "approved-1", VerifiedAt = now,
        };
        Assert.True(await store.TryCreateVerifiedAsync(request, default));
        var scope = new PrivacyOwner(owner, request.RequestId);
        var lease = Assert.IsType<PrivacyLease>(await store.TryClaimAsync(scope, now, TimeSpan.FromMinutes(1), default));
        Assert.Null(await store.TryClaimAsync(scope, now, TimeSpan.FromMinutes(1), default));
        var id = Guid.NewGuid();
        var artifact = new PrivacyArtifact(owner.TenantId, id, request.RequestId, kind, id.ToString("N"), now.AddMinutes(5));
        return (lease, Assert.IsType<PrivacyArtifact>(await store.ReserveArtifactAsync(lease, artifact, now, default)));
    }

    private sealed class FixtureDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(
            AppContext.BaseDirectory, $"u2-private-{Guid.NewGuid():N}")).FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
