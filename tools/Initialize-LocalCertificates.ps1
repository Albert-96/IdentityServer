$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Write-LocalCertificate {
    param(
        [string] $Path,
        [string] $Purpose,
        [string] $Password,
        [Security.Cryptography.X509Certificates.X509KeyUsageFlags] $Usage
    )

    $rsa = [Security.Cryptography.RSA]::Create(2048)
    try {
        $request = [Security.Cryptography.X509Certificates.CertificateRequest]::new(
            "CN=IdentityServer-Local-$Purpose",
            $rsa,
            [Security.Cryptography.HashAlgorithmName]::SHA256,
            [Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $request.CertificateExtensions.Add(
            [Security.Cryptography.X509Certificates.X509KeyUsageExtension]::new($Usage, $true))
        $now = [DateTimeOffset]::UtcNow
        $certificate = $request.CreateSelfSigned($now.AddMinutes(-5), $now.AddYears(1))
        try {
            [IO.File]::WriteAllBytes($Path, $certificate.Export(
                [Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $Password))
        }
        finally {
            $certificate.Dispose()
        }
    }
    finally {
        $rsa.Dispose()
    }
}

$hostSettings = Join-Path $PSScriptRoot '../src/IdentityServer.Host/appsettings.Development.json'
if (Test-Path -LiteralPath $hostSettings) {
    throw "Development settings already exist at '$hostSettings'. Back them up before regenerating local certificates."
}

$runId = [Guid]::NewGuid().ToString('N')
$certificateDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) "IdentityServer/local-$runId"
$keyRingPath = Join-Path $certificateDirectory 'keys'
[void][IO.Directory]::CreateDirectory($keyRingPath)

$signingPath = Join-Path $certificateDirectory 'signing.pfx'
$encryptionPath = Join-Path $certificateDirectory 'encryption.pfx'
$signingPassword = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
$encryptionPassword = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
$usage = [Security.Cryptography.X509Certificates.X509KeyUsageFlags]

Write-LocalCertificate $signingPath 'Signing' $signingPassword $usage::DigitalSignature
Write-LocalCertificate $encryptionPath 'Encryption' $encryptionPassword (
    $usage::KeyEncipherment -bor $usage::DataEncipherment)

$settings = @{
    IdentityServer = @{
        Deployment = "identityserver:local:$runId"
        KeyRingPath = $keyRingPath
        SigningCertificatePath = $signingPath
        SigningCertificatePassword = $signingPassword
        EncryptionCertificatePath = $encryptionPath
        EncryptionCertificatePassword = $encryptionPassword
    }
}
$json = $settings | ConvertTo-Json -Depth 3
$stream = [IO.File]::Open($hostSettings, [IO.FileMode]::CreateNew)
try {
    $stream.Write([Text.Encoding]::UTF8.GetBytes($json + [Environment]::NewLine))
}
finally {
    $stream.Dispose()
}

Write-Output "Created local host settings at $hostSettings"
Write-Output "Created local certificates and key ring at $certificateDirectory"
