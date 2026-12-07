using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace IdentityServer.Application.Identity;

public enum AccountMessageKind { Invitation, PasswordReset, ConfirmOldEmail, ConfirmNewEmail }
public enum AccountDeliveryStatus { Accepted, Rejected, Unavailable }

public sealed record AccountActionProof(Guid TenantId, Guid UserId, Guid OperationId, string Proof);
public sealed record AccountMessage(Guid DeliveryId, AccountMessageKind Kind, string Recipient,
    AccountActionProof Action, DateTimeOffset ExpiresAt);

public interface IAccountMessageSender
{
    Task<AccountDeliveryStatus> DeliverAsync(AccountMessage message, CancellationToken cancellationToken);
}

public sealed class AccountProofProtection(IDataProtectionProvider protection, TimeProvider clock)
{
    public string NewProof() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public string Verifier(string purpose, string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{purpose}\n{value}")));

    public bool Verify(string purpose, string? value, string verifier) =>
        value is { Length: > 0 and <= 256 } && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Verifier(purpose, value)), Encoding.ASCII.GetBytes(verifier));

    public string Seal<T>(Guid tenantId, string purpose, T value, DateTimeOffset expiresAt) =>
        Protector(tenantId, purpose).Protect(JsonSerializer.Serialize(new ExpiringValue<T>(value, expiresAt)));

    public T? Open<T>(Guid tenantId, string purpose, string? protectedValue) where T : class
    {
        if (protectedValue is not { Length: > 0 and <= 8192 })
        {
            return null;
        }

        try
        {
            var item = JsonSerializer.Deserialize<ExpiringValue<T>>(Protector(tenantId, purpose).Unprotect(protectedValue));
            return item?.ExpiresAt > clock.GetUtcNow() ? item.Value : null;
        }
        catch (Exception error) when (error is CryptographicException or JsonException)
        {
            return null;
        }
    }

    public static Guid StableIdentity(Guid operationId, string purpose) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"identity-account:{operationId:N}:{purpose}")).AsSpan(0, 16));

    private IDataProtector Protector(Guid tenantId, string purpose) =>
        protection.CreateProtector("IdentityServer.AccountActions.v1", tenantId.ToString("N"), purpose);

    private sealed record ExpiringValue<T>(T Value, DateTimeOffset ExpiresAt);
}
