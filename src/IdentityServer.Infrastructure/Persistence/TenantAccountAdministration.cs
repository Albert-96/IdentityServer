using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed partial class TenantAccountStore
{
    public async Task<bool> ChangeStateAsync(TenantAccountId owner, long credentialVersion, AccountUserCommand command,
        CancellationToken cancellationToken)
    {
        CheckRoute(owner.TenantId);
        if (credentialVersion < 0 || credentialVersion == long.MaxValue || owner.UserId == Guid.Empty)
        {
            return false;
        }

        var members = User(owner).Where(user => user.AccountKind == AccountKind.Human && user.CredentialVersion == credentialVersion);
        var update = command switch
        {
            AccountUserCommand.Disable => SetStatusAsync(members.Where(user => user.Status == UserStatus.Active),
                UserStatus.Disabled, cancellationToken),
            AccountUserCommand.Enable => SetStatusAsync(members.Where(user => user.Status == UserStatus.Disabled &&
                (user.CredentialReference != null || database.UserLogins.Any(login => login.TenantId == owner.TenantId &&
                    login.UserId == owner.UserId))), UserStatus.Active, cancellationToken),
            AccountUserCommand.Unlock => members.Where(user => user.Status == UserStatus.Active).ExecuteUpdateAsync(set =>
                set.SetProperty(user => user.FailedCredentialAttempts, 0).SetProperty(user => user.LockoutUntil, (DateTimeOffset?)null),
                cancellationToken),
            AccountUserCommand.RequirePasswordReset => members.Where(user => user.Status == UserStatus.Active && user.CredentialReference != null)
                .ExecuteUpdateAsync(set => set.SetProperty(user => user.Status, UserStatus.RecoveryRequired)
                    .SetProperty(user => user.CredentialVersion, user => user.CredentialVersion + 1)
                    .SetProperty(user => user.CredentialReference, (string?)null)
                    .SetProperty(user => user.FailedCredentialAttempts, 0)
                    .SetProperty(user => user.LockoutUntil, (DateTimeOffset?)null), cancellationToken),
            _ => Task.FromResult(0),
        };
        return await update == 1;
    }

    private static Task<int> SetStatusAsync(IQueryable<TenantUser> user, UserStatus status, CancellationToken cancellationToken) =>
        user.ExecuteUpdateAsync(set => set.SetProperty(member => member.Status, status)
            .SetProperty(member => member.CredentialVersion, member => member.CredentialVersion + 1), cancellationToken);
}
