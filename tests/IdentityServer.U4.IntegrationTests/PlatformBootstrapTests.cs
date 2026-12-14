using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using IdentityServer.U1.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.U4.IntegrationTests;

public sealed class PlatformBootstrapTests
{
    [Fact]
    public async Task BootstrapRejectsUnverifiedOrConflictingMembersWithoutPartialWrites()
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync();
        await using var database = issuer.TenantDatabase();
        var verified = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        foreach (var id in verified)
        {
            var email = $"employee-{id:N}@example.test";
            database.Users.Add(new(issuer.TenantId, id, email, email.ToUpperInvariant(), UserStatus.Active, AccountKind.Human, null));
            database.Invitations.Add(new(issuer.TenantId, Guid.NewGuid(), email, id, DateTimeOffset.UtcNow, "fixture-proof")
            {
                RedeemedUserId = id,
                Status = InvitationStatus.Redeemed,
            });
        }

        await database.SaveChangesAsync();
        var binding = new TenantBinding();
        binding.Bind(issuer.TenantId, database.Database.GetConnectionString()!);
        var bootstrap = new InitialPlatformAdministrators(database, binding);
        var unverified = await database.Users.Where(user => user.Email == issuer.Email).Select(user => user.UserId).SingleAsync();
        Assert.False(await bootstrap.BindAsync(issuer.TenantId, [verified[0], verified[1], unverified], default));
        Assert.False(await bootstrap.GrantAdditionalAsync(issuer.TenantId, verified[3], default));
        Assert.False(await database.AdminRoleGrants.AnyAsync(grant => grant.Role == AdminRoleGrant.PlatformSuperAdmin));
        Assert.True(await bootstrap.BindAsync(issuer.TenantId, verified[..3], default));
        Assert.False(await bootstrap.BindAsync(issuer.TenantId, verified[1..], default));
        Assert.True(await bootstrap.GrantAdditionalAsync(issuer.TenantId, verified[3], default));
        Assert.True(await bootstrap.BindAsync(issuer.TenantId, verified[..3], default));
        Assert.Equal(4, await database.AdminRoleGrants.CountAsync(grant => grant.Role == AdminRoleGrant.PlatformSuperAdmin));
    }
}
