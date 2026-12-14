using System.Security.Cryptography.X509Certificates;
using IdentityServer.Application;
using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Tenants;
using IdentityServer.Host.U1;
using IdentityServer.Host.U2;
using IdentityServer.Host.U4;
using IdentityServer.Host.U5;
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
builder.Services.AddScoped<AdministrativeAuditDelivery>();
builder.Services.AddScoped<TenantApiUserAdministration>();
builder.Services.AddHostedService<AdministrativeAuditWorker>();
builder.AddOperations();
var app = builder.Build();
const string initialPlatformAdministratorsArgument = "--initialize-platform-super-admins=";
var initialPlatformAdministrators = args.SingleOrDefault(argument =>
    argument.StartsWith(initialPlatformAdministratorsArgument, StringComparison.Ordinal));
if (initialPlatformAdministrators is not null)
{
    var memberIds = initialPlatformAdministrators[initialPlatformAdministratorsArgument.Length..].Split(',');
    if (memberIds.Length != 3 || !memberIds.All(value => Guid.TryParseExact(value, "D", out _)) ||
        !Guid.TryParseExact(app.Configuration["IdentityServer:ProductTenantId"], "D", out var productTenant))
    {
        throw new InvalidOperationException("Root bootstrap requires a configured product tenant and three employee member IDs.");
    }

    await using var scope = app.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    if (await services.GetRequiredService<TenantRoute>().BindActiveAsync(productTenant, CancellationToken.None) is null ||
        !await services.GetRequiredService<InitialPlatformAdministrators>()
            .BindAsync(productTenant, memberIds.Select(Guid.Parse).ToArray(), CancellationToken.None))
    {
        throw new InvalidOperationException("Platform root bootstrap did not match the eligible initial employee roster.");
    }

    return;
}

const string grantAdditionalRootArgument = "--grant-platform-super-admin=";
var additionalRoot = args.SingleOrDefault(argument => argument.StartsWith(grantAdditionalRootArgument, StringComparison.Ordinal));
if (additionalRoot is not null)
{
    if (!Guid.TryParseExact(additionalRoot[grantAdditionalRootArgument.Length..], "D", out var member) ||
        !Guid.TryParseExact(app.Configuration["IdentityServer:ProductTenantId"], "D", out var productTenant))
    {
        throw new InvalidOperationException("Platform root maintenance requires a configured product tenant and verified member ID.");
    }

    await using var scope = app.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    if (await services.GetRequiredService<TenantRoute>().BindActiveAsync(productTenant, CancellationToken.None) is null ||
        !await services.GetRequiredService<InitialPlatformAdministrators>()
            .GrantAdditionalAsync(productTenant, member, CancellationToken.None))
    {
        throw new InvalidOperationException("Platform root maintenance rejected the member or bootstrap is incomplete.");
    }

    return;
}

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
    throw new InvalidOperationException("Run the separate IdentityServer.Migrations executable before starting the host.");
}

app.UseIssuer(settings);
app.Run();

public partial class Program;
