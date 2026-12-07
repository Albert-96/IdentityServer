using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace IdentityServer.Application.Identity;

public sealed record PasskeyOptions(string Json, string State);
public sealed record PasskeyChallenge(string Options, string Challenge);
public sealed record AcceptedPasskey(TenantUser User, UserPasskeyInfo Credential);

public interface IAccountPasskeyCeremony
{
    Task<PasskeyOptions> BeginRegistrationAsync(TenantUser user);
    Task<PasskeyOptions> BeginSignInAsync();
    Task<UserPasskeyInfo?> VerifyRegistrationAsync(TenantUser user, string state, string credentialJson);
    Task<AcceptedPasskey?> VerifySignInAsync(string state, string credentialJson);
}

public sealed class AccountPasskeys(IAccountPasskeyCeremony ceremony, IAccountAuthenticationStore store,
    ITenantAccounts accounts, AccountFactors factors, AccountSessions sessions, AccountProofProtection proofs,
    TimeProvider clock)
{
    public const string MaterialPurpose = "passkey-material";
    private const string RegistrationPurpose = "passkey-registration";
    private const string AssertionPurpose = "passkey-assertion";

    public async Task<PasskeyChallenge?> BeginRegistrationAsync(SharedSession session, CancellationToken cancellationToken)
    {
        if (!await sessions.IsSensitiveAccessAsync(session, cancellationToken) ||
            await accounts.FindByIdAsync(session.TenantId, session.UserId, cancellationToken) is not { } user)
        {
            return null;
        }

        var options = await ceremony.BeginRegistrationAsync(user);
        return ProtectOptions(session.TenantId, session.SessionId, session.UserId, session.CredentialVersion,
            RegistrationPurpose, options);
    }

    public async Task<Guid?> RegisterAsync(SharedSession session, string? challenge, string? credentialJson,
        CancellationToken cancellationToken)
    {
        var ticket = proofs.Open<Ticket>(session.TenantId, RegistrationPurpose, challenge);
        if (ticket is null || ticket.BrowserId != session.SessionId || ticket.SubjectId != session.UserId ||
            ticket.Version != session.CredentialVersion || !ValidJsonSize(credentialJson) ||
            !await sessions.IsSensitiveAccessAsync(session, cancellationToken) ||
            await accounts.FindByIdAsync(session.TenantId, session.UserId, cancellationToken) is not { } member ||
            await ceremony.VerifyRegistrationAsync(member, ticket.State, credentialJson!) is not
                { IsUserVerified: true, CredentialId.Length: > 0 and <= 1023 } credential ||
            !await factors.ConsumeOnceAsync(session.TenantId, ticket.Id, RegistrationPurpose, ticket.ExpiresAt))
        {
            return null;
        }

        var record = new Authenticator(session.TenantId, ticket.Id, session.UserId, AuthenticatorMethod.Passkey,
            ProtectMaterial(proofs, session.TenantId, credential))
        {
            Status = AuthenticatorStatus.Enrolled, CredentialId = credential.CredentialId,
            PublicKey = credential.PublicKey, LastAcceptedStep = credential.SignCount,
        };
        return await store.TryAddFactorAsync(new(session.TenantId, session.UserId), session.CredentialVersion,
            record, cancellationToken) ? record.AuthenticatorId : null;
    }

    public async Task<PasskeyChallenge> BeginSignInAsync(Guid tenantId, Guid browserFlowId)
    {
        var options = await ceremony.BeginSignInAsync();
        return ProtectOptions(tenantId, browserFlowId, null, null, AssertionPurpose, options);
    }

    public async Task<TenantUser?> AuthenticateAsync(Guid tenantId, Guid browserFlowId, string? challenge, string? credentialJson,
        CancellationToken cancellationToken)
    {
        var ticket = proofs.Open<Ticket>(tenantId, AssertionPurpose, challenge);
        if (ticket is null || ticket.BrowserId != browserFlowId || !ValidJsonSize(credentialJson) ||
            await ceremony.VerifySignInAsync(ticket.State, credentialJson!) is not
                { User: { Status: UserStatus.Active, AccountKind: AccountKind.Human },
                  Credential: { IsUserVerified: true, CredentialId.Length: > 0 and <= 1023 } } accepted ||
            accepted.User.TenantId != tenantId ||
            await store.ReadPasskeyAsync(tenantId, accepted.Credential.CredentialId, cancellationToken) is not { } authenticator ||
            authenticator.UserId != accepted.User.UserId || authenticator.PublicKey is null ||
            !authenticator.PublicKey.AsSpan().SequenceEqual(accepted.Credential.PublicKey) ||
            !await factors.ConsumeOnceAsync(tenantId, ticket.Id, AssertionPurpose, ticket.ExpiresAt))
        {
            return null;
        }

        var updated = ProtectMaterial(proofs, tenantId, accepted.Credential);
        return await store.TryAdvanceFactorAsync(authenticator, accepted.Credential.SignCount, updated, cancellationToken)
            ? accepted.User : null;
    }

    public static string ProtectMaterial(AccountProofProtection protection, Guid tenantId, UserPasskeyInfo credential) =>
        protection.Seal(tenantId, MaterialPurpose, credential, DateTimeOffset.MaxValue);

    private PasskeyChallenge ProtectOptions(Guid tenantId, Guid browserId, Guid? subjectId, long? version,
        string purpose, PasskeyOptions options)
    {
        var expiresAt = clock.GetUtcNow().AddMinutes(5);
        var ticket = new Ticket(Guid.NewGuid(), browserId, subjectId, version, options.State, expiresAt);
        return new(options.Json, proofs.Seal(tenantId, purpose, ticket, expiresAt));
    }

    private static bool ValidJsonSize(string? value) => value is { Length: > 0 and <= 32768 };
    private sealed record Ticket(Guid Id, Guid BrowserId, Guid? SubjectId, long? Version, string State, DateTimeOffset ExpiresAt);
}
