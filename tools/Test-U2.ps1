$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

foreach ($name in @('IDENTITYSERVER_CATALOG_TEST_CONNECTION', 'IDENTITYSERVER_POOLED_TEST_CONNECTION',
        'IDENTITYSERVER_REDIS_TEST_ENDPOINT')) {
    if ([string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($name))) {
        throw "Set $name to the disposable U2 fixture connection before running verification."
    }
}

function Invoke-U2Command([string] $FileName, [string[]] $Arguments) {
    & $FileName @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$FileName exited with code $LASTEXITCODE."
    }
}

$npm = if (Get-Command npm.cmd -ErrorAction SilentlyContinue) { 'npm.cmd' } else { 'npm' }
Push-Location (Join-Path $PSScriptRoot '..')
try {
    Invoke-U2Command 'dotnet' @('restore', 'IdentityServer.slnx', '--locked-mode')
    Invoke-U2Command $npm @('--prefix', 'src/IdentityServer.Ui', 'run', 'build')
    Invoke-U2Command 'dotnet' @('build', 'IdentityServer.slnx', '--no-restore', '-m:1')
    Invoke-U2Command 'dotnet' @('test', 'tests/IdentityServer.U2.Tests/IdentityServer.U2.Tests.csproj')
    Invoke-U2Command 'dotnet' @('test', 'tests/IdentityServer.U2.IntegrationTests/IdentityServer.U2.IntegrationTests.csproj')
    Invoke-U2Command 'dotnet' @('test', 'tests/IdentityServer.U2.BrowserTests/IdentityServer.U2.BrowserTests.csproj')
    Invoke-U2Command $npm @('--prefix', 'src/IdentityServer.Ui', 'run', 'test:u2')
}
finally {
    Pop-Location
}
