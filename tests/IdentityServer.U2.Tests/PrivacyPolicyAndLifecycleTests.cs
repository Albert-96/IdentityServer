using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;

namespace IdentityServer.U2.Tests;

public sealed class PrivacyPolicyAndLifecycleTests
{
    [Theory]
    [InlineData(0, 3, 0, false)]
    [InlineData(1, 0, 0, false)]
    [InlineData(1, 3, -1, false)]
    [InlineData(1, 3, 0, true)]
    public void BothRetentionSettingsAreRequiredAndIndependent(int exportHours, int receiptHours, int authorizationHours, bool valid)
    {
        var policy = new PrivacyPolicy("approved", TimeSpan.FromHours(exportHours),
            TimeSpan.FromHours(receiptHours), TimeSpan.FromHours(authorizationHours));
        Assert.Equal(valid, policy.IsValid);
        Assert.Equal(TimeSpan.FromHours(exportHours), policy.Retention(PrivacyArtifactKind.Export));
        Assert.Equal(TimeSpan.FromHours(receiptHours), policy.Retention(PrivacyArtifactKind.ErasureReceipt));
    }

    [Fact]
    public void AVerifiedRequestResolvesOnlyItsOriginalApprovedRevisionAndTenant()
    {
        var tenant = Guid.NewGuid();
        var original = new PrivacyPolicy("approved-1", TimeSpan.FromHours(1), TimeSpan.FromDays(1), TimeSpan.Zero);
        var revised = original with { Revision = "approved-2", ErasureReceiptRetention = TimeSpan.FromDays(3) };
        var policies = new PrivacyPolicies(new Dictionary<(Guid, string), PrivacyPolicy>
        {
            [(tenant, original.Revision)] = original, [(tenant, revised.Revision)] = revised,
        }, new Dictionary<Guid, string> { [tenant] = revised.Revision });
        Assert.Equal(revised, policies.Active(tenant));
        Assert.Equal(original, policies.Resolve(tenant, original.Revision));
        Assert.Null(policies.Resolve(tenant, "withdrawn"));
        Assert.Null(policies.Resolve(Guid.NewGuid(), original.Revision));
    }

    [Fact]
    public void ReceiptShapeHasNoUsableSubjectIdentityOrCredentialFields()
    {
        var receipt = new ErasureReceipt(Guid.NewGuid(), "approved");
        using var parsed = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(receipt));
        Assert.Equal(new[] { "RequestId", "PolicyRevision" }, parsed.RootElement.EnumerateObject().Select(value => value.Name));
    }
}
