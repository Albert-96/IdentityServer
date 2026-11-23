using IdentityServer.Application.AdminPermissions;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.U1.Tests;

public sealed class RegistrationPermissionTests
{
    private static readonly Guid TenantId = FixtureAccounts.User.TenantId;
    private static readonly Guid Actor = FixtureAccounts.User.UserId;

    [Fact]
    public async Task ActiveTenantAdminCanRegister() =>
        Assert.True(await Permission().CanRegisterAsync(TenantId, Actor, Active(), default));

    [Fact]
    public async Task MissingOperationGrantDeniesRegistration() =>
        Assert.False(await Permission(allowed: false).CanRegisterAsync(TenantId, Actor, Active(), default));

    [Fact]
    public async Task AnotherTenantSessionDeniesRegistration() =>
        Assert.False(await Permission().CanRegisterAsync(TenantId, Actor, Active() with { TenantId = Guid.NewGuid() }, default));

    [Fact]
    public async Task MissingSessionDeniesRegistration() =>
        Assert.False(await Permission().CanRegisterAsync(TenantId, Actor, null, default));

    [Fact]
    public async Task AnotherSubjectCannotUseAnAdminsSession() =>
        Assert.False(await Permission().CanRegisterAsync(TenantId, Guid.NewGuid(), Active(), default));

    internal static SharedSession Active() =>
        new(Guid.NewGuid(), TenantId, Actor, SessionStatus.Active, DateTimeOffset.UtcNow.AddMinutes(2));

    internal static RegistrationPermission Permission(bool allowed = true) =>
        new(new FixtureAccounts { Allowed = allowed }, TimeProvider.System);
}
