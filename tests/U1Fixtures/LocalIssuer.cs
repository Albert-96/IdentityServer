using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.ClientRegistry;
using IdentityServer.Domain.Identity;
using IdentityServer.Domain.Tenants;
using IdentityServer.Application.Identity;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace IdentityServer.U1.Fixtures;

internal sealed class LocalIssuer : IAsyncDisposable
{
    private readonly string workspace = FindWorkspace();
    private readonly DirectoryInfo temporary = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"issuer-{Guid.NewGuid():N}"));
    private readonly List<LocalProcess> processes = [];
    private readonly string catalogConnection;
    private readonly string pooledConnection;
    private readonly string runId = Guid.NewGuid().ToString("N");
    private readonly string redisEndpoint;
    private Dictionary<string, string>? issuerEnvironment;
    private (string Path, string Password, string KeyId)? resourceEncryption;
    private LocalProcess? primary;
    private bool disposed;

    public LocalIssuer()
    {
        try
        {
            catalogConnection = DisposableSql("IDENTITYSERVER_CATALOG_TEST_CONNECTION", $"IdentityServer_U1_Test_Catalog_{runId}");
            pooledConnection = DisposableSql("IDENTITYSERVER_POOLED_TEST_CONNECTION", $"IdentityServer_U1_Test_Pooled_{runId}");
            redisEndpoint = Environment.GetEnvironmentVariable("IDENTITYSERVER_REDIS_TEST_ENDPOINT")
                ?? throw new InvalidOperationException("Set IDENTITYSERVER_REDIS_TEST_ENDPOINT to local Redis.");
        }
        catch
        {
            temporary.Delete();
            throw;
        }
    }

    public Guid TenantId { get; } = Guid.NewGuid();
    public Guid OtherTenantId { get; } = Guid.NewGuid();
    public string Organization => "u1-test";
    public string Email => "person@example.test";
    public string Password { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
    public string BaseUri { get; } = LocalHttpsUri();
    public string ClientUri { get; } = LocalHttpsUri();
    public string ApiUri { get; } = LocalHttpsUri();
    public string Scope => "sample.read";
    public string Audience => "sample-api";
    public string ResourceEncryptionKeyId => resourceEncryption?.KeyId
        ?? throw new InvalidOperationException("Start the fixture issuer before reading the resource encryption key.");
    public string Callback => ClientUri + "signin-oidc";
    public string Diagnostics => string.Join(Environment.NewLine, processes.Select(process => process.Details));

    public async Task StartAsync(Uri? otlpEndpoint = null, IReadOnlyDictionary<string, string>? configuration = null)
    {
        try
        {
            await StartIssuerAsync(otlpEndpoint, configuration);
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    private async Task StartIssuerAsync(Uri? otlpEndpoint, IReadOnlyDictionary<string, string>? configuration)
    {
        await SeedAsync();
        var certificatePassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        var signing = WriteCertificate("signing", X509KeyUsageFlags.DigitalSignature, certificatePassword);
        var encryption = WriteCertificate("encryption", X509KeyUsageFlags.KeyEncipherment | X509KeyUsageFlags.DataEncipherment,
            certificatePassword);
        var resourcePassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        var resourcePfx = WriteCertificate("resource-encryption", X509KeyUsageFlags.KeyEncipherment, resourcePassword);
        var resourcePublicPath = Path.Combine(temporary.FullName, "resource-encryption.cer");
        using (var certificate = X509CertificateLoader.LoadPkcs12FromFile(resourcePfx, resourcePassword))
        {
            await File.WriteAllBytesAsync(resourcePublicPath, certificate.Export(X509ContentType.Cert));
            resourceEncryption = (resourcePfx, resourcePassword, certificate.Thumbprint);
        }

        var keyRing = Directory.CreateDirectory(Path.Combine(temporary.FullName, "keys"));
        var environment = new Dictionary<string, string>
        {
            ["ConnectionStrings__Catalog"] = catalogConnection, ["ConnectionStrings__Pooled"] = pooledConnection,
            ["IdentityServer__Issuer"] = BaseUri, ["IdentityServer__Redis"] = redisEndpoint,
            ["IdentityServer__Deployment"] = $"identityserver:test:{runId}", ["IdentityServer__KeyRingPath"] = keyRing.FullName,
            ["IdentityServer__SigningCertificatePath"] = signing, ["IdentityServer__SigningCertificatePassword"] = certificatePassword,
            ["IdentityServer__EncryptionCertificatePath"] = encryption, ["IdentityServer__EncryptionCertificatePassword"] = certificatePassword,
            ["IdentityServer__ResourceEncryptionCertificates__0__TenantId"] = TenantId.ToString(),
            ["IdentityServer__ResourceEncryptionCertificates__0__Audience"] = Audience,
            ["IdentityServer__ResourceEncryptionCertificates__0__PublicCertificatePath"] = resourcePublicPath,
            ["IdentityServer__UiPath"] = Path.Combine(workspace, "src", "IdentityServer.Ui", "dist", "browser"),
        };
        if (otlpEndpoint is not null)
        {
            environment["IdentityServer__OtlpEndpoint"] = otlpEndpoint.AbsoluteUri;
        }

        if (configuration is not null)
        {
            foreach (var (key, value) in configuration)
            {
                environment[key] = value;
            }
        }

        issuerEnvironment = environment;
        primary = StartProject("src", "IdentityServer.Host", BaseUri, environment);
        await primary.WaitForReadyAsync(new Uri(BaseUri + "health/live"), HttpStatusCode.OK);
    }

    public async Task<string> StartReplicaAsync(IReadOnlyDictionary<string, string>? overrides = null)
    {
        var address = LocalHttpsUri();
        var settings = issuerEnvironment ?? throw new InvalidOperationException("Start the first issuer before creating its replica.");
        var environment = new Dictionary<string, string>(settings);
        if (overrides is not null)
        {
            foreach (var (key, value) in overrides)
            {
                environment[key] = value;
            }
        }
        var process = StartProject("src", "IdentityServer.Host", address, environment);
        await process.WaitForReadyAsync(new Uri(address + "health/live"), HttpStatusCode.OK, new Uri(BaseUri).Authority);
        return address;
    }

    public void StopPrimary()
    {
        var process = primary ?? throw new InvalidOperationException("The fixture primary is not running.");
        process.Dispose();
        processes.Remove(process);
        primary = null;
    }

    internal async Task WithDataProtectionAsync(Func<IDataProtectionProvider, Task> action)
    {
        var settings = issuerEnvironment ?? throw new InvalidOperationException("Start the fixture issuer before using its key ring.");
        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(settings["IdentityServer__EncryptionCertificatePath"],
            settings["IdentityServer__EncryptionCertificatePassword"]);
        var provider = DataProtectionProvider.Create(new DirectoryInfo(settings["IdentityServer__KeyRingPath"]), builder =>
            builder.SetApplicationName(settings["IdentityServer__Deployment"]).ProtectKeysWithCertificate(certificate));
        await action(provider);
    }

    internal JsonWebToken ReadIssuerProtectedToken(string token)
    {
        var settings = issuerEnvironment ?? throw new InvalidOperationException("Start the fixture issuer first.");
        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(settings["IdentityServer__EncryptionCertificatePath"],
            settings["IdentityServer__EncryptionCertificatePassword"]);
        var decrypted = new JsonWebTokenHandler().DecryptToken(new JsonWebToken(token),
            new TokenValidationParameters { TokenDecryptionKey = new X509SecurityKey(certificate) });
        return new JsonWebToken(decrypted);
    }

    public async Task<int> InitializeErasureLedgerAsync()
    {
        var environment = issuerEnvironment ?? throw new InvalidOperationException("Start the fixture issuer before provisioning its tenant.");
        var process = StartProject("src", "IdentityServer.Host", BaseUri, environment, $"--initialize-erasure-ledger={TenantId:D}");
        return await process.WaitForExitAsync();
    }

    public async Task StartSamplesAsync(string clientId, string clientSecret)
    {
        try
        {
            await StartSampleProcessesAsync(clientId, clientSecret);
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    private async Task StartSampleProcessesAsync(string clientId, string clientSecret)
    {
        await StartSampleResourceAsync();

        var client = StartProject("samples", "IdentityServer.SampleClient", ClientUri, new Dictionary<string, string>
        {
            ["Sample__Issuer"] = BaseUri, ["Sample__ClientId"] = clientId, ["Sample__ClientSecret"] = clientSecret,
            ["Sample__TenantHint"] = Organization, ["Sample__Scope"] = Scope, ["Sample__Api"] = ApiUri,
            ["Sample__EnableInvalidVerifierScenario"] = "true",
        });
        await client.WaitForReadyAsync(new Uri(ClientUri), HttpStatusCode.OK);
    }

    public async Task StartSampleResourceAsync(string validationMode = "jwt", string? introspectionClient = null,
        string? introspectionSecret = null, bool requireProof = false)
    {
        var source = issuerEnvironment ?? throw new InvalidOperationException("Start the issuer before its sample API.");
        var environment = new Dictionary<string, string>
        {
            ["Sample__Issuer"] = BaseUri, ["Sample__Audience"] = Audience, ["Sample__Scope"] = Scope,
            ["Sample__TenantId"] = TenantId.ToString(), ["Sample__OtherTenantId"] = OtherTenantId.ToString(),
            ["Sample__PublicOrigin"] = ApiUri, ["Sample__ReplayRedis"] = redisEndpoint,
            ["Sample__ReplayNamespace"] = source["IdentityServer__Deployment"], ["Sample__ValidationMode"] = validationMode,
            ["Sample__RequireDPoP"] = requireProof ? "true" : "false",
        };
        if (validationMode == "jwe")
        {
            var key = resourceEncryption ?? throw new InvalidOperationException("The fixture resource key is not configured.");
            environment["Sample__DecryptionCertificatePath"] = key.Path;
            environment["Sample__DecryptionCertificatePassword"] = key.Password;
        }
        else if (validationMode == "introspection")
        {
            environment["Sample__IntrospectionClientId"] = introspectionClient!;
            environment["Sample__IntrospectionClientSecret"] = introspectionSecret!;
            environment["Sample__TenantHint"] = Organization;
        }

        var api = StartProject("samples", "IdentityServer.SampleApi", ApiUri, environment);
        await api.WaitForReadyAsync(new Uri(ApiUri + "resource"), HttpStatusCode.Unauthorized);
    }

    private async Task SeedAsync()
    {
        await using var catalog = Catalog();
        await catalog.Database.MigrateAsync();
        catalog.Tenants.AddRange(
            new(TenantId, Organization, "Example organization", TenantStatus.Active, IsolationTier.Pooled, null, "Pooled"),
            new(OtherTenantId, "u1-second", "Second organization", TenantStatus.Active, IsolationTier.Pooled, null, "Pooled"));
        catalog.EmailDomains.Add(new(Guid.NewGuid(), TenantId, "example.test"));
        await catalog.SaveChangesAsync();

        await using var database = TenantDatabase();
        await database.Database.MigrateAsync();
        var user = new TenantUser(TenantId, Guid.NewGuid(), Email, Email.ToUpperInvariant(), UserStatus.Active, AccountKind.Human, "");
        user = user with { CredentialReference = new PasswordHasher<TenantUser>().HashPassword(user, Password) };
        var resource = new ApiResource(Guid.NewGuid(), TenantId, Audience, "signed");
        database.Users.Add(user);
        database.AdminRoleGrants.Add(new(Guid.NewGuid(), user.UserId, TenantId, AdminRoleGrant.TenantAdmin, [AdminRoleGrant.RegisterClient]));
        database.ApiResources.Add(resource);
        database.Scopes.Add(new TenantScope
        {
            Id = Guid.NewGuid(), TenantId = TenantId, Name = Scope, ResourceId = resource.ResourceId,
            Resources = System.Text.Json.JsonSerializer.Serialize(new[] { Audience }),
        });
        await database.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        foreach (var process in processes.AsEnumerable().Reverse())
        {
            process.Dispose();
        }

        try
        {
            await using var tenant = TenantDatabase();
            await tenant.Database.EnsureDeletedAsync();
        }
        finally
        {
            try
            {
                await using var catalog = Catalog();
                await catalog.Database.EnsureDeletedAsync();
            }
            finally
            {
                DeleteFixtureFiles();
            }
        }
    }

    private void DeleteFixtureFiles()
    {
        File.Delete(Path.Combine(temporary.FullName, "resource-encryption.cer"));
        foreach (var file in temporary.GetFiles("*.pfx"))
        {
            file.Delete();
        }

        var keyRing = new DirectoryInfo(Path.Combine(temporary.FullName, "keys"));
        if (keyRing.Exists)
        {
            foreach (var key in keyRing.GetFiles("key-*.xml"))
            {
                key.Delete();
            }

            keyRing.Delete();
        }

        temporary.Delete();
    }

    private CatalogDbContext Catalog() =>
        new(new DbContextOptionsBuilder<CatalogDbContext>().UseSqlServer(catalogConnection).Options);

    internal CatalogDbContext CatalogDatabase() => Catalog();

    internal TenantDbContext TenantDatabase(Guid? tenantId = null)
    {
        var binding = new TenantBinding();
        binding.Bind(tenantId ?? TenantId, pooledConnection);
        return new TenantDbContext(new DbContextOptionsBuilder<TenantDbContext>().UseSqlServer(pooledConnection).Options, binding);
    }

    internal async Task<AccountActionProof> SeedActionAsync(Guid tenantId, Guid userId, AccountProofPurpose purpose,
        Func<AccountProofProtection, AccountActionProof, DateTimeOffset, string> destination, Guid? operationId = null)
    {
        var settings = issuerEnvironment ?? throw new InvalidOperationException("Start the fixture issuer before seeding actions.");
        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(settings["IdentityServer__EncryptionCertificatePath"],
            settings["IdentityServer__EncryptionCertificatePassword"]);
        var provider = DataProtectionProvider.Create(new DirectoryInfo(settings["IdentityServer__KeyRingPath"]), builder =>
            builder.SetApplicationName(settings["IdentityServer__Deployment"]).ProtectKeysWithCertificate(certificate));
        var proofs = new AccountProofProtection(provider, TimeProvider.System);
        var expires = DateTimeOffset.UtcNow.AddMinutes(10);
        var action = new AccountActionProof(tenantId, userId, operationId ?? Guid.NewGuid(), proofs.NewProof());
        await using var database = TenantDatabase(tenantId);
        database.AccountProofs.Add(new(tenantId, userId, action.OperationId, purpose, destination(proofs, action, expires),
            proofs.Verifier(purpose.ToString(), action.Proof), expires));
        await database.SaveChangesAsync();
        return action;
    }

    private LocalProcess StartProject(string group, string project, string url, Dictionary<string, string> environment,
        string? argument = null)
    {
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var directory = Path.Combine(workspace, group, project);
        var assembly = Path.Combine(directory, "bin", configuration, "net11.0", project + ".dll");
        var process = new LocalProcess(directory, assembly, url, environment, argument);
        processes.Add(process);
        return process;
    }

    private string WriteCertificate(string name, X509KeyUsageFlags usage, string password)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN=IdentityServer-U1-{name}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, critical: true));
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
        var path = Path.Combine(temporary.FullName, name + ".pfx");
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, password));
        return path;
    }

    private static string DisposableSql(string variable, string database)
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(variable)
            ?? throw new InvalidOperationException($"Set {variable} to a local SQL Server test connection."))
        { InitialCatalog = database };
        if (connection.DataSource is not ("localhost" or "127.0.0.1" or "."))
        {
            throw new InvalidOperationException("The U1 fixtures require local disposable databases.");
        }

        return connection.ConnectionString;
    }

    private static string LocalHttpsUri()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return $"https://localhost:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        }
        finally
        {
            listener.Stop();
        }
    }

    private static string FindWorkspace()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "IdentityServer.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Run U1 tests from the Identity Server workspace.");
    }
}
