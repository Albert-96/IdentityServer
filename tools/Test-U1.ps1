$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$required = @(
    'IDENTITYSERVER_CATALOG_TEST_CONNECTION',
    'IDENTITYSERVER_POOLED_TEST_CONNECTION',
    'IDENTITYSERVER_REDIS_TEST_ENDPOINT'
)
foreach ($variable in $required) {
    if ([string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($variable))) {
        throw "Set $variable before running U1 verification."
    }
}

function Invoke-U1Command([string] $FileName, [string[]] $Arguments) {
    & $FileName @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$FileName exited with code $LASTEXITCODE."
    }
}

$npm = if (Get-Command npm.cmd -ErrorAction SilentlyContinue) { 'npm.cmd' } else { 'npm' }
Push-Location (Join-Path $PSScriptRoot '..')
try {
    Invoke-U1Command $npm @('--prefix', 'src/IdentityServer.Ui', 'run', 'build')
    Invoke-U1Command 'dotnet' @('restore', 'IdentityServer.slnx', '--locked-mode')
    Invoke-U1Command 'dotnet' @('build', 'IdentityServer.slnx', '--no-restore', '-m:1')
    Invoke-U1Command 'dotnet' @('test', 'tests/IdentityServer.U1.Tests/IdentityServer.U1.Tests.csproj', '--no-build')
    Invoke-U1Command $npm @('--prefix', 'src/IdentityServer.Ui', 'run', 'test:u1')
    Invoke-U1Command 'dotnet' @('test', 'tests/IdentityServer.U1.IntegrationTests/IdentityServer.U1.IntegrationTests.csproj', '--no-build')
    Invoke-U1Command 'dotnet' @('test', 'tests/IdentityServer.U1.BrowserTests/IdentityServer.U1.BrowserTests.csproj', '--no-build')
}
finally {
    Pop-Location
}
