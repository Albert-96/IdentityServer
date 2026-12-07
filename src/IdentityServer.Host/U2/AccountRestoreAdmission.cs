using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using Microsoft.Extensions.Options;

namespace IdentityServer.Host.U2;

internal sealed class AccountRestoreAdmission(IOptionsMonitor<AccountModuleOptions> options, AccountRestore restore)
    : ITenantAdmissionGate
{
    public async Task<bool> CanAdmitAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var settings = options.CurrentValue;
        if (!settings.RestoredEnvironment)
        {
            return true;
        }

        if (!settings.RecoverabilityStorageReady ||
            !settings.RestoredTenants.TryGetValue(tenantId.ToString("D"), out var recovery) ||
            recovery.BackupCheckpoint is not { Length: > 0 } checkpoint)
        {
            AccountDiagnostics.Dependency("restore", "denied");
            return false;
        }

        var authoritative = await restore.InspectAsync(tenantId, checkpoint, recovery.ProtectedCheckpoint,
            recovery.AuthoritativeEvidence, cancellationToken);
        var admitted = authoritative is not null && restore.IsAdmitted(authoritative.Checkpoint, recovery.AdmissionMarker);
        AccountDiagnostics.Dependency("restore", admitted ? "allowed" : "denied");
        return admitted;
    }

    public Task<IReadOnlyList<InterruptedErasure>> ReadInterruptedAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var settings = options.CurrentValue;
        if (!settings.RestoredEnvironment || !settings.PrivacyStorageReady ||
            !settings.RestoredTenants.TryGetValue(tenantId.ToString("D"), out var recovery) ||
            recovery.BackupCheckpoint is not { Length: > 0 } checkpoint)
        {
            return Task.FromResult<IReadOnlyList<InterruptedErasure>>([]);
        }

        return restore.InspectInterruptedAsync(tenantId, checkpoint, recovery.ProtectedCheckpoint,
            recovery.AuthoritativeEvidence, recovery.AdmissionMarker, cancellationToken);
    }
}
