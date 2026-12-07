using System.Security.Cryptography;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class IdentityCredentialVerifier(IPasswordHasher<TenantUser> hasher) : ICredentialVerifier
{
    private static readonly TenantUser DummyUser = new(
        Guid.Empty, Guid.Empty, "", "", UserStatus.Disabled, AccountKind.Human, "");
    private static readonly string DummyVerifier = new PasswordHasher<TenantUser>()
        .HashPassword(DummyUser, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

    public bool Verify(TenantUser? user, string credential)
    {
        var candidate = user ?? DummyUser;
        var reference = user?.CredentialReference ?? DummyVerifier;
        try
        {
            var result = hasher.VerifyHashedPassword(candidate, reference, credential);
            return user?.CredentialReference is not null && result != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            _ = hasher.VerifyHashedPassword(DummyUser, DummyVerifier, credential);
            return false;
        }
    }
}
