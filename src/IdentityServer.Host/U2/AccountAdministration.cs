using System.Text.Json;
using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Host.U1;
using Microsoft.Extensions.Options;

namespace IdentityServer.Host.U2;

internal sealed class AccountAdministration(AccountActivation activation, AccountRecovery recovery, AccountPrivacy privacy,
    IAccountActivationStore providers, IAccountUserStore users,
    IPrivacyStore privacyStore, ITenantAccounts accounts, AccountSessions sessions,
    AccountAudit audit, IAccountProviderApproval approval, IOptions<AccountModuleOptions> options) : IAccountAdministration
{
    public async Task<AccountManagementResult> ManageUserAsync(SharedSession administrator, AccountUserRequest command,
        CancellationToken cancellationToken)
    {
        if (!options.Value.CredentialWritesReady || !await AllowedAsync(administrator, cancellationToken))
        {
            return new(AccountManagementStatus.Denied);
        }

        if (command.RequestId == Guid.Empty || !Enum.IsDefined(command.Command) ||
            command.Command != AccountUserCommand.Create && command.UserId == Guid.Empty)
        {
            return new(AccountManagementStatus.InvalidFields);
        }

        if (command.Command == AccountUserCommand.Create)
        {
            var invitation = await CreateInvitationAsync(administrator, command.RequestId, command.Email, cancellationToken);
            return new(invitation.Status switch
            {
                ActivationStatus.Complete => AccountManagementStatus.Completed,
                ActivationStatus.InvalidFields => AccountManagementStatus.InvalidFields,
                ActivationStatus.InvalidOrExpired => AccountManagementStatus.VersionConflict,
                _ => AccountManagementStatus.Unavailable,
            }, invitation.Delivery, invitation.AuditRecoveryId);
        }

        var owner = new TenantAccountId(administrator.TenantId, command.UserId);
        var member = await accounts.FindByIdAsync(owner.TenantId, owner.UserId, cancellationToken);
        if (member is null || member.TenantId != owner.TenantId || member.AccountKind != AccountKind.Human)
        {
            return new(AccountManagementStatus.NotFound);
        }

        if (command.ExpectedVersion is { } expected && expected != member.CredentialVersion)
        {
            return new(AccountManagementStatus.VersionConflict);
        }

        var result = command.Command switch
        {
            AccountUserCommand.UpdateProfile => await BeginEmailChangeAsync(member, command, cancellationToken),
            AccountUserCommand.Delete => await ApplyVerifiedErasureAsync(new(owner, command.RequestId), cancellationToken),
            _ => new AccountManagementResult(await users.ChangeStateAsync(owner, member.CredentialVersion, command.Command, cancellationToken)
                ? AccountManagementStatus.Completed : AccountManagementStatus.VersionConflict),
        };
        if (result.Status is not (AccountManagementStatus.Completed or AccountManagementStatus.Pending))
        {
            return result;
        }

        var action = command.Command == AccountUserCommand.Delete ? AuditAction.Delete : AuditAction.Update;
        var recoveryId = await SubmitAuditAsync(administrator, command.RequestId, action, AuditObjectType.Account,
            owner.UserId, cancellationToken);
        return result with { AuditRecoveryId = recoveryId };
    }

    public async Task<InvitationResult> InviteAsync(SharedSession administrator, Guid requestId, string? email,
        CancellationToken cancellationToken) =>
        options.Value.CredentialWritesReady && await AllowedAsync(administrator, cancellationToken)
            ? await CreateInvitationAsync(administrator, requestId, email, cancellationToken)
            : new(ActivationStatus.Unavailable, null);

    public async Task<ProviderConfigurationResult> ConfigureProviderAsync(SharedSession administrator, TenantIdentityProvider provider,
        long? expectedRevision, CancellationToken cancellationToken)
    {
        if (!options.Value.CredentialWritesReady || administrator.TenantId != provider.TenantId ||
            !await AllowedAsync(administrator, cancellationToken))
        {
            return new(AccountManagementStatus.Denied);
        }

        if (!approval.Permits(provider))
        {
            return new(AccountManagementStatus.InvalidFields);
        }

        if (!await providers.TrySaveProviderAsync(provider, expectedRevision, cancellationToken))
        {
            return new(AccountManagementStatus.VersionConflict);
        }

        var action = expectedRevision is null ? AuditAction.Create : AuditAction.Update;
        var operation = AccountProofProtection.StableIdentity(provider.ProviderId, $"provider-revision:{provider.Revision}");
        var recoveryId = await SubmitAuditAsync(administrator, operation, action, AuditObjectType.IdentityProvider, provider.ProviderId, cancellationToken);
        return new(AccountManagementStatus.Completed, provider.ProviderId, provider.Revision, recoveryId);
    }

    private async Task<bool> AllowedAsync(SharedSession administrator, CancellationToken cancellationToken) =>
        await sessions.IsSensitiveAccessAsync(administrator, cancellationToken) &&
        await accounts.HasAccountAdministrationPermissionAsync(administrator.TenantId, administrator.UserId, cancellationToken);

    private async Task<AccountManagementResult> BeginEmailChangeAsync(TenantUser member, AccountUserRequest input,
        CancellationToken cancellationToken)
    {
        var delivery = await recovery.StartEmailChangeForAccountAsync(member, input.Email, cancellationToken, input.RequestId);
        return new(delivery switch
        {
            AccountDeliveryStatus.Accepted => AccountManagementStatus.Pending,
            AccountDeliveryStatus.Rejected => AccountManagementStatus.InvalidFields,
            _ => AccountManagementStatus.Unavailable,
        }, delivery);
    }

    private async Task<AccountManagementResult> ApplyVerifiedErasureAsync(PrivacyOwner owner, CancellationToken cancellationToken)
    {
        var verified = await privacyStore.ReadRequestAsync(owner, cancellationToken);
        if (verified is not { Operation: PrivacyOperation.Erase, VerifiedAt: not null, PolicyRevision: not null } ||
            verified.Status is PrivacyRequestStatus.Received or PrivacyRequestStatus.Declined)
        {
            return new(AccountManagementStatus.Denied);
        }

        var state = await privacy.ProcessAsync(owner, cancellationToken);
        return new(state switch
        {
            PrivacyWorkState.Complete => AccountManagementStatus.Completed,
            PrivacyWorkState.Pending => AccountManagementStatus.Pending,
            _ => AccountManagementStatus.Unavailable,
        });
    }

    private async Task<InvitationResult> CreateInvitationAsync(SharedSession administrator, Guid requestId, string? email,
        CancellationToken cancellationToken)
    {
        var invitation = await activation.CreateInvitationAsync(administrator.TenantId, requestId, email, cancellationToken);
        return invitation.Status == ActivationStatus.Complete ? invitation with
        {
            AuditRecoveryId = await SubmitAuditAsync(administrator, requestId, AuditAction.Create, AuditObjectType.Invitation,
                requestId, cancellationToken),
        } : invitation;
    }

    private async Task<Guid?> SubmitAuditAsync(SharedSession administrator, Guid operation, AuditAction action,
        AuditObjectType type, Guid objectId, CancellationToken cancellationToken)
    {
        var context = new AccountAuditContext(administrator.TenantId, administrator.UserId, operation, BrowserResponses.TraceId());
        const AuditEventType eventType = AuditEventType.AccountAdministration;
        return await audit.MutationAsync(context, eventType, action, type, objectId, AuditOutcome.Succeeded, cancellationToken)
            == AuditSubmission.Accepted ? null : AccountAudit.MutationIdentity(context, eventType, action, type);
    }
}

internal sealed class AccountProviderApproval(IOptions<AccountModuleOptions> options) : IAccountProviderApproval
{
    public bool Permits(TenantIdentityProvider provider)
    {
        if (provider.ProviderId == Guid.Empty || provider.ClientId is not { Length: > 0 and <= 256 } ||
            provider.ClaimMapping is not { Length: > 0 and <= 512 } || !OidcAccountProvider.TryHttps(provider.Authority, out var authority) ||
            options.Value.Provider(provider.TenantId, provider.ProviderId) is not { } configuration || configuration.Issuer != provider.Authority ||
            !configuration.Destinations.Contains(authority.AbsoluteUri.TrimEnd('/') + "/.well-known/openid-configuration", StringComparer.Ordinal))
        {
            return false;
        }

        try
        {
            using var claims = JsonDocument.Parse(provider.ClaimMapping);
            return ClaimsAreValid(claims.RootElement, "email") && ClaimsAreValid(claims.RootElement, "verified");
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool ClaimsAreValid(JsonElement root, string property) => root.ValueKind == JsonValueKind.Object &&
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String &&
        value.GetString() is { Length: > 0 and <= 80 };
}
