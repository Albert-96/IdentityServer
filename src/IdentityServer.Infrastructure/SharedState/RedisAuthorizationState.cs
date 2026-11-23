using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace IdentityServer.Infrastructure.SharedState;

public sealed class RedisAuthorizationState(
    IConnectionMultiplexer connection,
    IDataProtectionProvider protection,
    TimeProvider clock,
    IOptions<RedisAuthorizationOptions> options) : ISharedAuthorizationState
{
    private const string ReplaceIfCurrent = """
        local ttl = redis.call('PTTL', KEYS[1])
        if ttl <= 0 or redis.call('GET', KEYS[1]) ~= ARGV[1] then return 0 end
        redis.call('PSETEX', KEYS[1], ttl, ARGV[2])
        return 1
        """;

    private const string IncrementWithExpiry =
        "local n = redis.call('INCR', KEYS[1]); if n == 1 then redis.call('PEXPIRE', KEYS[1], ARGV[1]) end; return n";

    private readonly IDataProtector protector = protection.CreateProtector("IdentityServer.SharedAuthorizationState.v1", options.Value.Namespace);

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
        if (!await WriteAsync(Key($"session:{session.TenantId:N}", session.SessionId), session, session.Expiry, When.Always))
        {
            throw new SharedStateUnavailableException();
        }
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
        var session = await ReadAsync<SharedSession>(Key($"session:{tenantId:N}", sessionId));
        return session?.Expiry > clock.GetUtcNow() ? session : null;
    }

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
