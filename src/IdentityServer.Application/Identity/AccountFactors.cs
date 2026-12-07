using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public sealed record TotpEnrollment(string Secret, string Challenge);

public sealed class AccountFactors(IAccountAuthenticationStore store, ITenantAccounts accounts,
    ISharedAuthorizationState state, AccountProofProtection proofs, AccountSessions sessions,
    AccountPolicies policies, TimeProvider clock)
{
    internal const string TotpPurpose = "totp-secret";
    private const string EnrollmentPurpose = "totp-enrollment";
    private const string RecoveryCodePurpose = "recovery-code";

    public async Task<TotpEnrollment?> BeginTotpEnrollmentAsync(SharedSession session, CancellationToken cancellationToken)
    {
        if (!await sessions.IsSensitiveAccessAsync(session, cancellationToken))
        {
            return null;
        }

        var secret = RandomNumberGenerator.GetBytes(20);
        var expiresAt = clock.GetUtcNow().AddMinutes(5);
        var ticket = new Enrollment(Guid.NewGuid(), session.UserId, session.SessionId, session.CredentialVersion,
            Convert.ToHexString(secret), expiresAt);
        return new(Base32(secret), proofs.Seal(session.TenantId, EnrollmentPurpose, ticket, expiresAt));
    }

    public async Task<Guid?> ConfirmTotpEnrollmentAsync(SharedSession session, string? challenge, string? code,
        CancellationToken cancellationToken)
    {
        var ticket = proofs.Open<Enrollment>(session.TenantId, EnrollmentPurpose, challenge);
        if (ticket is null || ticket.UserId != session.UserId || ticket.SessionId != session.SessionId ||
            ticket.Version != session.CredentialVersion || !await sessions.IsSensitiveAccessAsync(session, cancellationToken) ||
            AcceptedTotpStep(Convert.FromHexString(ticket.Secret), code, clock.GetUtcNow(), null) is not { } step ||
            !await ConsumeOnceAsync(session.TenantId, ticket.Id, EnrollmentPurpose, ticket.ExpiresAt))
        {
            return null;
        }

        var factor = new Authenticator(session.TenantId, ticket.Id, session.UserId, AuthenticatorMethod.Totp,
            proofs.Seal(session.TenantId, TotpPurpose, new TotpSecret(ticket.Secret), DateTimeOffset.MaxValue))
        {
            Status = AuthenticatorStatus.Enrolled,
            LastAcceptedStep = step,
        };
        return await store.TryAddFactorAsync(new(session.TenantId, session.UserId), session.CredentialVersion, factor, cancellationToken)
            ? factor.AuthenticatorId : null;
    }

    public async Task<bool> VerifyCodeAsync(TenantAccountId owner, long credentialVersion, AuthenticatorMethod method,
        string? code, CancellationToken cancellationToken)
    {
        if (method is not (AuthenticatorMethod.Totp or AuthenticatorMethod.RecoveryCode) ||
            await accounts.FindByIdAsync(owner.TenantId, owner.UserId, cancellationToken) is not
                { Status: UserStatus.Active, AccountKind: AccountKind.Human } member ||
            member.TenantId != owner.TenantId || member.UserId != owner.UserId || member.CredentialVersion != credentialVersion)
        {
            return false;
        }

        foreach (var factor in await store.ReadFactorsAsync(owner, cancellationToken))
        {
            if (factor.Method == method && factor.TenantId == owner.TenantId && factor.UserId == owner.UserId &&
                await VerifyFactorAsync(factor, code, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    public async Task<IReadOnlyList<string>?> ReplaceRecoveryCodesAsync(SharedSession session, CancellationToken cancellationToken)
    {
        if (!await sessions.IsSensitiveAccessAsync(session, cancellationToken))
        {
            return null;
        }

        var codes = Enumerable.Range(0, 8).Select(_ => Convert.ToHexString(RandomNumberGenerator.GetBytes(16))).ToArray();
        var factors = codes.Select(code => new Authenticator(session.TenantId, Guid.NewGuid(), session.UserId,
            AuthenticatorMethod.RecoveryCode, proofs.Verifier(RecoveryCodePurpose, code)) { Status = AuthenticatorStatus.Enrolled })
            .ToArray();
        return await store.TryReplaceRecoveryCodesAsync(new(session.TenantId, session.UserId), session.CredentialVersion,
            factors, cancellationToken) ? codes : null;
    }

    public async Task<bool> RemoveAsync(SharedSession session, Guid factorId, CancellationToken cancellationToken) =>
        await sessions.IsSensitiveAccessAsync(session, cancellationToken) &&
        await store.TryRemoveFactorAsync(new(session.TenantId, session.UserId), session.CredentialVersion, factorId,
            policies.RequiredAssurance(session.TenantId, null) == AuthenticationAssurance.MultiFactor, cancellationToken);

    public async Task<bool> ConsumeOnceAsync(Guid tenantId, Guid challengeId, string purpose, DateTimeOffset expiresAt)
    {
        var ttl = expiresAt - clock.GetUtcNow();
        return ttl > TimeSpan.Zero &&
            await state.AllowAttemptAsync($"account-proof-{purpose}", tenantId, challengeId.ToString("N"), 1, ttl);
    }

    public static long? AcceptedTotpStep(byte[] secret, string? code, DateTimeOffset now, long? lastAccepted)
    {
        if (code is not { Length: 6 } || !code.All(char.IsAsciiDigit))
        {
            return null;
        }

        var current = now.ToUnixTimeSeconds() / 30;
        var candidate = Encoding.ASCII.GetBytes(code);
        for (var step = current - 1; step <= current + 1; step++)
        {
            if (step >= 0 && (lastAccepted is null || step > lastAccepted) &&
                CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(TotpCode(secret, step)), candidate))
            {
                return step;
            }
        }

        return null;
    }

    private async Task<bool> VerifyFactorAsync(Authenticator factor, string? code, CancellationToken cancellationToken)
    {
        if (factor.Method == AuthenticatorMethod.RecoveryCode)
        {
            return proofs.Verify(RecoveryCodePurpose, code, factor.ProtectedMaterial) &&
                await store.TryConsumeCodeAsync(factor, cancellationToken);
        }

        var secret = proofs.Open<TotpSecret>(factor.TenantId, TotpPurpose, factor.ProtectedMaterial);
        return secret is not null &&
            AcceptedTotpStep(Convert.FromHexString(secret.Hex), code, clock.GetUtcNow(), factor.LastAcceptedStep) is { } step &&
            await store.TryAdvanceFactorAsync(factor, step, null, cancellationToken);
    }

    private static string TotpCode(byte[] secret, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        Span<byte> digest = stackalloc byte[20];
        HMACSHA1.HashData(secret, counter, digest);
        var offset = digest[^1] & 15;
        var number = (BinaryPrimitives.ReadInt32BigEndian(digest[offset..]) & int.MaxValue) % 1_000_000;
        return number.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Base32(byte[] data)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var result = new StringBuilder((data.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;
        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                result.Append(alphabet[(buffer >> bits) & 31]);
            }
        }

        return result.ToString();
    }

    private sealed record TotpSecret(string Hex);
    private sealed record Enrollment(Guid Id, Guid UserId, Guid SessionId, long Version, string Secret, DateTimeOffset ExpiresAt);
}
