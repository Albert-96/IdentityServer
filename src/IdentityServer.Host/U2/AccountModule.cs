using IdentityServer.Application.Audit;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace IdentityServer.Host.U2;

internal static class AccountModule
{
    public static IServiceCollection AddAccountModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AccountModuleOptions>().Bind(configuration.GetSection(AccountModuleOptions.Section))
            .Configure<IWebHostEnvironment>((options, environment) =>
                options.PublicUiRoot = U1.IssuerUiController.ResolveContentRoot(configuration, environment));
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AccountModuleOptions>>().Value;
            return new AccountPolicies(AccountPolicy.Default,
                AccountModuleOptions.TenantKeys(options.TenantPolicies),
                AccountModuleOptions.TenantKeys(options.ClientAssurance).SelectMany(entry =>
                    AccountModuleOptions.TenantKeys(entry.Value).Select(client =>
                        new KeyValuePair<(Guid, Guid), AuthenticationAssurance>((entry.Key, client.Key), client.Value)))
                    .ToDictionary(), options.BreachedPasswordDigests.ToHashSet(StringComparer.OrdinalIgnoreCase));
        });
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AccountModuleOptions>>().Value;
            var active = options.PrivacyStorageReady ? AccountModuleOptions.TenantKeys(options.ActivePrivacyPolicies) : [];
            var policies = options.PrivacyStorageReady ? AccountModuleOptions.TenantKeys(options.ApprovedPrivacyPolicies) : [];
            var approved = new Dictionary<(Guid, string), PrivacyPolicy>();
            foreach (var (tenant, tenantPolicies) in policies)
            {
                foreach (var (revision, settings) in tenantPolicies)
                {
                    if (settings.Resolve(revision) is { } policy)
                    {
                        approved.Add((tenant, revision), policy);
                    }
                }
            }
            return new PrivacyPolicies(approved, active);
        });
        services.AddScoped<AccountActivation>();
        services.AddScoped<IAccountAdministration, AccountAdministration>();
        services.AddSingleton<IAccountProviderApproval, AccountProviderApproval>();
        services.AddScoped<AccountFederation>();
        services.AddScoped<AccountRecovery>();
        services.AddScoped<AccountFactors>();
        services.AddScoped<AccountPasskeys>();
        services.AddScoped<AccountSessions>();
        services.AddScoped<AccountBrowserSignIn>();
        services.AddScoped<AccountConsentService>();
        services.AddScoped<AccountPrivacy>();
        services.AddScoped<AccountAudit>();
        services.AddScoped<AccountRestore>();
        services.AddScoped<AccountRestoreAdmission>();
        services.AddScoped<ITenantAdmissionGate>(provider => provider.GetRequiredService<AccountRestoreAdmission>());
        services.AddHostedService<AccountMaintenanceWorker>();
        services.AddSingleton<AccountProofProtection>();
        services.AddSingleton<IPrivateAccountStorage>(provider => new ProtectedAccountFiles(
            provider.GetRequiredService<IOptions<AccountModuleOptions>>().Value.PrivateArtifactRoot ?? "",
            provider.GetRequiredService<IDataProtectionProvider>(), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton(provider => new ProtectedErasureLedger(
            provider.GetRequiredService<IOptions<AccountModuleOptions>>().Value.ErasureLedgerRoot ?? "",
            provider.GetRequiredService<IDataProtectionProvider>()));
        services.AddSingleton<IErasureReplayStore>(provider => provider.GetRequiredService<ProtectedErasureLedger>());
        services.AddHttpClient<AccountMessageDelivery>(client => client.Timeout = TimeSpan.FromSeconds(5))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<IAccountMessageSender>(provider => provider.GetRequiredService<AccountMessageDelivery>());
        services.AddScoped<IAccountFederationProvider, OidcAccountProvider>();
        services.AddScoped<IAccountPasskeyCeremony, AspNetPasskeyCeremony>();
        services.AddIdentityCore<TenantUser>().AddUserStore<PasskeyReadStore>();
        services.AddScoped<IPasskeyHandler<TenantUser>, PasskeyHandler<TenantUser>>();
        services.AddOptions<IdentityPasskeyOptions>().Configure<U1.IssuerSettings>((options, issuer) =>
        {
            options.ServerDomain = new Uri(issuer.Issuer).Host;
            options.UserVerificationRequirement = "required";
        });
        return services;
    }
}

internal sealed class AccountModuleOptions
{
    public const string Section = "IdentityServer:Accounts";

    public bool EnableCredentialWrites { get; set; }
    public bool CredentialVersionReadersReady { get; set; }
    public string? EnablePrivacyOperations { get; set; }
    public bool RestoredEnvironment { get; set; }
    public string? PrivateArtifactRoot { get; set; }
    public string? ErasureLedgerRoot { get; set; }
    public string? MessageEndpoint { get; set; }
    public string? MessageAccessToken { get; set; }
    public string[] BreachedPasswordDigests { get; set; } = [];
    public Dictionary<string, AccountPolicy> TenantPolicies { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Dictionary<string, AuthenticationAssurance>> ClientAssurance { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> ActivePrivacyPolicies { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Dictionary<string, PrivacyPolicySettings>> ApprovedPrivacyPolicies { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Dictionary<string, ApprovedProvider>> ApprovedProviders { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, RestoreTenantAdmission> RestoredTenants { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    internal string? PublicUiRoot { get; set; }

    public bool CredentialWritesReady => EnableCredentialWrites && CredentialVersionReadersReady &&
        BreachedPasswordDigests.Length > 0 && BreachedPasswordDigests.All(value => value.Length == 64 && value.All(char.IsAsciiHexDigit));

    public bool RecoverabilityStorageReady => IsPrivateRoot(ErasureLedgerRoot);

    public bool PrivacyEnabled => bool.TryParse(EnablePrivacyOperations, out var enabled) && enabled;

    public bool PrivacyStorageReady => PrivacyEnabled && IsPrivateRoot(PrivateArtifactRoot) &&
        RecoverabilityStorageReady &&
        !RootsOverlap(Path.GetFullPath(PrivateArtifactRoot!), Path.GetFullPath(ErasureLedgerRoot!));

    public ApprovedProvider? Provider(Guid tenantId, Guid providerId) =>
        ApprovedProviders.TryGetValue(tenantId.ToString("D"), out var providers)
            ? providers.GetValueOrDefault(providerId.ToString("D")) : null;

    internal static Dictionary<Guid, T> TenantKeys<T>(Dictionary<string, T> values)
    {
        var result = new Dictionary<Guid, T>();
        foreach (var (key, value) in values)
        {
            if (Guid.TryParseExact(key, "D", out var id) && id != Guid.Empty)
            {
                result[id] = value;
            }
        }

        return result;
    }

    private bool IsPrivateRoot(string? path) => path is { Length: > 0 } &&
        Path.IsPathFullyQualified(path) && Directory.Exists(path) &&
        (PublicUiRoot is null || !RootsOverlap(Path.GetFullPath(path), PublicUiRoot));

    private static bool RootsOverlap(string first, string second)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var firstPath = Path.TrimEndingDirectorySeparator(first) + Path.DirectorySeparatorChar;
        var secondPath = Path.TrimEndingDirectorySeparator(second) + Path.DirectorySeparatorChar;
        return firstPath.StartsWith(secondPath, comparison) || secondPath.StartsWith(firstPath, comparison);
    }
}

internal sealed class PrivacyPolicySettings
{
    public string? ExportFileRetention { get; set; }
    public string? ErasureReceiptRetention { get; set; }
    public string? AuthorizationRetention { get; set; }

    public PrivacyPolicy? Resolve(string revision)
    {
        if (!TimeSpan.TryParse(ExportFileRetention, CultureInfo.InvariantCulture, out var export) ||
            !TimeSpan.TryParse(ErasureReceiptRetention, CultureInfo.InvariantCulture, out var receipt) ||
            !TimeSpan.TryParse(AuthorizationRetention, CultureInfo.InvariantCulture, out var authorization))
        {
            return null;
        }

        var policy = new PrivacyPolicy(revision, export, receipt, authorization);
        return policy.IsValid ? policy : null;
    }
}

internal sealed class ApprovedProvider
{
    public string? Issuer { get; set; }
    public string[] Destinations { get; set; } = [];
    public string? AllowedPrivateNetwork { get; set; }
    public string? TrustedPrivateRootPath { get; set; }
}

internal sealed class RestoreTenantAdmission
{
    public string? BackupCheckpoint { get; set; }
    public string? ProtectedCheckpoint { get; set; }
    public string? AuthoritativeEvidence { get; set; }
    public string? AdmissionMarker { get; set; }
}
