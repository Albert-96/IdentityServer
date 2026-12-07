using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using IdentityServer.Infrastructure.SharedState;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.U2.IntegrationTests;

public sealed class AccountStoreTests(AccountSqlFixture fixture) : IClassFixture<AccountSqlFixture>
{
    [Fact]
    public async Task FailedAttemptsAccumulateAcrossDbContextsAndExpireAtTheSharedDeadline()
    {
        var owner = new TenantAccountId(Guid.NewGuid(), Guid.NewGuid());
        await using var first = fixture.Open(owner.TenantId);
        await first.Database.MigrateAsync();
        var user = Account(owner);
        first.Users.Add(user);
        await first.SaveChangesAsync();
        await using var second = fixture.Open(owner.TenantId);
        var now = DateTimeOffset.UtcNow;
        var window = TimeSpan.FromMinutes(1);
        var firstStore = new TenantAccountStore(first, Binding(owner.TenantId));
        var secondStore = new TenantAccountStore(second, Binding(owner.TenantId));

        var outcomes = await Task.WhenAll(firstStore.RecordPasswordAttemptAsync(user, now, false, 2, window, default),
            secondStore.RecordPasswordAttemptAsync(user, now, false, 2, window, default));
        Assert.All(outcomes, Assert.True);
        Assert.False(await secondStore.RecordPasswordAttemptAsync(user, now, true, 2, window, default));
        Assert.True(await secondStore.RecordPasswordAttemptAsync(user, now + window, true, 2, window, default));
        Assert.Equal(0, (await second.Users.AsNoTracking().SingleAsync()).FailedCredentialAttempts);
    }

    [Fact]
    public async Task InviteAndRecoveryCodeCanEachBeClaimedOnlyOnce()
    {
        var owner = new TenantAccountId(Guid.NewGuid(), Guid.NewGuid());
        await using var first = fixture.Open(owner.TenantId);
        await first.Database.MigrateAsync();
        await using var second = fixture.Open(owner.TenantId);
        var firstStore = new TenantAccountStore(first, Binding(owner.TenantId));
        var secondStore = new TenantAccountStore(second, Binding(owner.TenantId));
        var now = DateTimeOffset.UtcNow;
        var user = Account(owner) with { Status = UserStatus.Invited, CredentialReference = null };
        var invitation = new Invitation(owner.TenantId, Guid.NewGuid(), user.Email, user.UserId, now.AddMinutes(1), "fixture-proof");
        Assert.True(await firstStore.TryCreateInvitationAsync(invitation, user, default));
        Assert.False(await secondStore.TryCreateInvitationAsync(invitation with { InvitationId = Guid.NewGuid() }, user, default));

        var claims = await Task.WhenAll(firstStore.TryRedeemAsync(invitation, now, "first", null, default),
            secondStore.TryRedeemAsync(invitation, now, "second", null, default));
        Assert.Single(claims, value => value);

        var factor = new Authenticator(owner.TenantId, Guid.NewGuid(), owner.UserId, AuthenticatorMethod.RecoveryCode, "fixture")
        {
            Status = AuthenticatorStatus.Enrolled,
        };
        Assert.True(await firstStore.TryAddFactorAsync(owner, 0, factor, default));
        var consumed = await Task.WhenAll(firstStore.TryConsumeCodeAsync(factor, default), secondStore.TryConsumeCodeAsync(factor, default));
        Assert.Single(consumed, value => value);
    }

    [Fact]
    public async Task AccountAdministrationFencesOldVersionsAndDoesNotEnableErasedUsers()
    {
        var owner = new TenantAccountId(Guid.NewGuid(), Guid.NewGuid());
        await using var database = fixture.Open(owner.TenantId);
        await database.Database.MigrateAsync();
        database.Users.Add(Account(owner));
        await database.SaveChangesAsync();
        var store = new TenantAccountStore(database, Binding(owner.TenantId));
        Assert.True(await store.ChangeStateAsync(owner, 0, AccountUserCommand.Disable, default));
        Assert.False(await store.ChangeStateAsync(owner, 0, AccountUserCommand.Enable, default));
        Assert.True(await store.ChangeStateAsync(owner, 1, AccountUserCommand.Enable, default));
        Assert.True(await store.ChangeStateAsync(owner, 2, AccountUserCommand.RequirePasswordReset, default));
        var reset = await database.Users.AsNoTracking().SingleAsync();
        Assert.Equal(3, reset.CredentialVersion);
        Assert.Equal(UserStatus.RecoveryRequired, reset.Status);
        Assert.Null(reset.CredentialReference);

        var privacy = new PrivacyStore(database, Binding(owner.TenantId));
        await privacy.SuppressErasedAccountAsync(owner, DateTimeOffset.UtcNow, default);
        Assert.False(await store.ChangeStateAsync(owner, 3, AccountUserCommand.Enable, default));
    }

    [Fact]
    public async Task ConsentAndLinkedRefreshUseTheSameGrantAcrossReplicas()
    {
        var owner = new TenantAccountId(Guid.NewGuid(), Guid.NewGuid());
        await using var first = fixture.Open(owner.TenantId);
        await first.Database.MigrateAsync();
        await using var second = fixture.Open(owner.TenantId);
        var application = new TenantApplication { Id = Guid.NewGuid(), TenantId = owner.TenantId, ClientId = "fixture" };
        first.Users.Add(Account(owner));
        first.Applications.Add(application);
        await first.SaveChangesAsync();

        var consent = new AccountConsent(owner, application.Id, Guid.NewGuid(), ["openid", "profile"]);
        var grantStore = new AccountAuthorizationStore(first, Binding(owner.TenantId));
        var replica = new AccountAuthorizationStore(second, Binding(owner.TenantId));
        Assert.True(await grantStore.TryRecordConsentAsync(consent, DateTimeOffset.UtcNow, default));
        Assert.True(await replica.TryRecordConsentAsync(consent, DateTimeOffset.UtcNow, default));

        var session = Guid.NewGuid();
        first.Tokens.Add(new TenantToken
        {
            Id = Guid.NewGuid(), TenantId = owner.TenantId, Subject = owner.UserId.ToString(),
            Authorization = await first.Grants.SingleAsync(), SessionId = session, CredentialVersion = 0,
            Type = TokenTypeIdentifiers.RefreshToken, Status = Statuses.Valid,
        });
        await first.SaveChangesAsync();
        Assert.True(await replica.IsRefreshBindingActiveAsync(owner, consent.OperationId, session, 0, default));
        Assert.Equal(consent.OperationId, Assert.Single((await replica.ReadGrantsAsync(owner, null, default)).Grants).GrantId);
        Assert.True(await grantStore.RevokeGrantAsync(owner, consent.OperationId, default));
        Assert.True(await replica.RevokeGrantAsync(owner, consent.OperationId, default));
        Assert.False(await replica.IsGrantActiveAsync(consent, default));
        Assert.False(await replica.IsRefreshBindingActiveAsync(owner, consent.OperationId, session, 0, default));
        Assert.Empty((await replica.ReadGrantsAsync(owner with { UserId = Guid.NewGuid() }, null, default)).Grants);
    }

    [Fact]
    public async Task RedisListsOwnedSessionsAndPreservesRevocationAcrossInstances()
    {
        var redis = Environment.GetEnvironmentVariable("IDENTITYSERVER_REDIS_TEST_ENDPOINT")
            ?? throw new InvalidOperationException("Configure the disposable Redis test endpoint.");
        var options = ConfigurationOptions.Parse(redis);
        Assert.All(options.EndPoints, endpoint => Assert.Contains(endpoint.ToString()?.Split(':')[0], new[] { "127.0.0.1", "localhost" }));
        using var firstConnection = await ConnectionMultiplexer.ConnectAsync(options);
        using var secondConnection = await ConnectionMultiplexer.ConnectAsync(options);
        var protection = new EphemeralDataProtectionProvider();
        var now = DateTimeOffset.UtcNow;
        var clock = new AccountTestClock(now);
        var deployment = Options.Create(new RedisAuthorizationOptions { Namespace = $"u2-test:{Guid.NewGuid():N}" });
        var first = new RedisAuthorizationState(firstConnection, protection, clock, deployment);
        var second = new RedisAuthorizationState(secondConnection, protection, clock, deployment);
        var owner = new TenantAccountId(Guid.NewGuid(), Guid.NewGuid());
        var session = new SharedSession(Guid.NewGuid(), owner.TenantId, owner.UserId, SessionStatus.Active, now.AddMinutes(10))
        {
            IdleExpiresAt = now.AddMinutes(1), AbsoluteExpiresAt = now.AddMinutes(10), AuthenticatedAt = now,
        };
        await first.StoreSessionAsync(session);

        Assert.Equal(session, Assert.Single((await second.ReadSessionsAsync(owner, null)).Sessions));
        Assert.Empty((await second.ReadSessionsAsync(owner with { UserId = Guid.NewGuid() }, null)).Sessions);
        var renewed = await second.RenewIdleAsync(session, TimeSpan.FromMinutes(30));
        Assert.Equal(session.AbsoluteExpiresAt, renewed?.IdleExpiresAt);
        Assert.Equal(session.AuthenticatedAt, renewed?.AuthenticatedAt);
        Assert.True(await first.TryEndSessionAsync(owner, session.SessionId));
        Assert.True(await second.TryEndSessionAsync(owner, session.SessionId));
        Assert.Null(await second.GetSessionAsync(owner.TenantId, session.SessionId));
        Assert.Null(await second.RenewIdleAsync(renewed!, TimeSpan.FromMinutes(1)));
    }

    internal static TenantBinding Binding(Guid tenantId)
    {
        var result = new TenantBinding();
        result.Bind(tenantId, "fixture");
        return result;
    }

    private static TenantUser Account(TenantAccountId owner) =>
        new(owner.TenantId, owner.UserId, "person@example.test", "PERSON@EXAMPLE.TEST", UserStatus.Active, AccountKind.Human, "fixture");
}

internal sealed class AccountTestClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
