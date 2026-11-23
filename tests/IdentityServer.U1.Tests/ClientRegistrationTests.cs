using IdentityServer.Application.ClientRegistry;

namespace IdentityServer.U1.Tests;

public sealed class ClientRegistrationTests
{
    private static readonly RegisterClientInput Valid = new("client", "Client", ["https://localhost:7444/signin-oidc"],
        ["https://localhost:7444/signout-callback-oidc"], "authorization_code", ["openid", "sample.read"]);

    [Fact]
    public async Task ValidRegistrationReturnsOneTimeSecret()
    {
        var (outcome, store) = await RegisterAsync(Valid);
        Assert.Equal(RegistrationStatus.Registered, outcome.Status);
        Assert.NotEmpty(outcome.Client!.Secret);
        Assert.Equal(FixtureAccounts.User.TenantId, store.LastRegistration!.TenantId);
    }

    [Fact]
    public async Task DuplicateIsAConflictWithoutASecret()
    {
        var (outcome, _) = await RegisterAsync(Valid, duplicate: true);
        Assert.Equal(RegistrationStatus.Conflict, outcome.Status);
        Assert.Null(outcome.Client);
    }

    [Fact]
    public async Task PlainHttpSignInCallbackIsRejected() =>
        await RejectAsync(Valid with { RedirectUris = ["http://localhost/callback"] }, "redirectUris");

    [Fact]
    public async Task FragmentInPostLogoutCallbackIsRejected() =>
        await RejectAsync(Valid with { PostLogoutRedirectUris = ["https://localhost/callback#unexpected"] }, "postLogoutRedirectUris");

    [Fact]
    public async Task UnsupportedGrantIsRejected() =>
        await RejectAsync(Valid with { Grant = "password" }, "grant");

    [Fact]
    public async Task ScopeMissingFromTenantIsRejected() =>
        await RejectAsync(Valid with { Scopes = ["openid", "another-tenant-scope"] }, "scopes");

    private static async Task RejectAsync(RegisterClientInput input, string field)
    {
        var (outcome, store) = await RegisterAsync(input);
        Assert.Equal(RegistrationStatus.Invalid, outcome.Status);
        Assert.Contains(field, outcome.Errors!.Keys);
        Assert.Null(store.LastRegistration);
    }

    private static async Task<(RegistrationResult Outcome, FixtureClientRegistry Store)> RegisterAsync(
        RegisterClientInput input, bool duplicate = false)
    {
        var store = new FixtureClientRegistry { Duplicate = duplicate };
        var useCase = new RegisterClient(RegistrationPermissionTests.Permission(), store);
        var session = RegistrationPermissionTests.Active();
        return (await useCase.ExecuteAsync(session.TenantId, session.UserId, session, input, default), store);
    }
}
