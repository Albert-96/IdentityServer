namespace IdentityServer.Domain.Audit;

public enum AuditSpoolState
{
    Pending,
    Sending,
    Accepted,
    Partial,
    Uncertain,
    Rejected,
    Reconciled,
}

public sealed class AuditSpoolRecord
{
    public Guid EventId { get; init; }
    public required string PayloadDigest { get; init; }
    public string? SafePayload { get; set; }
    public DateTimeOffset ReceivedAt { get; init; }
    public AuditSpoolState State { get; set; }
    public Guid? BatchId { get; set; }
    public DateTimeOffset? AttemptedAt { get; set; }
    public int? AcceptedCount { get; set; }
    public int? RejectedCount { get; set; }
    public Guid? ReconciledBy { get; set; }
    public DateTimeOffset? ReconciledAt { get; set; }
    public string? Disposition { get; set; }
}
