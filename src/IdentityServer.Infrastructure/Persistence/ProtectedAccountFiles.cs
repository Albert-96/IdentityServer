using System.Globalization;
using System.Text.Json;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.AspNetCore.DataProtection;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class ProtectedAccountFiles(string root, IDataProtectionProvider protection, TimeProvider clock) : IPrivateAccountStorage
{
    private const int MaximumArtifactBytes = 16 * 1024 * 1024;

    public async Task StoreOnceAsync(PrivacyArtifact artifact, ReadOnlyMemory<byte> contents, CancellationToken cancellationToken)
    {
        var path = ArtifactPath(artifact);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var lease = await AtomicAccountFiles.AcquireAsync(path, cancellationToken);
        if (artifact.ExpiresAt <= clock.GetUtcNow() || File.Exists(path + ".deleted"))
        {
            throw new IOException("The artifact reservation has expired.");
        }

        if (contents.Length > MaximumArtifactBytes)
        {
            throw new IOException("The privacy artifact exceeds the permitted size.");
        }

        if (!File.Exists(path))
        {
            await AtomicAccountFiles.ReplaceAsync(path, Protector(artifact).Protect(contents.ToArray()), cancellationToken);
        }
    }

    public async Task<byte[]?> ReadAsync(PrivacyArtifact artifact, CancellationToken cancellationToken)
    {
        if (artifact.ExpiresAt <= clock.GetUtcNow() || artifact.DeletionStatus != PrivacyArtifactDeletionStatus.Published)
        {
            return null;
        }

        var path = ArtifactPath(artifact);
        try
        {
            var encrypted = await AtomicAccountFiles.ReadAsync(path, MaximumArtifactBytes + 4096, cancellationToken);
            return artifact.ExpiresAt > clock.GetUtcNow() ? Protector(artifact).Unprotect(encrypted) : null;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    public async Task DeleteAsync(PrivacyArtifact artifact, CancellationToken cancellationToken)
    {
        var path = ArtifactPath(artifact);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var lease = await AtomicAccountFiles.AcquireAsync(path, cancellationToken);
        if (!File.Exists(path + ".deleted"))
        {
            await AtomicAccountFiles.ReplaceAsync(path + ".deleted", [], cancellationToken);
        }

        File.Delete(path);
        File.Delete(path + ".pending");
    }

    private string ArtifactPath(PrivacyArtifact artifact)
    {
        if (artifact.TenantId == Guid.Empty || artifact.ArtifactId == Guid.Empty || artifact.RequestId == Guid.Empty ||
            artifact.PrivateStorageReference != artifact.ArtifactId.ToString("N"))
        {
            throw new UnauthorizedAccessException("Invalid private artifact reference.");
        }

        return Path.Combine(Path.GetFullPath(root), artifact.TenantId.ToString("N"), artifact.PrivateStorageReference);
    }

    private IDataProtector Protector(PrivacyArtifact artifact) =>
        protection.CreateProtector("IdentityServer.PrivacyArtifact.v1", artifact.TenantId.ToString("N"),
            artifact.RequestId.ToString("N"), artifact.ArtifactId.ToString("N"), artifact.Kind.ToString());
}

public sealed class ProtectedErasureLedger(string root, IDataProtectionProvider protection, int maximumBytes = 16 * 1024 * 1024)
    : IErasureReplayStore
{
    private const int MaximumLedgerBytes = 16 * 1024 * 1024;
    private const string Pending = "0000000000000000000";
    private readonly int capacity = Math.Clamp(maximumBytes, 1, MaximumLedgerBytes);

    private sealed record LedgerState(List<ErasureReplayEntry> LegacyEntries, List<ErasureLedgerReservation> Reservations);

    // Fixed-width slots charge the final sequence and completion time while the reservation is pending.
    private sealed record ErasureLedgerReservation(Guid RequestId, Guid TenantId, string ProtectedSubjectReference,
        string PolicyRevision, DateTimeOffset AuthorizationCutoff, string CompletionSequence, string CommittedAtTicks);

    public async Task InitializeAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var path = LedgerPath(tenantId);
        var directory = Path.GetDirectoryName(path)!;
        // Keep the provisioning marker when a tenant directory is lost.
        var provisioningMarker = Path.Combine(Path.GetFullPath(root), $"{tenantId:N}.ledger-provisioned");
        await using var lease = await AtomicAccountFiles.AcquireAsync(provisioningMarker, cancellationToken);
        if (File.Exists(provisioningMarker) || Directory.Exists(directory))
        {
            await ReadLedgerAsync(tenantId, cancellationToken);
            if (!File.Exists(provisioningMarker))
            {
                await AtomicAccountFiles.ReplaceAsync(provisioningMarker, [], cancellationToken);
            }

            return;
        }

        await AtomicAccountFiles.ReplaceAsync(provisioningMarker, [], cancellationToken);
        Directory.CreateDirectory(directory);
        await AtomicAccountFiles.ReplaceAsync(path, LedgerProtector(tenantId).Protect("[]"u8.ToArray()), cancellationToken);
    }

    public Task VerifyReadyAsync(PrivacyOwner owner, string policyRevision, DateTimeOffset authorizationCutoff,
        CancellationToken cancellationToken) => CheckReservationAsync(owner, policyRevision, authorizationCutoff,
            persist: false, cancellationToken);

    public Task ReserveAsync(PrivacyOwner owner, string policyRevision, DateTimeOffset authorizationCutoff,
        CancellationToken cancellationToken) => CheckReservationAsync(owner, policyRevision, authorizationCutoff,
            persist: true, cancellationToken);

    private async Task CheckReservationAsync(PrivacyOwner owner, string revision, DateTimeOffset cutoff,
        bool persist, CancellationToken cancellationToken)
    {
        var tenantId = owner.Account.TenantId;
        var path = LedgerPath(tenantId);
        await using var lease = await AtomicAccountFiles.AcquireAsync(path, cancellationToken);
        var state = await ReadLedgerAsync(tenantId, cancellationToken);
        if (FindLegacy(state, owner, revision, cutoff) is not null || FindReservation(state, owner, revision, cutoff) is not null)
        {
            return;
        }

        if (owner.RequestId == Guid.Empty || owner.Account.UserId == Guid.Empty || string.IsNullOrWhiteSpace(revision))
        {
            throw new InvalidDataException("The erasure reservation has an invalid binding.");
        }

        var subject = SubjectProtector(tenantId, owner.RequestId).Protect(owner.Account.UserId.ToString("N"));
        state.Reservations.Add(new(owner.RequestId, tenantId, subject, revision, cutoff, Pending, Pending));
        var encrypted = Encrypt(tenantId, state);
        if (encrypted.Length > capacity)
        {
            throw new IOException("The protected erasure ledger has reached its configured capacity.");
        }

        if (persist)
        {
            await AtomicAccountFiles.ReplaceAsync(path, encrypted, cancellationToken);
        }
        else
        {
            await using var destination = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            await using var probe = new FileStream(path + ".readiness", FileMode.Create, FileAccess.Write, FileShare.None,
                bufferSize: 4096, FileOptions.DeleteOnClose);
            await probe.WriteAsync(encrypted, cancellationToken);
            probe.Flush(flushToDisk: true);
        }
    }

    public async Task RequireReservationAsync(PrivacyOwner owner, string policyRevision, DateTimeOffset authorizationCutoff,
        CancellationToken cancellationToken)
    {
        await using var lease = await AtomicAccountFiles.AcquireAsync(LedgerPath(owner.Account.TenantId), cancellationToken);
        var state = await ReadLedgerAsync(owner.Account.TenantId, cancellationToken);
        if (FindLegacy(state, owner, policyRevision, authorizationCutoff) is null &&
            FindReservation(state, owner, policyRevision, authorizationCutoff) is null)
        {
            throw new InvalidDataException("The erasure has no durable ledger reservation.");
        }
    }

    public async Task<ErasureReplayEntry> CommitAsync(PrivacyOwner owner, string policyRevision,
        DateTimeOffset authorizationCutoff, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var tenant = owner.Account.TenantId;
        var path = LedgerPath(tenant);
        await using var lease = await AtomicAccountFiles.AcquireAsync(path, cancellationToken);
        var state = await ReadLedgerAsync(tenant, cancellationToken);
        if (FindLegacy(state, owner, policyRevision, authorizationCutoff) is { } legacy)
        {
            return legacy;
        }

        var reservation = FindReservation(state, owner, policyRevision, authorizationCutoff)
            ?? throw new InvalidDataException("The erasure has no durable ledger reservation.");
        if (reservation.CompletionSequence != Pending)
        {
            return ToReplayEntry(reservation);
        }

        var sequence = state.LegacyEntries.Count + 1L + state.Reservations.Count(entry => entry.CompletionSequence != Pending);
        var completed = reservation with { CompletionSequence = FixedWidth(sequence), CommittedAtTicks = FixedWidth(now.UtcTicks) };
        state.Reservations[state.Reservations.IndexOf(reservation)] = completed;
        await AtomicAccountFiles.ReplaceAsync(path, Encrypt(tenant, state), cancellationToken);
        return ToReplayEntry(completed);
    }

    private ErasureReplayEntry? FindLegacy(LedgerState state, PrivacyOwner owner, string revision, DateTimeOffset cutoff)
    {
        var entry = state.LegacyEntries.SingleOrDefault(entry => entry.RequestId == owner.RequestId);
        if (entry is not null)
        {
            VerifyBinding(owner, revision, cutoff, entry.PolicyRevision, entry.AuthorizationCutoff, entry.ProtectedSubjectReference);
        }

        return entry;
    }

    private ErasureLedgerReservation? FindReservation(LedgerState state, PrivacyOwner owner, string revision, DateTimeOffset cutoff)
    {
        var reservation = state.Reservations.SingleOrDefault(entry => entry.RequestId == owner.RequestId);
        if (reservation is not null)
        {
            VerifyBinding(owner, revision, cutoff, reservation.PolicyRevision, reservation.AuthorizationCutoff, reservation.ProtectedSubjectReference);
        }

        return reservation;
    }

    private void VerifyBinding(PrivacyOwner owner, string revision, DateTimeOffset cutoff, string recordedRevision,
        DateTimeOffset? recordedCutoff, string protectedSubject)
    {
        if (revision != recordedRevision || cutoff != recordedCutoff ||
            ReadSubject(owner.Account.TenantId, owner.RequestId, protectedSubject) != owner.Account.UserId)
        {
            throw new InvalidDataException("The erasure has conflicting recovery evidence.");
        }
    }

    public async Task<IReadOnlyList<ErasureReplayEntry>> ReadAsync(Guid tenantId, long after, long through,
        CancellationToken cancellationToken)
    {
        var journal = await ReadRecoveryJournalAsync(tenantId, cancellationToken);
        if (journal.Pending.Count != 0)
        {
            throw new InvalidDataException("The tenant has outstanding erasures that require reconciliation before restore admission.");
        }

        if (after < 0 || through < after || through != journal.Completed.Count)
        {
            throw new InvalidDataException("The erasure replay watermark cannot be verified.");
        }

        return journal.Completed.Skip((int)after).ToArray();
    }

    public async Task<ErasureRecoveryJournal> ReadRecoveryJournalAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var state = await ReadLedgerAsync(tenantId, cancellationToken);
        var completed = state.LegacyEntries.Concat(state.Reservations.Where(entry => entry.CompletionSequence != Pending)
            .Select(ToReplayEntry).OrderBy(entry => entry.CompletionSequence)).ToArray();
        var pending = state.Reservations.Where(entry => entry.CompletionSequence == Pending).Select(entry =>
            new InterruptedErasure(new(new(tenantId, ReadSubject(tenantId, entry.RequestId, entry.ProtectedSubjectReference)),
                entry.RequestId), entry.PolicyRevision, entry.AuthorizationCutoff)).ToArray();
        return new(completed, pending);
    }

    public Guid ReadSubject(ErasureReplayEntry entry) =>
        ReadSubject(entry.TenantId, entry.RequestId, entry.ProtectedSubjectReference);

    private Guid ReadSubject(Guid tenantId, Guid requestId, string subject) =>
        Guid.ParseExact(SubjectProtector(tenantId, requestId).Unprotect(subject), "N");

    private async Task<LedgerState> ReadLedgerAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await AtomicAccountFiles.ReadAsync(LedgerPath(tenantId), capacity, cancellationToken);
            var contents = LedgerProtector(tenantId).Unprotect(bytes);
            var state = contents.AsSpan().StartsWith("["u8)
                ? new LedgerState(JsonSerializer.Deserialize<List<ErasureReplayEntry>>(contents)!, [])
                : JsonSerializer.Deserialize<LedgerState>(contents);
            return ValidateState(state, tenantId);
        }
        catch (FileNotFoundException error)
        {
            throw new InvalidDataException("The independent erasure ledger is unavailable.", error);
        }
        catch (DirectoryNotFoundException error)
        {
            throw new InvalidDataException("The independent erasure ledger is unavailable.", error);
        }
    }

    private static LedgerState ValidateState(LedgerState? state, Guid tenantId)
    {
        if (state?.LegacyEntries is null || state.Reservations is null)
        {
            throw new InvalidDataException("The erasure ledger is invalid.");
        }

        var requestIds = new HashSet<Guid>();
        var sequences = new HashSet<long>();
        foreach (var entry in state.LegacyEntries)
        {
            if (entry is null || entry.TenantId != tenantId || entry.RequestId == Guid.Empty || !requestIds.Add(entry.RequestId) ||
                entry.CompletionSequence != sequences.Count + 1L || !sequences.Add(entry.CompletionSequence))
            {
                throw new InvalidDataException("The erasure ledger has an invalid legacy entry.");
            }
        }

        foreach (var reservation in state.Reservations)
        {
            if (reservation is null || reservation.TenantId != tenantId || reservation.RequestId == Guid.Empty ||
                !requestIds.Add(reservation.RequestId) || !TryReadSlot(reservation.CompletionSequence, out var sequence) ||
                !TryReadSlot(reservation.CommittedAtTicks, out var ticks) || ticks > DateTimeOffset.MaxValue.UtcTicks ||
                (sequence == 0 ? ticks != 0 : ticks == 0 || !sequences.Add(sequence)))
            {
                throw new InvalidDataException("The erasure ledger has an invalid reservation.");
            }
        }

        if (sequences.Any(sequence => sequence > sequences.Count))
        {
            throw new InvalidDataException("The erasure ledger does not contain a gap-free tenant sequence.");
        }

        return state;
    }

    private byte[] Encrypt(Guid tenantId, LedgerState state) => LedgerProtector(tenantId).Protect(JsonSerializer.SerializeToUtf8Bytes(state));

    private static string FixedWidth(long value) => value.ToString("D19", CultureInfo.InvariantCulture);

    private static bool TryReadSlot(string? value, out long number) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number) && value!.Length == Pending.Length;

    private static ErasureReplayEntry ToReplayEntry(ErasureLedgerReservation reservation) =>
        new(reservation.RequestId, reservation.TenantId, reservation.ProtectedSubjectReference, reservation.PolicyRevision,
            long.Parse(reservation.CompletionSequence, CultureInfo.InvariantCulture),
            new DateTimeOffset(long.Parse(reservation.CommittedAtTicks, CultureInfo.InvariantCulture), TimeSpan.Zero),
            reservation.AuthorizationCutoff);

    private string LedgerPath(Guid tenantId) => Path.IsPathFullyQualified(root) && tenantId != Guid.Empty
        ? Path.Combine(Path.GetFullPath(root), tenantId.ToString("N"), "erasure-ledger")
        : throw new InvalidDataException("An independent storage root and tenant are required for the erasure ledger.");

    private IDataProtector LedgerProtector(Guid tenantId) =>
        protection.CreateProtector("IdentityServer.ErasureLedger.v1", tenantId.ToString("N"));

    private IDataProtector SubjectProtector(Guid tenantId, Guid requestId) =>
        protection.CreateProtector("IdentityServer.ErasureSubject.v1", tenantId.ToString("N"), requestId.ToString("N"));
}

internal static class AtomicAccountFiles
{
    public static async Task<FileStream> AcquireAsync(string path, CancellationToken cancellationToken)
    {
        for (var retries = 0; ; retries++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(path + ".lease", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException exception) when (retries < 20 && (exception.HResult & 0xFFFF) is 11 or 32 or 33)
            {
                await Task.Delay(50, cancellationToken);
            }
        }
    }

    public static async Task ReplaceAsync(string path, byte[] contents, CancellationToken cancellationToken)
    {
        var temporary = path + ".pending";
        await using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await file.WriteAsync(contents, cancellationToken);
            file.Flush(flushToDisk: true);
        }

        File.Move(temporary, path, overwrite: true);
    }

    public static async Task<byte[]> ReadAsync(string path, int maximumBytes, CancellationToken cancellationToken)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (file.Length > maximumBytes)
        {
            throw new InvalidDataException("The protected file exceeds its permitted size.");
        }

        var contents = new byte[file.Length];
        await file.ReadExactlyAsync(contents, cancellationToken);
        return contents;
    }
}
