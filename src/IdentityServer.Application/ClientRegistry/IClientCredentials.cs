namespace IdentityServer.Application.ClientRegistry;

public enum ClientCredentialStatus { Current, Overlap, Revoked }

public enum ClientCredentialResult { Success, NotFound, ClientIneligible, VersionConflict, AlreadyRecorded, StateConflict }

public static class ClientCredentialPolicy
{
    public static readonly TimeSpan MaximumOverlap = TimeSpan.FromDays(7);
}

public sealed record ClientCredentialMetadata(Guid CredentialId, ClientCredentialStatus Status, DateTimeOffset? ExpiresAt);

public sealed record ClientCredentialOperation(Guid Id, Guid? CredentialId, bool RecoveryEligible);

public sealed record ClientCredentialView(string Version, Guid ApplicationId,
    IReadOnlyList<ClientCredentialMetadata> Credentials, ClientCredentialOperation? Operation);

public sealed record ClientCredentialIssue(Guid ApplicationId, Guid CredentialId, string Secret, Guid OperationId,
    string Version, DateTimeOffset? OverlapDeadline);

public sealed record ClientCredentialChange(ClientCredentialResult Result, ClientCredentialIssue? Issue = null);

public interface IClientCredentials
{
    Task<ClientCredentialView?> ReadAsync(Guid tenantId, string clientId, Guid? operationId, CancellationToken cancellationToken);
    Task<ClientCredentialChange> RotateAsync(Guid tenantId, string clientId, string version, Guid operationId,
        TimeSpan overlap, CancellationToken cancellationToken);
    Task<ClientCredentialChange> RecoverAsync(Guid tenantId, string clientId, string version, Guid operationId,
        Guid lostOperationId, CancellationToken cancellationToken);
}
