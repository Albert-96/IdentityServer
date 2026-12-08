using IdentityServer.Domain.Authorization;

namespace IdentityServer.U3.Tests;

public sealed class DeviceAuthorizationStateTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Session = Guid.NewGuid();
    private static readonly DeviceAuthorizationState Pending =
        new(Tenant, "device-client", Now.AddMinutes(5), Now.AddSeconds(5), TimeSpan.FromSeconds(5),
            DeviceAuthorizationStatus.Pending);

    [Fact]
    public void PendingPollMovesTheNextPollTime()
    {
        var (outcome, next) = Pending.Poll(Tenant, "device-client", Now.AddSeconds(5));
        Assert.Equal(DevicePollOutcome.Pending, outcome);
        Assert.Equal(Now.AddSeconds(10), next.NextPollAt);
    }

    [Fact]
    public void EarlyPollIncreasesTheInterval()
    {
        var (outcome, next) = Pending.Poll(Tenant, "device-client", Now.AddSeconds(1));
        Assert.Equal(DevicePollOutcome.SlowDown, outcome);
        Assert.Equal(TimeSpan.FromSeconds(10), next.PollInterval);
        Assert.Equal(Now.AddSeconds(11), next.NextPollAt);
    }

    [Fact]
    public void ApprovalBindsTheSessionAndAllowsOneConsumption()
    {
        var approved = Assert.IsType<DeviceAuthorizationState>(Pending.Decide(Tenant, User, Session, true, Now));
        Assert.Equal(User, approved.UserId);
        Assert.Equal(Session, approved.SessionId);
        var (outcome, consumed) = approved.Poll(Tenant, "device-client", Now.AddSeconds(5));
        Assert.Equal(DevicePollOutcome.Approved, outcome);
        Assert.Equal(DevicePollOutcome.Invalid, consumed.Poll(Tenant, "device-client", Now.AddSeconds(10)).Outcome);
    }

    [Fact]
    public void DenialIsTerminal()
    {
        var denied = Assert.IsType<DeviceAuthorizationState>(Pending.Decide(Tenant, User, Session, false, Now));
        Assert.Equal(DevicePollOutcome.Denied, denied.Poll(Tenant, "device-client", Now.AddSeconds(5)).Outcome);
        Assert.Null(denied.Decide(Tenant, User, Session, true, Now));
    }

    [Fact]
    public void WrongTenantOrClientCannotUseTheTransaction()
    {
        Assert.Null(Pending.Decide(Guid.Empty, User, Session, true, Now));
        Assert.Equal(DevicePollOutcome.Invalid, Pending.Poll(Guid.Empty, "device-client", Now).Outcome);
        Assert.Equal(DevicePollOutcome.Invalid, Pending.Poll(Tenant, "another-client", Now).Outcome);
    }

    [Fact]
    public void ExpiredTransactionsCannotBeApprovedOrConsumed()
    {
        Assert.Null(Pending.Decide(Tenant, User, Session, true, Pending.ExpiresAt));
        Assert.Equal(DevicePollOutcome.Expired, Pending.Poll(Tenant, "device-client", Pending.ExpiresAt).Outcome);
    }
}
