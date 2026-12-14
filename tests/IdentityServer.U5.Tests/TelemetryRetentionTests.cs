using IdentityServer.Application.Observability;

namespace IdentityServer.U5.Tests;

public sealed class TelemetryRetentionTests
{
    [Fact]
    public void ExplicitValuesAreRetainedIndependently()
    {
        var retention = TelemetryRetention.Create("7", "365", "14");

        Assert.Equal(new TelemetryRetention(7, 365, 14), retention);
    }

    [Theory]
    [InlineData(null, "365", "14")]
    [InlineData("7", null, "14")]
    [InlineData("7", "365", null)]
    [InlineData("0", "365", "14")]
    [InlineData("7", "-1", "14")]
    [InlineData("7", "365", "forever")]
    public void MissingOrInvalidProductionRetentionIsRejected(string? access, string? audit, string? diagnostics) =>
        Assert.Throws<InvalidOperationException>(() => TelemetryRetention.Create(access, audit, diagnostics));
}
