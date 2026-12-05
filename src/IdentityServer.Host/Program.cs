using System.Security.Cryptography.X509Certificates;
using IdentityServer.Application;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
var settings = IssuerSettings.Read(builder.Configuration);
using var signing = X509CertificateLoader.LoadPkcs12FromFile(settings.SigningCertificatePath, settings.SigningCertificatePassword);
using var encryption = X509CertificateLoader.LoadPkcs12FromFile(settings.EncryptionCertificatePath, settings.EncryptionCertificatePassword);
builder.Services.AddServices();
var oidc = builder.Services.AddServices(() => builder.Configuration.GetConnectionString("Catalog"),
    settings.Redis, settings.Deployment);
builder.AddServices(oidc, settings, signing, encryption);
var app = builder.Build();
if (app.Configuration.GetValue<bool>("IdentityServer:ApplyMigrationsOnStartup"))
{
    await app.ApplyPendingMigrationsAsync();
}

app.UseIssuer(settings);
app.Run();

public partial class Program;
