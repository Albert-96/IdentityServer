namespace IdentityServer.Domain.AdminPermissions;

public sealed class TenantApiReplay
{
    public Guid TenantId { get; init; }
    public required string OperationKey { get; init; }
    public required string RequestDigest { get; init; }
    public required string ProtectedResponse { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
}
