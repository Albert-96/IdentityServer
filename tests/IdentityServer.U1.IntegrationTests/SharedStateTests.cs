using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;
using IdentityServer.Infrastructure.SharedState;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace IdentityServer.U1.IntegrationTests;

public sealed class SharedStateTests
{
    [Fact]
    public async Task SessionsAndThrottlesAreSharedAcrossIsolatedProviders()
    {
        using var firstConnection = await ConnectAsync();
        using var secondConnection = await ConnectAsync();
        var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{Guid.NewGuid():N}-test-keys"));
        string deployment = $"test:{Guid.NewGuid():N}";
        var tenantId = Guid.NewGuid();

        var first = CreateState(firstConnection, root, deployment);
        var session = new SharedSession(Guid.NewGuid(), tenantId, Guid.NewGuid(),
            SessionStatus.Active, DateTimeOffset.UtcNow.AddSeconds(20));
        await first.StoreSessionAsync(session);

        var second = CreateState(secondConnection, root, deployment);
        Assert.Equal(session, await second.GetSessionAsync(tenantId, session.SessionId));
        Assert.Null(await second.GetSessionAsync(Guid.NewGuid(), session.SessionId));
        Assert.True(await first.AllowAttemptAsync("login", tenantId, "synthetic-identity", 1, TimeSpan.FromSeconds(20)));
        Assert.False(await second.AllowAttemptAsync("login", tenantId, "synthetic-identity", 1, TimeSpan.FromSeconds(20)));
        Assert.True(await second.AllowAttemptAsync("login", Guid.NewGuid(), "synthetic-identity", 1, TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public async Task ConcurrentRequestTransitionHasOneWinnerAndExpiringState()
    {
        using var connection = await ConnectAsync();
        var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{Guid.NewGuid():N}-test-keys"));
        var state = CreateState(connection, root, $"test:{Guid.NewGuid():N}");
        var pending = new BrowserAuthorizationRequest(Guid.NewGuid(), "synthetic-client", "https://localhost/callback",
            "synthetic-challenge", ["openid"], null, null, DateTimeOffset.UtcNow.AddSeconds(5));
        Assert.True(await state.CreateRequestAsync(pending));
        Assert.False(await state.CreateRequestAsync(pending));

        var candidates = new[]
        {
            pending with { Status = BrowserRequestStatus.CodeIssued, SessionId = Guid.NewGuid() },
            pending with { Status = BrowserRequestStatus.Denied }
        };
        var results = await Task.WhenAll(candidates.Select(candidate => state.ReplaceRequestAsync(pending, candidate)));

        Assert.Single(results, static accepted => accepted);
        Assert.False(await state.ReplaceRequestAsync(pending, candidates[0]));
        Assert.NotEqual(BrowserRequestStatus.Pending, (await state.GetRequestAsync(pending.RequestId))!.Status);
        await Task.Delay(pending.Expiry - DateTimeOffset.UtcNow + TimeSpan.FromMilliseconds(100));
        Assert.Null(await state.GetRequestAsync(pending.RequestId));
    }

    [Fact]
    public async Task UnavailableRedisCannotApproveSessionOrThrottle()
    {
        var settings = ConfigurationOptions.Parse("127.0.0.1:1");
        settings.ConnectRetry = 0;
        settings.AbortOnConnectFail = false;
        settings.BacklogPolicy = BacklogPolicy.FailFast;
        settings.ConnectTimeout = 250;
        settings.AsyncTimeout = 250;
        using var connection = await ConnectionMultiplexer.ConnectAsync(settings);
        var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{Guid.NewGuid():N}-test-keys"));
        var state = CreateState(connection, root, $"test:{Guid.NewGuid():N}");

        await Assert.ThrowsAsync<SharedStateUnavailableException>(() => state.GetSessionAsync(Guid.NewGuid(), Guid.NewGuid()));
        await Assert.ThrowsAsync<SharedStateUnavailableException>(() =>
            state.AllowAttemptAsync("token", Guid.NewGuid(), "test-client", 1, TimeSpan.FromSeconds(20)));
    }

    private static Task<ConnectionMultiplexer> ConnectAsync()
    {
        var address = Environment.GetEnvironmentVariable("IDENTITYSERVER_REDIS_TEST_ENDPOINT")
            ?? throw new InvalidOperationException("Set IDENTITYSERVER_REDIS_TEST_ENDPOINT to the isolated Redis endpoint.");
        var options = ConfigurationOptions.Parse(address);
        Assert.All(options.EndPoints, endpoint => Assert.Contains(endpoint.ToString()?.Split(':')[0], new[] { "127.0.0.1", "localhost" }));
        return ConnectionMultiplexer.ConnectAsync(options);
    }

    private static RedisAuthorizationState CreateState(IConnectionMultiplexer connection, DirectoryInfo keyRing, string deployment) =>
        new(connection, DataProtectionProvider.Create(keyRing, options => options.SetApplicationName(deployment)),
            TimeProvider.System, Options.Create(new RedisAuthorizationOptions { Namespace = deployment }));
}
