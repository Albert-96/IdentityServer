using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace IdentityServer.Infrastructure.SharedState;

public sealed class RedisAuthorizationState(
    IConnectionMultiplexer connection,
    IDataProtectionProvider protection,
    TimeProvider clock,
    IOptions<RedisAuthorizationOptions> options) : ISharedAuthorizationState, IAccountSessionState, IDPoPReplayStore,
    IRefreshTokenRoutes, IPushedAuthorizationRoutes, IUserInfoTokenRoutes, IClientAssertionReplayStore
{
    private const int SessionPageSize = 50;
    private const string ReplaceIfCurrent = """
        local ttl = redis.call('PTTL', KEYS[1])
        if ttl <= 0 or redis.call('GET', KEYS[1]) ~= ARGV[1] then return 0 end
        redis.call('PSETEX', KEYS[1], ttl, ARGV[2])
        return 1
        """;

    private const string IncrementWithExpiry =
        "local n = redis.call('INCR', KEYS[1]); if n == 1 then redis.call('PEXPIRE', KEYS[1], ARGV[1]) end; return n";

    private readonly IDataProtector protector = protection.CreateProtector("IdentityServer.SharedAuthorizationState.v1", options.Value.Namespace);

    public Task<bool> IndexAsync(string token, Guid tenantId, DateTimeOffset expires) =>
        WriteAsync(RefreshKey(token), new RefreshRoute(tenantId, expires), expires, When.NotExists);

    public async Task<Guid?> FindTenantAsync(string token)
    {
        var route = await ReadAsync<RefreshRoute>(RefreshKey(token));
        return route?.Expires > clock.GetUtcNow() ? route.TenantId : null;
    }

    private RedisKey RefreshKey(string token) =>
        $"{options.Value.Namespace}:refresh:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)))}";

    private sealed record RefreshRoute(Guid TenantId, DateTimeOffset Expires);

    Task<bool> IUserInfoTokenRoutes.IndexAsync(string token, Guid tenantId, DateTimeOffset expiry) =>
        WriteAsync(UserInfoKey(token), new RefreshRoute(tenantId, expiry), expiry, When.NotExists);

    async Task<Guid?> IUserInfoTokenRoutes.FindTenantAsync(string token)
    {
        var route = await ReadAsync<RefreshRoute>(UserInfoKey(token));
        return route?.Expires > clock.GetUtcNow() ? route.TenantId : null;
    }

    private RedisKey UserInfoKey(string token) =>
        $"{options.Value.Namespace}:userinfo:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)))}";

    public Task<bool> IndexAsync(string requestUri, PushedAuthorizationRoute route) =>
        WriteAsync(PushedKey(requestUri), route, route.Expires, When.NotExists);

    public async Task<PushedAuthorizationRoute?> FindAsync(string requestUri)
    {
        var route = await ReadAsync<PushedAuthorizationRoute>(PushedKey(requestUri));
        return route?.Expires > clock.GetUtcNow() ? route : null;
    }

    public async Task<PushedAuthorizationRoute?> ConsumeAsync(string requestUri)
    {
        var raw = await WithRedisAsync(database => database.StringGetDeleteAsync(PushedKey(requestUri)));
        if (!raw.HasValue)
        {
            return null;
        }

        var route = JsonSerializer.Deserialize<PushedAuthorizationRoute>(protector.Unprotect(raw.ToString()));
        return route?.Expires > clock.GetUtcNow() ? route : null;
    }

    private RedisKey PushedKey(string requestUri) =>
        $"{options.Value.Namespace}:par:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(requestUri)))}";

    public async Task<bool> TryReserveAsync(string proofKey, string proofId, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (lifetime <= TimeSpan.Zero)
        {
            return false;
        }

        var key = (RedisKey)$"{options.Value.Namespace}:dpop:{proofKey}:{proofId}";
        try
        {
            return await connection.GetDatabase().StringSetAsync(key, "1", lifetime, When.NotExists);
        }
        catch (RedisException)
        {
            return false;
        }
    }

    public async Task<bool> ReserveAsync(Guid tenantId, string clientId, string assertionId, TimeSpan lifetime,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (tenantId == Guid.Empty || lifetime <= TimeSpan.Zero)
        {
            return false;
        }

        var identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(clientId + ":" + assertionId)));
        var key = (RedisKey)$"{options.Value.Namespace}:client-assertion:{tenantId:N}:{identity}";
        try
        {
            return await connection.GetDatabase().StringSetAsync(key, "1", lifetime, When.NotExists);
        }
        catch (RedisException)
        {
            return false;
        }
    }

    public Task<bool> CreateRequestAsync(BrowserAuthorizationRequest request) =>
        WriteAsync(Key("authorization", request.RequestId), request, request.Expiry, When.NotExists);

    public async Task<BrowserAuthorizationRequest?> GetRequestAsync(Guid requestId)
    {
        var request = await ReadAsync<BrowserAuthorizationRequest>(Key("authorization", requestId));
        return request?.Expiry > clock.GetUtcNow() ? request : null;
    }

    public async Task<bool> ReplaceRequestAsync(BrowserAuthorizationRequest existing, BrowserAuthorizationRequest replacement)
    {
        if (existing.RequestId != replacement.RequestId || existing.Expiry != replacement.Expiry ||
            existing.Expiry <= clock.GetUtcNow())
        {
            return false;
        }

        return await WithRedisAsync(async database =>
        {
            var key = Key("authorization", existing.RequestId);
            var raw = await database.StringGetAsync(key);
            if (!raw.HasValue || !string.Equals(protector.Unprotect(raw.ToString()), Serialize(existing), StringComparison.Ordinal))
            {
                return false;
            }

            var result = await database.ScriptEvaluateAsync(ReplaceIfCurrent, [key], [raw, Protect(replacement)]);
            return (int)result == 1;
        });
    }

    public async Task StoreSessionAsync(SharedSession session)
    {
        var now = clock.GetUtcNow();
        if (!session.IsUsable(session.TenantId, session.UserId, now))
        {
            throw new SharedStateUnavailableException();
        }

        await WithRedisAsync(async database =>
        {
            var index = SessionIndex(new(session.TenantId, session.UserId));
            await database.SortedSetAddAsync(index, IndexMember(session), 0);
            await database.KeyExpireAsync(index, TimeSpan.FromDays(2));
            await database.SortedSetRemoveRangeByValueAsync(index, RedisValue.Null, IndexBoundary(now));
            if (!await database.StringSetAsync(SessionKey(session.TenantId, session.SessionId), Protect(session),
                session.Expiry - now, When.NotExists))
            {
                throw new SharedStateUnavailableException();
            }

            return true;
        });
    }

    public Task<bool> IndexCodeAsync(string code, AuthorizationCodeRoute route) =>
        WriteAsync(CodeKey(code), route, route.Expiry, When.NotExists);

    public async Task<AuthorizationCodeRoute?> GetCodeRouteAsync(string code)
    {
        var route = await ReadAsync<AuthorizationCodeRoute>(CodeKey(code));
        return route?.Expiry > clock.GetUtcNow() ? route : null;
    }

    public async Task<SharedSession?> GetSessionAsync(Guid tenantId, Guid sessionId)
    {
        var session = await ReadAsync<SharedSession>(SessionKey(tenantId, sessionId));
        return session?.SessionId == sessionId && session.IsUsable(tenantId, session.UserId, clock.GetUtcNow()) ? session : null;
    }

    public async Task<AccountSessionPage> ReadSessionsAsync(TenantAccountId owner, string? cursor)
    {
        var now = clock.GetUtcNow();
        var first = IndexBoundary(now);
        var minimum = cursor is { Length: 52 } && string.CompareOrdinal(cursor, first) > 0 ? cursor : first;
        var members = await WithRedisAsync(database => database.SortedSetRangeByValueAsync(SessionIndex(owner),
            minimum, RedisValue.Null, Exclude.Start, take: SessionPageSize + 1));
        var sessions = await Task.WhenAll(members.Take(SessionPageSize).Select(async member =>
        {
            return Guid.TryParseExact(member.ToString().AsSpan(20), "N", out var sessionId)
                ? await GetSessionAsync(owner.TenantId, sessionId) : null;
        }));
        return new(sessions.OfType<SharedSession>().Where(session => session.UserId == owner.UserId).ToArray(),
            members.Length > SessionPageSize ? members[SessionPageSize - 1].ToString() : null);
    }

    public Task<bool> TryEndSessionAsync(TenantAccountId owner, Guid sessionId) =>
        WithRedisAsync(async database =>
        {
            var key = SessionKey(owner.TenantId, sessionId);
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var raw = await database.StringGetAsync(key);
                if (ReadSession(raw) is not { } session || session.TenantId != owner.TenantId ||
                    session.UserId != owner.UserId || session.SessionId != sessionId)
                {
                    return false;
                }

                if (session.Status == SessionStatus.Revoked ||
                    await ReplaceSessionAsync(database, key, raw, session with { Status = SessionStatus.Revoked }))
                {
                    return true;
                }
            }

            return false;
        });

    public Task<SharedSession?> RenewIdleAsync(SharedSession session, TimeSpan idleWindow) =>
        WithRedisAsync(async database =>
        {
            var now = clock.GetUtcNow();
            var key = SessionKey(session.TenantId, session.SessionId);
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var raw = await database.StringGetAsync(key);
                if (ReadSession(raw) is not { } current || current.SessionId != session.SessionId ||
                    current.CredentialVersion != session.CredentialVersion ||
                    !current.IsUsable(session.TenantId, session.UserId, now))
                {
                    return null;
                }

                if (current.IdleExpiresAt is not { } idle)
                {
                    return current;
                }

                var absolute = current.AbsoluteExpiresAt ?? current.Expiry;
                var extended = now + idleWindow;
                var expires = extended < absolute ? extended : absolute;
                if (expires <= idle || expires - idle < TimeSpan.FromSeconds(15))
                {
                    return current;
                }

                var replacement = current with { IdleExpiresAt = expires };
                if (await ReplaceSessionAsync(database, key, raw, replacement))
                {
                    return replacement;
                }
            }

            return null;
        });

    public Task<bool> AllowAttemptAsync(string operation, Guid tenantId, string identity, int limit, TimeSpan window)
    {
        var identityHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        var key = (RedisKey)$"{options.Value.Namespace}:throttle:{operation}:{tenantId:N}:{identityHash}";
        return WithRedisAsync(async database =>
        {
            var result = await database.ScriptEvaluateAsync(IncrementWithExpiry, [key], [(long)window.TotalMilliseconds]);
            return (long)result <= limit;
        });
    }

    private Task<T?> ReadAsync<T>(RedisKey key) where T : class =>
        WithRedisAsync(async database =>
        {
            var data = await database.StringGetAsync(key);
            return data.IsNull ? null : JsonSerializer.Deserialize<T>(protector.Unprotect(data.ToString()));
        });

    private Task<bool> WriteAsync<T>(RedisKey key, T record, DateTimeOffset expiration, When when)
    {
        var ttl = expiration - clock.GetUtcNow();
        return ttl <= TimeSpan.Zero
            ? Task.FromResult(false)
            : WithRedisAsync(database => database.StringSetAsync(key, Protect(record), ttl, when));
    }

    private static string Serialize<T>(T record) => JsonSerializer.Serialize(record);
    private string Protect<T>(T record) => protector.Protect(Serialize(record));
    private SharedSession? ReadSession(RedisValue raw) =>
        raw.IsNull ? null : JsonSerializer.Deserialize<SharedSession>(protector.Unprotect(raw.ToString()));

    private async Task<bool> ReplaceSessionAsync(IDatabase database, RedisKey key, RedisValue raw, SharedSession session) =>
        (int)await database.ScriptEvaluateAsync(ReplaceIfCurrent, [key], [raw, Protect(session)]) == 1;

    private RedisKey SessionKey(Guid tenantId, Guid sessionId) => Key($"session:{tenantId:N}", sessionId);
    private RedisKey SessionIndex(TenantAccountId owner) => $"{options.Value.Namespace}:sessions:{owner.TenantId:N}:{owner.UserId:N}";
    private static string IndexBoundary(DateTimeOffset time) => $"{time.UtcTicks:D19}:";
    private static string IndexMember(SharedSession session) => $"{IndexBoundary(session.Expiry)}{session.SessionId:N}";
    private RedisKey Key(string family, Guid id) => $"{options.Value.Namespace}:{family}:{id:N}";
    private RedisKey CodeKey(string code) =>
        $"{options.Value.Namespace}:code:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)))}";

    private async Task<T> WithRedisAsync<T>(Func<IDatabase, Task<T>> action)
    {
        try
        {
            return await action(connection.GetDatabase());
        }
        catch (Exception exception) when (exception is RedisException or CryptographicException or JsonException)
        {
            throw new SharedStateUnavailableException(exception);
        }
    }
}

public sealed class RedisAuthorizationOptions
{
    public required string Namespace { get; init; }
}
