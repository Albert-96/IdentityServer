namespace IdentityServer.Domain.Authorization;

public static class RefreshTokenWindow
{
    public static readonly TimeSpan Sliding = TimeSpan.FromDays(14);
    public static readonly TimeSpan Absolute = TimeSpan.FromDays(90);

    public static DateTimeOffset? ExpiresAt(DateTimeOffset now, DateTimeOffset familyDeadline)
    {
        if (familyDeadline <= now)
        {
            return null;
        }

        var slidingDeadline = now + Sliding;
        return familyDeadline < slidingDeadline ? familyDeadline : slidingDeadline;
    }
}
