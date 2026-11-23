using System.Security.Cryptography.X509Certificates;
using IdentityServer.Host.U1;

var builder = WebApplication.CreateBuilder(args);
var settings = IssuerSettings.Read(builder.Configuration);
using var signing = X509CertificateLoader.LoadPkcs12FromFile(settings.SigningCertificatePath, settings.SigningCertificatePassword);
using var encryption = X509CertificateLoader.LoadPkcs12FromFile(settings.EncryptionCertificatePath, settings.EncryptionCertificatePassword);
builder.AddIssuer(settings, signing, encryption);
var app = builder.Build();
app.UseIssuer(settings);
app.Run();

public partial class Program;
