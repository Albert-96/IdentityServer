namespace IdentityServer.Domain.Authorization;

public enum DeviceAuthorizationStatus
{
    Pending,
    Approved,
    Denied,
    Consumed
}

public enum DevicePollOutcome
{
    Pending,
    SlowDown,
    Approved,
    Denied,
    Invalid,
    Expired
}

public sealed record DeviceAuthorizationState(
    Guid TenantId,
    string ClientId,
    DateTimeOffset ExpiresAt,
    DateTimeOffset NextPollAt,
    TimeSpan PollInterval,
    DeviceAuthorizationStatus Status,
    Guid? UserId = null,
    Guid? SessionId = null)
{
    public DeviceAuthorizationState? Decide(
        Guid tenantId, Guid userId, Guid sessionId, bool approve, DateTimeOffset now)
    {
        if (tenantId != TenantId || userId == Guid.Empty || sessionId == Guid.Empty ||
            now >= ExpiresAt || Status != DeviceAuthorizationStatus.Pending)
        {
            return null;
        }

        return this with
        {
            Status = approve ? DeviceAuthorizationStatus.Approved : DeviceAuthorizationStatus.Denied,
            UserId = userId,
            SessionId = sessionId
        };
    }

    public (DevicePollOutcome Outcome, DeviceAuthorizationState State) Poll(
        Guid tenantId, string clientId, DateTimeOffset now)
    {
        if (tenantId != TenantId || !string.Equals(clientId, ClientId, StringComparison.Ordinal) ||
            Status == DeviceAuthorizationStatus.Consumed)
        {
            return (DevicePollOutcome.Invalid, this);
        }

        if (now >= ExpiresAt)
        {
            return (DevicePollOutcome.Expired, this);
        }

        if (Status == DeviceAuthorizationStatus.Denied)
        {
            return (DevicePollOutcome.Denied, this);
        }

        if (now < NextPollAt)
        {
            var interval = PollInterval + TimeSpan.FromSeconds(5);
            return (DevicePollOutcome.SlowDown, this with { PollInterval = interval, NextPollAt = now + interval });
        }

        return Status == DeviceAuthorizationStatus.Approved
            ? (DevicePollOutcome.Approved, this with { Status = DeviceAuthorizationStatus.Consumed })
            : (DevicePollOutcome.Pending, this with { NextPollAt = now + PollInterval });
    }
}
