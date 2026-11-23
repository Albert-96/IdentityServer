using IdentityServer.Domain.Authorization;

namespace IdentityServer.Application.Authorization;

public interface ISharedAuthorizationState
{
    Task<bool> CreateRequestAsync(BrowserAuthorizationRequest request);
    Task<BrowserAuthorizationRequest?> GetRequestAsync(Guid requestId);
    Task<bool> ReplaceRequestAsync(BrowserAuthorizationRequest existing, BrowserAuthorizationRequest replacement);
    Task<bool> IndexCodeAsync(string code, AuthorizationCodeRoute route);
    Task<AuthorizationCodeRoute?> GetCodeRouteAsync(string code);
    Task StoreSessionAsync(SharedSession session);
    Task<SharedSession?> GetSessionAsync(Guid tenantId, Guid sessionId);
    Task<bool> AllowAttemptAsync(string operation, Guid tenantId, string identity, int limit, TimeSpan window);
}

public sealed record AuthorizationCodeRoute(Guid RequestId, Guid TenantId, DateTimeOffset Expiry);

public sealed class SharedStateUnavailableException(Exception? cause = null)
    : Exception("The shared verification state is unavailable.", cause);
