using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed partial class TenantAccountStore(TenantDbContext database, TenantBinding binding) :
    IAccountAuthenticationStore, IAccountActivationStore, IAccountProofStore, IAccountUserStore
{
    private IQueryable<TenantUser> User(TenantAccountId account) =>
        database.Users.Where(user => user.TenantId == account.TenantId && user.UserId == account.UserId);

    private IQueryable<TenantUser> CurrentAccount(TenantAccountId account, long credentialVersion) =>
        User(account).Where(user => user.Status == UserStatus.Active && user.AccountKind == AccountKind.Human &&
            user.CredentialVersion == credentialVersion);

    private Task<int> LockAccountAsync(TenantAccountId account, long credentialVersion, CancellationToken cancellationToken) =>
        CurrentAccount(account, credentialVersion)
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.CredentialVersion, user => user.CredentialVersion),
                cancellationToken);

    private void CheckRoute(Guid tenantId)
    {
        if (tenantId == Guid.Empty || binding.TenantId != tenantId)
        {
            throw new UnauthorizedAccessException("The account does not belong to the resolved tenant.");
        }
    }

    private static bool IsDuplicate(DbUpdateException error) =>
        error.InnerException is SqlException { Number: 2601 or 2627 };

    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException error) when (IsDuplicate(error))
        {
            database.ChangeTracker.Clear();
            return false;
        }
    }
}
