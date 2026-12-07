using System.Security.Cryptography;
using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public sealed record CredentialRecoveryEvidence(Guid OperationId, Guid SubjectId, long CredentialVersionCutoff);
public sealed record RestoreEvidence(string BackupCheckpoint, long AuthorizedErasureWatermark, long AuthorizedCredentialWatermark,
    IReadOnlyList<CredentialRecoveryEvidence> CredentialChanges);
public sealed record RestoreReconciliation(RecoveryCheckpoint Checkpoint,
    IReadOnlyList<(Guid SubjectId, ErasureReplayEntry Erasure)> Erasures,
    IReadOnlyList<CredentialRecoveryEvidence> CredentialChanges);

public interface IAccountRestoreTarget
{
    Task SuppressErasedAccountAsync(TenantAccountId account, DateTimeOffset now, CancellationToken cancellationToken);
    Task RequireFreshRecoveryAsync(TenantAccountId account, long cutoff, CancellationToken cancellationToken);
}

public sealed class AccountRestore(IErasureReplayStore erasures, AccountProofProtection protection, PrivacyPolicies policies)
{
    private const string CheckpointPurpose = "backup-checkpoint";
    private const string EvidencePurpose = "restore-authoritative-evidence";
    private const string AdmissionPurpose = "restore-admission-c09";

    public string ProtectCheckpoint(RecoveryCheckpoint checkpoint, DateTimeOffset expiresAt) =>
        protection.Seal(checkpoint.TenantId, CheckpointPurpose, checkpoint, expiresAt);

    public string ProtectAuthoritativeEvidence(Guid tenantId, RestoreEvidence evidence, DateTimeOffset expiresAt) =>
        protection.Seal(tenantId, EvidencePurpose, evidence, expiresAt);

    public async Task<RestoreReconciliation?> InspectAsync(Guid tenantId, string backupCheckpoint, string? checkpoint,
        string? authoritativeEvidence, CancellationToken cancellationToken)
    {
        if (ReadEvidence(tenantId, backupCheckpoint, checkpoint, authoritativeEvidence) is not { } evidence)
        {
            return null;
        }

        var (before, through) = evidence;
        try
        {
            var journal = await erasures.ReadAsync(tenantId, before.ErasureWatermark, through.AuthorizedErasureWatermark, cancellationToken);
            if (journal.Any(entry => !CanReplay(tenantId, entry)))
            {
                return null;
            }

            var replay = journal.Select(entry => (SubjectId: erasures.ReadSubject(entry), Erasure: entry)).ToArray();
            if (replay.Any(entry => entry.SubjectId == Guid.Empty))
            {
                return null;
            }

            return new(ThroughCheckpoint(before, through), replay, through.CredentialChanges);
        }
        catch (Exception error) when (IsEvidenceFailure(error))
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<InterruptedErasure>> InspectInterruptedAsync(Guid tenantId, string backupCheckpoint,
        string? checkpoint, string? authoritativeEvidence, string? priorAdmission, CancellationToken cancellationToken)
    {
        if (ReadEvidence(tenantId, backupCheckpoint, checkpoint, authoritativeEvidence) is not { } evidence ||
            !IsAdmitted(ThroughCheckpoint(evidence.Before, evidence.Through), priorAdmission))
        {
            return [];
        }

        try
        {
            var journal = await erasures.ReadRecoveryJournalAsync(tenantId, cancellationToken);
            if (journal.Completed.Count < evidence.Through.AuthorizedErasureWatermark ||
                journal.Pending.Any(entry => entry.Owner.Account.TenantId != tenantId || entry.Owner.RequestId == Guid.Empty ||
                    entry.Owner.Account.UserId == Guid.Empty || policies.Resolve(tenantId, entry.PolicyRevision) is null))
            {
                return [];
            }

            var replayedAndNew = journal.Completed.Skip((int)evidence.Before.ErasureWatermark).ToArray();
            if (replayedAndNew.Any(entry => !CanReplay(tenantId, entry)))
            {
                return [];
            }

            var newCompletions = replayedAndNew.Where(entry => entry.CompletionSequence > evidence.Through.AuthorizedErasureWatermark)
                .Select(entry => new InterruptedErasure(new(new(tenantId, erasures.ReadSubject(entry)), entry.RequestId),
                    entry.PolicyRevision, entry.AuthorizationCutoff!.Value));
            var interrupted = journal.Pending.Concat(newCompletions).ToArray();
            return interrupted.Any(entry => entry.Owner.Account.UserId == Guid.Empty) ? [] : interrupted;
        }
        catch (Exception error) when (IsEvidenceFailure(error))
        {
            return [];
        }
    }

    private (RecoveryCheckpoint Before, RestoreEvidence Through)? ReadEvidence(Guid tenantId, string backupCheckpoint,
        string? checkpoint, string? authoritativeEvidence)
    {
        var before = protection.Open<RecoveryCheckpoint>(tenantId, CheckpointPurpose, checkpoint);
        var through = protection.Open<RestoreEvidence>(tenantId, EvidencePurpose, authoritativeEvidence);
        if (before is null || through is null || before.TenantId != tenantId || before.BackupCheckpoint != backupCheckpoint ||
            through.BackupCheckpoint != backupCheckpoint || before.CredentialWatermark < 0 || before.ErasureWatermark < 0 ||
            through.AuthorizedErasureWatermark < before.ErasureWatermark || through.CredentialChanges is null ||
            through.AuthorizedCredentialWatermark < before.CredentialWatermark ||
            through.AuthorizedCredentialWatermark - before.CredentialWatermark != through.CredentialChanges.Count ||
            through.CredentialChanges.Any(evidence => evidence is null || evidence.OperationId == Guid.Empty || evidence.SubjectId == Guid.Empty ||
                evidence.CredentialVersionCutoff <= 0 || evidence.CredentialVersionCutoff == long.MaxValue) ||
            through.CredentialChanges.Select(evidence => evidence.OperationId).Distinct().Count() != through.CredentialChanges.Count)
        {
            return null;
        }

        return (before, through);
    }

    private bool CanReplay(Guid tenantId, ErasureReplayEntry entry) => entry.TenantId == tenantId && entry.RequestId != Guid.Empty &&
        entry.AuthorizationCutoff is { } cutoff && cutoff <= entry.CommittedAt && policies.Resolve(tenantId, entry.PolicyRevision) is not null;

    private static RecoveryCheckpoint ThroughCheckpoint(RecoveryCheckpoint before, RestoreEvidence through) =>
        before with { ErasureWatermark = through.AuthorizedErasureWatermark, CredentialWatermark = through.AuthorizedCredentialWatermark };

    private static bool IsEvidenceFailure(Exception error) => error is CryptographicException or IOException or InvalidDataException or
        UnauthorizedAccessException or FormatException or System.Text.Json.JsonException;

    public async Task<string?> ReconcileAsync(Guid tenantId, string backupCheckpoint, string sealedCheckpoint, string sealedEvidence,
        IAccountRestoreTarget target, IAuthorizationSubjectData authorization, TimeProvider clock,
        DateTimeOffset admissionExpiresAt, CancellationToken cancellationToken)
    {
        var plan = await InspectAsync(tenantId, backupCheckpoint, sealedCheckpoint, sealedEvidence, cancellationToken);
        if (plan is null)
        {
            return null;
        }

        foreach (var (subjectId, erasure) in plan.Erasures)
        {
            await target.SuppressErasedAccountAsync(new(tenantId, subjectId), clock.GetUtcNow(), cancellationToken);
            await AccountPrivacy.EraseAuthorizationAsync(authorization, new(erasure.RequestId, tenantId, subjectId),
                erasure.AuthorizationCutoff!.Value, cancellationToken);
        }

        foreach (var evidence in plan.CredentialChanges
            .GroupBy(item => item.SubjectId).Select(group => group.MaxBy(item => item.CredentialVersionCutoff)!))
        {
            await target.RequireFreshRecoveryAsync(new(tenantId, evidence.SubjectId), evidence.CredentialVersionCutoff, cancellationToken);
            await authorization.RevokeAsync(new VerifiedSubjectRequest(evidence.OperationId, tenantId, evidence.SubjectId), cancellationToken);
        }

        return protection.Seal(tenantId, AdmissionPurpose, plan.Checkpoint, admissionExpiresAt);
    }

    public bool IsAdmitted(RecoveryCheckpoint authoritative, string? marker) =>
        protection.Open<RecoveryCheckpoint>(authoritative.TenantId, AdmissionPurpose, marker) == authoritative;
}
