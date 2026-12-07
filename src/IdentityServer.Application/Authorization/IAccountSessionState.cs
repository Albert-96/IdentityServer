using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.Application.Authorization;

public sealed record AccountSessionPage(IReadOnlyList<SharedSession> Sessions, string? NextCursor);

public interface IAccountSessionState
{
    Task<AccountSessionPage> ReadSessionsAsync(TenantAccountId owner, string? cursor);
    Task<bool> TryEndSessionAsync(TenantAccountId owner, Guid sessionId);
    Task<SharedSession?> RenewIdleAsync(SharedSession session, TimeSpan idleWindow);
}
