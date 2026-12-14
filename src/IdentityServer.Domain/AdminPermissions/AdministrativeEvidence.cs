namespace IdentityServer.Domain.AdminPermissions;

public sealed record EmployeeSupportRequest(
    Guid RequestId, Guid EmployeeId, Guid TargetTenantId, DateTimeOffset OccurredAt,
    string Outcome, DateTimeOffset? TokenExpiresAt);

public sealed class AdministrativeAuditHandoff
{
    public Guid EventId { get; init; }
    public Guid TenantId { get; init; }
    public required string SafePayload { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? DeliveredAt { get; set; }
    public DateTimeOffset? RetryAfter { get; set; }
    public int Attempts { get; set; }
    public byte[] Version { get; private set; } = [];
}
