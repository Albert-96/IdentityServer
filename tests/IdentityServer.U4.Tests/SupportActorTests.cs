using System.Security.Claims;
using IdentityServer.Application.Authorization;

namespace IdentityServer.U4.Tests;

public sealed class SupportActorTests
{
    [Fact]
    public void ReadsExactlyOneOpaqueEmployeeActor()
    {
        var actor = Guid.NewGuid();
        var principal = Principal(System.Text.Json.JsonSerializer.Serialize(new { sub = actor.ToString("D") }));
        Assert.True(ResourceTokenAuthorization.TryReadSupportActor(principal, out var parsed));
        Assert.Equal(actor, parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid-json")]
    [InlineData("{\"sub\":\"00000000-0000-0000-0000-000000000000\"}")]
    [InlineData("{\"sub\":\"0c477085-039f-4247-a457-4f5482dcf341\",\"actor\":true}")]
    [InlineData("{\"sub\":\"0c477085-039f-4247-a457-4f5482dcf341\",\"sub\":\"0c477085-039f-4247-a457-4f5482dcf341\"}")]
    public void RejectsMalformedActor(string value) =>
        Assert.False(ResourceTokenAuthorization.TryReadSupportActor(Principal(value), out _));

    [Fact]
    public void RejectsDuplicateActorClaims()
    {
        const string actor = "{\"sub\":\"0c477085-039f-4247-a457-4f5482dcf341\"}";
        Assert.False(ResourceTokenAuthorization.TryReadSupportActor(Principal(actor, actor), out _));
    }

    private static ClaimsPrincipal Principal(params string[] actors) =>
        new(new ClaimsIdentity(actors.Select(actor => new Claim("act", actor)), "test"));
}
