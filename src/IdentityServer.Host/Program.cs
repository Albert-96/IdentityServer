using System.Security.Cryptography.X509Certificates;
using IdentityServer.Application;
using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Tenants;
using IdentityServer.Host.U1;
using IdentityServer.Host.U2;
using IdentityServer.Infrastructure;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
var settings = IssuerSettings.Read(builder.Configuration);
using var signing = X509CertificateLoader.LoadPkcs12FromFile(settings.SigningCertificatePath, settings.SigningCertificatePassword);
using var signingKeys = new IssuerSigningKeys(settings, signing, TimeProvider.System.GetUtcNow());
using var encryption = X509CertificateLoader.LoadPkcs12FromFile(settings.EncryptionCertificatePath, settings.EncryptionCertificatePassword);
using var resourceEncryptionKeys = new ResourceEncryptionKeys(settings.ResourceEncryptionCertificates, signing, encryption);
builder.Services.AddServices();
var oidc = builder.Services.AddServices(() => builder.Configuration.GetConnectionString("Catalog"),
    settings.Redis, settings.Deployment);
builder.AddServices(oidc, settings, signing, encryption);
builder.Services.AddSingleton(signingKeys);
builder.Services.AddSingleton(resourceEncryptionKeys);
builder.Services.AddAccountModule(builder.Configuration);
var app = builder.Build();
const string ledgerProvisioningArgument = "--initialize-erasure-ledger=";
var ledgerProvisioning = args.SingleOrDefault(argument => argument.StartsWith(ledgerProvisioningArgument, StringComparison.Ordinal));
if (ledgerProvisioning is not null)
{
    await using var scope = app.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    var accounts = services.GetRequiredService<IOptions<AccountModuleOptions>>().Value;
    if (!Guid.TryParseExact(ledgerProvisioning[ledgerProvisioningArgument.Length..], "D", out var tenantId) ||
        accounts.RestoredEnvironment || !accounts.PrivacyStorageReady ||
        services.GetRequiredService<PrivacyPolicies>().Active(tenantId) is null ||
        await services.GetRequiredService<ITenantCatalog>().FindByIdAsync(tenantId, CancellationToken.None) is not { Status: TenantStatus.Active })
    {
        throw new InvalidOperationException("Erasure ledger provisioning requires an active tenant with approved privacy settings in the primary environment.");
    }

    await services.GetRequiredService<ProtectedErasureLedger>().InitializeAsync(tenantId, CancellationToken.None);
    return;
}

if (app.Configuration.GetValue<bool>("IdentityServer:ApplyMigrationsOnStartup"))
{
    await app.ApplyPendingMigrationsAsync();
}

app.UseIssuer(settings);
app.Run();

public partial class Program;
