namespace IdentityServer.Domain.Tenants;

public enum TenantOperationKind { Provision, Move }

public enum TenantOperationPhase
{
    Approved, Paused, Drained, Copied, Verified, CutOver, Completed, Aborted
}

public sealed class TenantLifecycleOperation
{
    public Guid OperationId { get; init; }
    public Guid TenantId { get; init; }
    public TenantOperationKind Kind { get; init; }
    public TenantOperationPhase Phase { get; set; }
    public DateTimeOffset? WindowStartsAt { get; init; }
    public DateTimeOffset? WindowEndsAt { get; init; }
    public string? SourceRoute { get; init; }
    public required string TargetRoute { get; init; }
    public string? VerificationDigest { get; set; }
    public long AdmissionGeneration { get; set; }
    public DateTimeOffset? CutOverAt { get; set; }
    public byte[] Version { get; private set; } = [];
}

public sealed class TenantWriteFence
{
    public Guid TenantId { get; init; }
    public long Generation { get; set; }
    public bool Closed { get; set; }
    public Guid OperationId { get; set; }
    public string? VerificationDigest { get; set; }
    public byte[] Version { get; private set; } = [];
}
