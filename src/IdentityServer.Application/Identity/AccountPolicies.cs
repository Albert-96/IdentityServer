using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.Application.Identity;

public sealed record AccountPolicy(int MinimumPasswordLength, int MaximumFailures, TimeSpan LockoutDuration,
    AuthenticationAssurance Assurance, TimeSpan IdleWindow, TimeSpan AbsoluteWindow, TimeSpan SensitiveFreshness)
{
    public static AccountPolicy Default { get; } = new(15, 5, TimeSpan.FromMinutes(15), AuthenticationAssurance.Primary,
        TimeSpan.FromMinutes(20), TimeSpan.FromHours(1), TimeSpan.FromMinutes(5));
}

public sealed class AccountPolicies(AccountPolicy defaults, IReadOnlyDictionary<Guid, AccountPolicy> tenants,
    IReadOnlyDictionary<(Guid TenantId, Guid ApplicationId), AuthenticationAssurance> clients,
    IReadOnlySet<string> blockedPasswordDigests)
{
    public AccountPolicy Resolve(Guid tenantId) => tenants.GetValueOrDefault(tenantId, defaults);

    public AuthenticationAssurance RequiredAssurance(Guid tenantId, Guid? applicationId) =>
        applicationId is { } id && clients.TryGetValue((tenantId, id), out var assurance) && assurance > Resolve(tenantId).Assurance
            ? assurance : Resolve(tenantId).Assurance;

    public bool AllowsPassword(Guid tenantId, string? password)
    {
        if (password is not { Length: > 0 and <= 1024 } ||
            password.EnumerateRunes().Count() < Resolve(tenantId).MinimumPasswordLength)
        {
            return false;
        }

        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
        return blockedPasswordDigests.Count > 0 && !blockedPasswordDigests.Contains(digest);
    }

    public static string? NormalizeEmail(string? email)
    {
        if (email?.Trim() is not { Length: > 0 and <= 254 } candidate ||
            !MailAddress.TryCreate(candidate, out var mailbox) || !string.Equals(mailbox.Address, candidate, StringComparison.Ordinal))
        {
            return null;
        }

        return candidate;
    }
}
