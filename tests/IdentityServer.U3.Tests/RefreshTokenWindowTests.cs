using IdentityServer.Domain.Authorization;

namespace IdentityServer.U3.Tests;

public sealed class RefreshTokenWindowTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Deadline = Start.AddDays(90);

    [Theory]
    [InlineData(0, 14)]
    [InlineData(14, 28)]
    [InlineData(78, 90)]
    [InlineData(89, 90)]
    public void SuccessfulRotationMovesSlidingExpiryWithinTheOriginalFamily(int rotationDay, int expiresDay) =>
        Assert.Equal(Start.AddDays(expiresDay), RefreshTokenWindow.ExpiresAt(Start.AddDays(rotationDay), Deadline));

    [Theory]
    [InlineData(90)]
    [InlineData(91)]
    public void ExpiredFamilyBarsAnotherGeneration(int rotationDay) =>
        Assert.Null(RefreshTokenWindow.ExpiresAt(Start.AddDays(rotationDay), Deadline));
}
