using System.Text.Json;
using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public sealed record PrivacyPolicy(string Revision, TimeSpan ExportFileRetention, TimeSpan ErasureReceiptRetention,
    TimeSpan AuthorizationRetention)
{
    public bool IsValid => Revision is { Length: > 0 and <= 128 } &&
        ExportFileRetention > TimeSpan.Zero && ExportFileRetention <= TimeSpan.FromDays(365) &&
        ErasureReceiptRetention > TimeSpan.Zero && ErasureReceiptRetention <= TimeSpan.FromDays(3650) &&
        AuthorizationRetention >= TimeSpan.Zero && AuthorizationRetention <= TimeSpan.FromDays(3650);

    public TimeSpan Retention(PrivacyArtifactKind kind) =>
        kind == PrivacyArtifactKind.Export ? ExportFileRetention : ErasureReceiptRetention;
}

public sealed class PrivacyPolicies(IReadOnlyDictionary<(Guid Tenant, string Revision), PrivacyPolicy> approved,
    IReadOnlyDictionary<Guid, string> activeRevisions)
{
    public PrivacyPolicy? Active(Guid tenantId) => Resolve(tenantId, activeRevisions.GetValueOrDefault(tenantId));

    public PrivacyPolicy? Resolve(Guid tenantId, string? revision) => revision is not null &&
        approved.TryGetValue((tenantId, revision), out var policy) && policy.IsValid && policy.Revision == revision ? policy : null;
}

public enum PrivacyWorkState { Unavailable, Pending, Complete }
public sealed record ErasureReceipt(Guid RequestId, string PolicyRevision);
public sealed record VerifiedPrivacyRequest(Guid RequestId, string? ReceiptCapability);

public sealed class AccountPrivacy(IPrivacyStore store, IAuthorizationSubjectData authorization, IPrivateAccountStorage files,
    IErasureReplayStore recovery, AccountSessions sessions, AccountProofProtection protection, PrivacyPolicies policies,
    TimeProvider clock)
{
    private const string ReceiptPurpose = "erasure-receipt";
    private const int MaximumExportRecords = 10_000;
    private static readonly TimeSpan WorkerLease = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ReservationWindow = TimeSpan.FromMinutes(15);

    public async Task<VerifiedPrivacyRequest?> VerifyAsync(SharedSession session, Guid requestId, PrivacyOperation operation,
        CancellationToken cancellationToken)
    {
        var owner = new PrivacyOwner(new(session.TenantId, session.UserId), requestId);
        if (!Enum.IsDefined(operation) || requestId == Guid.Empty || !await sessions.IsSensitiveAccessAsync(session, cancellationToken))
        {
            return null;
        }

        var existing = await store.ReadRequestAsync(owner, cancellationToken);
        var policy = existing is null ? policies.Active(session.TenantId) : policies.Resolve(session.TenantId, existing.PolicyRevision);
        var now = clock.GetUtcNow();
        var verifiedAt = existing?.VerifiedAt ?? now;
        if (policy is null || existing is not null && existing.Operation != operation ||
            operation == PrivacyOperation.Erase && (existing is { VerifiedAt: null } || !await ErasureLedgerReadyAsync(owner,
                policy, verifiedAt.ToUniversalTime() - policy.AuthorizationRetention, cancellationToken)))
        {
            return null;
        }

        var request = new PrivacyRequest(session.TenantId, requestId, session.UserId, operation)
        {
            Status = PrivacyRequestStatus.Verified, PolicyRevision = policy.Revision, VerifiedAt = now,
        };
        if (existing is null && !await store.TryCreateVerifiedAsync(request, cancellationToken))
        {
            return null;
        }

        var capability = operation == PrivacyOperation.Erase
            ? protection.Seal(session.TenantId, ReceiptPurpose, owner, now.AddDays(1) + policy.ErasureReceiptRetention) : null;
        return new(requestId, capability);
    }

    public Task<PrivacyWorkState> ProcessAsync(PrivacyOwner owner, CancellationToken cancellationToken) =>
        ProcessAsync(owner, interrupted: null, cancellationToken);

    public Task<PrivacyWorkState> RecoverInterruptedAsync(InterruptedErasure interrupted, CancellationToken cancellationToken) =>
        ProcessAsync(interrupted.Owner, interrupted, cancellationToken);

    public async Task<IReadOnlyList<InterruptedErasure>> ReadInterruptedAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        try
        {
            return (await recovery.ReadRecoveryJournalAsync(tenantId, cancellationToken)).Pending;
        }
        catch (Exception error) when (IsPrivacyStorageFailure(error))
        {
            AccountDiagnostics.Dependency("erasure-ledger", "unavailable");
            return [];
        }
    }

    private async Task<PrivacyWorkState> ProcessAsync(PrivacyOwner owner, InterruptedErasure? interrupted,
        CancellationToken cancellationToken)
    {
        var request = await store.ReadRequestAsync(owner, cancellationToken);
        if (request is null || policies.Resolve(owner.Account.TenantId, request.PolicyRevision) is not { } policy)
        {
            return PrivacyWorkState.Unavailable;
        }

        if (interrupted is not null && (request.Operation != PrivacyOperation.Erase || request.VerifiedAt is not { } verified ||
            interrupted.PolicyRevision != policy.Revision || interrupted.AuthorizationCutoff != verified.ToUniversalTime() - policy.AuthorizationRetention))
        {
            return PrivacyWorkState.Unavailable;
        }

        if (request.Status == PrivacyRequestStatus.Complete)
        {
            return PrivacyWorkState.Complete;
        }

        if (request.Status is PrivacyRequestStatus.Received or PrivacyRequestStatus.Declined ||
            request.Operation == PrivacyOperation.Erase && request.VerifiedAt is null)
        {
            return PrivacyWorkState.Unavailable;
        }

        var lease = await store.TryClaimAsync(owner, clock.GetUtcNow(), WorkerLease, cancellationToken);
        if (lease is null)
        {
            return PrivacyWorkState.Pending;
        }

        if (request.Operation == PrivacyOperation.Erase && !await PrepareErasureAsync(owner, policy,
            request.VerifiedAt!.Value.ToUniversalTime() - policy.AuthorizationRetention, interrupted, cancellationToken))
        {
            await store.TryReleaseAsync(lease, clock.GetUtcNow(), cancellationToken);
            return PrivacyWorkState.Unavailable;
        }

        try
        {
            var complete = request.Operation == PrivacyOperation.Export
                ? await PrepareExportAsync(lease, policy, cancellationToken)
                : await CompleteErasureAsync(lease, request, policy, cancellationToken);
            if (complete)
            {
                return PrivacyWorkState.Complete;
            }
        }
        catch (Exception error) when (IsPrivacyStorageFailure(error))
        {
            AccountDiagnostics.Dependency("privacy-storage", "unavailable");
        }

        await store.TryReleaseAsync(lease, clock.GetUtcNow(), cancellationToken);
        return PrivacyWorkState.Pending;
    }

    public async Task<byte[]?> ReadExportAsync(SharedSession session, Guid requestId, CancellationToken cancellationToken)
    {
        if (!await sessions.IsCurrentAsync(session, cancellationToken))
        {
            return null;
        }

        return await ReadArtifactAsync(new(new(session.TenantId, session.UserId), requestId), PrivacyArtifactKind.Export, cancellationToken);
    }

    public Task<byte[]?> ReadReceiptAsync(Guid tenantId, string? capability, CancellationToken cancellationToken)
    {
        var owner = protection.Open<PrivacyOwner>(tenantId, ReceiptPurpose, capability);
        return owner?.Account.TenantId == tenantId
            ? ReadArtifactAsync(owner, PrivacyArtifactKind.ErasureReceipt, cancellationToken) : Task.FromResult<byte[]?>(null);
    }

    public Task<PrivacyWorkState> ResumeErasureAsync(Guid tenantId, string? capability, CancellationToken cancellationToken)
    {
        var owner = protection.Open<PrivacyOwner>(tenantId, ReceiptPurpose, capability);
        return owner?.Account.TenantId == tenantId
            ? ProcessAsync(owner, cancellationToken) : Task.FromResult(PrivacyWorkState.Unavailable);
    }

    public async Task<int> CleanExpiredAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var deleted = 0;
        var now = clock.GetUtcNow();
        foreach (var artifact in await store.ExpiredArtifactsAsync(tenantId, now, cancellationToken))
        {
            if (now - artifact.ExpiresAt >= TimeSpan.FromHours(1))
            {
                AccountDiagnostics.Cleanup("overdue");
            }

            try
            {
                if (await store.TryStartDeletionAsync(artifact, now, cancellationToken))
                {
                    await files.DeleteAsync(artifact, cancellationToken);
                    if (await store.TryFinishDeletionAsync(artifact, cancellationToken))
                    {
                        AccountDiagnostics.Cleanup("removed");
                        deleted++;
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                AccountDiagnostics.Cleanup("retry");
            }
        }

        return deleted;
    }

    private async Task<bool> PrepareExportAsync(PrivacyLease lease, PrivacyPolicy policy, CancellationToken cancellationToken)
    {
        var profile = await store.ReadExportAsync(lease.Owner.Account, cancellationToken);
        if (profile is null)
        {
            return false;
        }

        var records = await ReadAuthorizationAsync(lease.Owner, cancellationToken);
        if (records is null)
        {
            return false;
        }

        var payload = JsonSerializer.SerializeToUtf8Bytes(new { Profile = profile, Authorization = records });
        return await PublishAsync(lease, policy, PrivacyArtifactKind.Export, payload, PrivacyStoreProgress.None, cancellationToken);
    }

    private async Task<IReadOnlyList<AuthorizationRecord>?> ReadAuthorizationAsync(PrivacyOwner owner,
        CancellationToken cancellationToken)
    {
        var records = new List<AuthorizationRecord>();
        Guid? cursor = null;
        do
        {
            var page = await authorization.ExportAsync(AuthorizationScope(owner), cursor, cancellationToken);
            records.AddRange(page.Records);
            cursor = page.NextCursor;
            if (records.Count > MaximumExportRecords)
            {
                return null;
            }
        } while (cursor is not null);

        return records;
    }

    private async Task<bool> CompleteErasureAsync(PrivacyLease lease, PrivacyRequest request, PrivacyPolicy policy,
        CancellationToken cancellationToken)
    {
        var authorizationCutoff = request.VerifiedAt!.Value.ToUniversalTime() - policy.AuthorizationRetention;
        await recovery.RequireReservationAsync(lease.Owner, policy.Revision, authorizationCutoff, cancellationToken);
        if (!request.StoreProgress.HasFlag(PrivacyStoreProgress.Identity) &&
            !await store.TryEraseIdentityAsync(lease, clock.GetUtcNow(), cancellationToken))
        {
            return false;
        }

        if (!request.StoreProgress.HasFlag(PrivacyStoreProgress.Authorization) &&
            !await EraseAndRecordAuthorizationAsync(lease, policy.Revision, authorizationCutoff, cancellationToken))
        {
            return false;
        }

        if (!request.StoreProgress.HasFlag(PrivacyStoreProgress.RecoveryEvidence))
        {
            await recovery.CommitAsync(lease.Owner, policy.Revision, authorizationCutoff, clock.GetUtcNow(), cancellationToken);
            if (!await store.TryProgressAsync(lease, PrivacyStoreProgress.RecoveryEvidence, clock.GetUtcNow(), cancellationToken))
            {
                return false;
            }
        }

        var payload = JsonSerializer.SerializeToUtf8Bytes(new ErasureReceipt(lease.Owner.RequestId, policy.Revision));
        const PrivacyStoreProgress required = PrivacyStoreProgress.Identity | PrivacyStoreProgress.Authorization | PrivacyStoreProgress.RecoveryEvidence;
        return await PublishAsync(lease, policy, PrivacyArtifactKind.ErasureReceipt, payload, required, cancellationToken);
    }

    private async Task<bool> EraseAndRecordAuthorizationAsync(PrivacyLease lease, string revision, DateTimeOffset cutoff,
        CancellationToken cancellationToken)
    {
        await recovery.RequireReservationAsync(lease.Owner, revision, cutoff, cancellationToken);
        await EraseAuthorizationAsync(authorization, AuthorizationScope(lease.Owner), cutoff, cancellationToken);
        return await store.TryProgressAsync(lease, PrivacyStoreProgress.Authorization, clock.GetUtcNow(), cancellationToken);
    }

    internal static async Task EraseAuthorizationAsync(IAuthorizationSubjectData authorization, VerifiedSubjectRequest scope,
        DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        await authorization.RevokeAsync(scope, cancellationToken);
        await authorization.EraseAsync(scope, cutoff.UtcDateTime, cancellationToken);
    }

    private async Task<bool> ErasureLedgerReadyAsync(PrivacyOwner owner, PrivacyPolicy policy, DateTimeOffset cutoff,
        CancellationToken cancellationToken)
    {
        try
        {
            await recovery.VerifyReadyAsync(owner, policy.Revision, cutoff, cancellationToken);
            return true;
        }
        catch (Exception error) when (IsPrivacyStorageFailure(error))
        {
            AccountDiagnostics.Dependency("erasure-ledger", "unavailable");
            return false;
        }
    }

    private async Task<bool> PrepareErasureAsync(PrivacyOwner owner, PrivacyPolicy policy, DateTimeOffset cutoff,
        InterruptedErasure? interrupted, CancellationToken cancellationToken)
    {
        try
        {
            if (interrupted is null)
            {
                await recovery.ReserveAsync(owner, policy.Revision, cutoff, cancellationToken);
            }
            else
            {
                await recovery.RequireReservationAsync(owner, policy.Revision, cutoff, cancellationToken);
            }
            return true;
        }
        catch (Exception error) when (IsPrivacyStorageFailure(error))
        {
            AccountDiagnostics.Dependency("erasure-ledger", "unavailable");
            return false;
        }
    }

    private static bool IsPrivacyStorageFailure(Exception error) => error is IOException or InvalidDataException or
        UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or JsonException or FormatException;

    private async Task<bool> PublishAsync(PrivacyLease lease, PrivacyPolicy policy, PrivacyArtifactKind kind,
        byte[] contents, PrivacyStoreProgress required, CancellationToken cancellationToken)
    {
        var artifactId = Guid.NewGuid();
        var now = clock.GetUtcNow();
        var reservation = new PrivacyArtifact(lease.Owner.Account.TenantId, artifactId, lease.Owner.RequestId, kind,
            artifactId.ToString("N"), now + ReservationWindow);
        var artifact = await store.ReserveArtifactAsync(lease, reservation, now, cancellationToken);
        if (artifact is null)
        {
            return false;
        }

        await files.StoreOnceAsync(artifact, contents, cancellationToken);
        return await store.TryPublishAsync(lease, artifact, clock.GetUtcNow(), policy.Retention(kind), required, cancellationToken);
    }

    private async Task<byte[]?> ReadArtifactAsync(PrivacyOwner owner, PrivacyArtifactKind kind, CancellationToken cancellationToken)
    {
        var request = await store.ReadRequestAsync(owner, cancellationToken);
        if (request is null || policies.Resolve(owner.Account.TenantId, request.PolicyRevision) is null)
        {
            return null;
        }

        var published = await store.ReadPublishedAsync(owner, kind, clock.GetUtcNow(), cancellationToken);
        return published is null ? null : await files.ReadAsync(published, cancellationToken);
    }

    private static VerifiedSubjectRequest AuthorizationScope(PrivacyOwner owner) =>
        new(owner.RequestId, owner.Account.TenantId, owner.Account.UserId);
}
