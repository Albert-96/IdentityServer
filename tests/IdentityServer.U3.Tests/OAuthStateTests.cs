using IdentityServer.Domain.Authorization;

namespace IdentityServer.U3.Tests;

public sealed class OAuthStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(3, 0, RefreshPresentation.Current)]
    [InlineData(2, 9, RefreshPresentation.WithinGrace)]
    [InlineData(2, 10, RefreshPresentation.Reused)]
    [InlineData(1, 0, RefreshPresentation.Reused)]
    [InlineData(4, 0, RefreshPresentation.Inactive)]
    [InlineData(-1, 0, RefreshPresentation.Inactive)]
    [InlineData(3, 30, RefreshPresentation.Inactive)]
    public void RefreshPresentationHasBoundedGrace(long generation, int seconds, RefreshPresentation expected)
    {
        var family = new RefreshFamilyState(3, Now.AddSeconds(30), Now.AddMinutes(1), Now.AddSeconds(10), false);

        Assert.Equal(expected, family.Classify(generation, Now.AddSeconds(seconds)));
    }

    [Fact]
    public void RevokedOrAbsolutelyExpiredFamiliesCannotRotate()
    {
        var family = new RefreshFamilyState(3, Now.AddMinutes(1), Now.AddSeconds(30), Now.AddSeconds(10), false);

        Assert.Equal(RefreshPresentation.Inactive, (family with { Revoked = true }).Classify(3, Now));
        Assert.Equal(RefreshPresentation.Inactive, family.Classify(3, Now.AddSeconds(30)));
    }

    [Fact]
    public void SuccessorVerifiesBeforeActivationAndRetiredKeyVerifiesDuringOverlap()
    {
        var next = new SigningKeyVersion("next", "RS256", Now, Now.AddMinutes(1), null);
        var old = new SigningKeyVersion("old", "RS256", Now.AddDays(-90), Now.AddDays(-89), Now.AddMinutes(11));

        Assert.True(next.CanVerify(Now));
        Assert.False(next.CanSign(Now));
        Assert.True(next.CanSign(Now.AddMinutes(1)));
        Assert.True(old.CanVerify(Now.AddMinutes(1)));
        Assert.False(old.CanSign(Now.AddMinutes(1)));
        Assert.False(old.CanVerify(Now.AddMinutes(11)));
    }
}
