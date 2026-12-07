using System.Diagnostics.Metrics;

namespace IdentityServer.Application.Identity;

public static class AccountDiagnostics
{
    public const string MeterName = "IdentityServer.Accounts";
    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> DependencyCalls = Meter.CreateCounter<long>("identityserver.accounts.dependency.calls");
    private static readonly Counter<long> PrivacyCleanup = Meter.CreateCounter<long>("identityserver.accounts.privacy.cleanup");

    public static void Dependency(string dependency, string outcome) =>
        DependencyCalls.Add(1, new KeyValuePair<string, object?>("dependency", dependency),
            new KeyValuePair<string, object?>("outcome", outcome));

    public static void Cleanup(string outcome) => PrivacyCleanup.Add(1, new KeyValuePair<string, object?>("outcome", outcome));
}
