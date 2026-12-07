using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace IdentityServer.Host.U2;

internal sealed class AspNetPasskeyCeremony(IPasskeyHandler<TenantUser> handler, IHttpContextAccessor accessor) : IAccountPasskeyCeremony
{
    private HttpContext Context => accessor.HttpContext ?? throw new InvalidOperationException("Passkeys require a browser request.");

    public async Task<PasskeyOptions> BeginRegistrationAsync(TenantUser user)
    {
        var result = await handler.MakeCreationOptionsAsync(UserEntity(user), Context);
        return new(result.CreationOptionsJson, result.AttestationState ??
            throw new InvalidOperationException("Passkey registration options did not include challenge state."));
    }

    public async Task<PasskeyOptions> BeginSignInAsync()
    {
        var result = await handler.MakeRequestOptionsAsync(null, Context);
        return new(result.RequestOptionsJson, result.AssertionState ??
            throw new InvalidOperationException("Passkey sign-in options did not include challenge state."));
    }

    public async Task<UserPasskeyInfo?> VerifyRegistrationAsync(TenantUser user, string state, string credentialJson)
    {
        var result = await handler.PerformAttestationAsync(new PasskeyAttestationContext
        {
            HttpContext = Context, AttestationState = state, CredentialJson = credentialJson,
        });
        return result.Succeeded && result.UserEntity.Id == UserEntity(user).Id ? result.Passkey : null;
    }

    public async Task<AcceptedPasskey?> VerifySignInAsync(string state, string credentialJson)
    {
        var result = await handler.PerformAssertionAsync(new PasskeyAssertionContext
        {
            HttpContext = Context, AssertionState = state, CredentialJson = credentialJson,
        });
        return result.Succeeded ? new(result.User, result.Passkey) : null;
    }

    private static PasskeyUserEntity UserEntity(TenantUser user) =>
        new() { Id = user.UserId.ToString(), Name = user.Email, DisplayName = user.Email };
}

internal sealed class PasskeyReadStore(TenantBinding tenant, ITenantAccounts accounts, IAccountAuthenticationStore factors,
    AccountProofProtection protection) : IUserStore<TenantUser>, IUserPasskeyStore<TenantUser>
{
    public Task<string> GetUserIdAsync(TenantUser user, CancellationToken cancellationToken) => Task.FromResult(user.UserId.ToString());
    public Task<string?> GetUserNameAsync(TenantUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.Email);
    public Task<string?> GetNormalizedUserNameAsync(TenantUser user, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(user.UserName);
    public Task<TenantUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) =>
        Guid.TryParse(userId, out var id) && tenant.TenantId is { } tenantId
            ? accounts.FindByIdAsync(tenantId, id, cancellationToken) : Task.FromResult<TenantUser?>(null);
    public Task<TenantUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
        tenant.TenantId is { } id ? accounts.FindByNameAsync(id, normalizedUserName, cancellationToken)
            : Task.FromResult<TenantUser?>(null);

    public async Task<TenantUser?> FindByPasskeyIdAsync(byte[] credentialId, CancellationToken cancellationToken)
    {
        if (tenant.TenantId is not { } id || await factors.ReadPasskeyAsync(id, credentialId, cancellationToken) is not { } factor)
        {
            return null;
        }

        var member = await accounts.FindByIdAsync(id, factor.UserId, cancellationToken);
        return member is { Status: UserStatus.Active, AccountKind: AccountKind.Human } ? member : null;
    }

    public async Task<UserPasskeyInfo?> FindPasskeyAsync(TenantUser user, byte[] credentialId, CancellationToken cancellationToken)
    {
        var factor = await factors.ReadPasskeyAsync(user.TenantId, credentialId, cancellationToken);
        return factor?.UserId == user.UserId ? ReadCredential(factor) : null;
    }

    public async Task<IList<UserPasskeyInfo>> GetPasskeysAsync(TenantUser user, CancellationToken cancellationToken) =>
        (await factors.ReadFactorsAsync(new(user.TenantId, user.UserId), cancellationToken))
            .Where(factor => factor.Method == AuthenticatorMethod.Passkey)
            .Select(ReadCredential).OfType<UserPasskeyInfo>().ToList();

    public Task SetUserNameAsync(TenantUser user, string? userName, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public Task SetNormalizedUserNameAsync(TenantUser user, string? normalizedName, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public Task<IdentityResult> CreateAsync(TenantUser user, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IdentityResult> UpdateAsync(TenantUser user, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IdentityResult> DeleteAsync(TenantUser user, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task AddOrUpdatePasskeyAsync(TenantUser user, UserPasskeyInfo passkey, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public Task RemovePasskeyAsync(TenantUser user, byte[] credentialId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public void Dispose() { }

    private UserPasskeyInfo? ReadCredential(Authenticator factor) =>
        protection.Open<UserPasskeyInfo>(factor.TenantId, AccountPasskeys.MaterialPurpose, factor.ProtectedMaterial);
}
