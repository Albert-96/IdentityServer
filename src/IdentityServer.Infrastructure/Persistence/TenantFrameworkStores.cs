using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenIddict.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class TenantGrantStore(
    IMemoryCache cache,
    IOpenIddictEntityFrameworkCoreContext context,
    IOptionsMonitor<OpenIddictEntityFrameworkCoreOptions> options,
    TenantBinding binding,
    TenantFrameworkWrites writes)
    : OpenIddictEntityFrameworkCoreAuthorizationStore<TenantGrant, TenantApplication, TenantToken, Guid>(cache, context, options)
{
    public override ValueTask<TenantGrant> InstantiateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var tenantId = binding.TenantId ?? throw new InvalidOperationException("Authorization requires a tenant route.");
        return ValueTask.FromResult(new TenantGrant { TenantId = tenantId });
    }

    public override ValueTask CreateAsync(TenantGrant authorization, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(authorization.Subject, out var userId))
        {
            throw new InvalidOperationException("The authorization subject must be a tenant member identifier.");
        }

        authorization.UserId = userId;
        return writes.CreateUserBoundAsync(authorization.TenantId, userId,
            () => base.CreateAsync(authorization, cancellationToken), cancellationToken);
    }
}

public sealed class TenantTokenStore(
    IMemoryCache cache,
    IOpenIddictEntityFrameworkCoreContext context,
    IOptionsMonitor<OpenIddictEntityFrameworkCoreOptions> options,
    TenantBinding binding,
    TenantFrameworkWrites writes,
    TenantSessionBinding sessionBinding)
    : OpenIddictEntityFrameworkCoreTokenStore<TenantToken, TenantApplication, TenantGrant, Guid>(cache, context, options)
{
    public override ValueTask<TenantToken> InstantiateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var tenantId = binding.TenantId ?? throw new InvalidOperationException("Token storage requires a tenant route.");
        return ValueTask.FromResult(new TenantToken { TenantId = tenantId });
    }

    public override ValueTask CreateAsync(TenantToken token, CancellationToken cancellationToken)
    {
        if (sessionBinding.Session is { } session && session.TenantId == token.TenantId && token.Subject == session.UserId.ToString())
        {
            token.SessionId = session.SessionId;
            token.CredentialVersion = session.CredentialVersion;

            return writes.CreateUserBoundAsync(token.TenantId, session.UserId,
                () => base.CreateAsync(token, cancellationToken), cancellationToken);
        }

        if (token.Type == TokenTypeIdentifiers.RefreshToken || Guid.TryParse(token.Subject, out _))
        {
            throw new InvalidOperationException("User-bound token storage requires a current tenant session.");
        }

        return base.CreateAsync(token, cancellationToken);
    }
}

public sealed class TenantSessionBinding
{
    public SharedSession? Session { get; private set; }

    public void Bind(SharedSession session) => Session = session;
}

public sealed class TenantFrameworkWrites(IServiceProvider services, TenantSessionBinding sessionBinding)
{
    public async ValueTask CreateUserBoundAsync(Guid tenantId, Guid userId, Func<ValueTask> create,
        CancellationToken cancellationToken)
    {
        var database = services.GetRequiredService<TenantDbContext>();
        var version = sessionBinding.Session?.CredentialVersion;
        await using var transaction = database.Database.CurrentTransaction is null
            ? await database.Database.BeginTransactionAsync(cancellationToken) : null;
        var allowed = await database.Users.Where(user => user.TenantId == tenantId && user.UserId == userId &&
            user.Status == UserStatus.Active && user.AccountKind == AccountKind.Human &&
            (version == null || version == user.CredentialVersion))
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.CredentialVersion, user => user.CredentialVersion), cancellationToken);
        if (allowed != 1)
        {
            throw new InvalidOperationException("User-bound authorization writes require a current tenant member.");
        }

        await create();
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
    }
}
