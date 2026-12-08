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

public interface IRefreshTokenRoutes
{
    Task<bool> IndexAsync(string token, Guid tenantId, DateTimeOffset expires);
    Task<Guid?> FindTenantAsync(string token);
}

public interface IUserInfoTokenRoutes
{
    Task<bool> IndexAsync(string token, Guid tenantId, DateTimeOffset expiry);
    Task<Guid?> FindTenantAsync(string token);
}

public sealed record PushedAuthorizationRoute(Guid TenantId, string ClientId, DateTimeOffset Expires);

public interface IPushedAuthorizationRoutes
{
    Task<bool> IndexAsync(string requestUri, PushedAuthorizationRoute route);
    Task<PushedAuthorizationRoute?> FindAsync(string requestUri);
    Task<PushedAuthorizationRoute?> ConsumeAsync(string requestUri);
}

public sealed class SharedStateUnavailableException(Exception? cause = null)
    : Exception("The shared verification state is unavailable.", cause);
