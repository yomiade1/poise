[CmdletBinding()]
param([switch]$Test, [switch]$Publish, [string]$Sdk)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if (-not $Sdk) {
    $localSdk = Join-Path $PSScriptRoot '.dotnet/dotnet.exe'
    $existingSdk = Join-Path $PSScriptRoot '../vitals-windows/.dotnet/dotnet.exe'
    if (Test-Path -LiteralPath $localSdk) { $Sdk = $localSdk }
    elseif (Test-Path -LiteralPath $existingSdk) { $Sdk = [IO.Path]::GetFullPath($existingSdk) }
    else { $Sdk = (Get-Command dotnet -ErrorAction Stop).Source }
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.build-profile'
$env:APPDATA = Join-Path $PSScriptRoot '.build-profile'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.packages'
$env:DOTNET_ROOT = Split-Path -Parent $Sdk
function Invoke-Sdk([string[]]$Arguments) { & $Sdk @Arguments; if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $LASTEXITCODE" } }
Invoke-Sdk @('restore', 'Poise.slnx', '--configfile', 'NuGet.Config', '-p:NuGetAudit=false')
Invoke-Sdk @('build', 'Poise.slnx', '-c', 'Release', '--no-restore', '-p:NuGetAudit=false')
if ($Test) { & 'tests/Poise.Tests/bin/Release/net10.0-windows/Poise.Tests.exe'; if ($LASTEXITCODE -ne 0) { throw 'Tests failed' } }
if ($Publish) {
    Invoke-Sdk @('publish', 'src/Poise.Desktop/Poise.Desktop.csproj', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=true', '-p:EnableSingleFileAnalyzer=false', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=None', '-p:NuGetAudit=false', '-o', 'artifacts/Poise')
    Copy-Item -LiteralPath README.md, IMPLEMENTATION-STATUS.md, VALIDATION.md -Destination artifacts/Poise -Force
    $sdkRoot = Split-Path -Parent $Sdk
    Copy-Item -LiteralPath (Join-Path $sdkRoot 'LICENSE.txt') -Destination artifacts/Poise/DOTNET-LICENSE.txt -Force
    Copy-Item -LiteralPath (Join-Path $sdkRoot 'ThirdPartyNotices.txt') -Destination artifacts/Poise/DOTNET-ThirdPartyNotices.txt -Force
    Compress-Archive -Path 'artifacts/Poise/*' -DestinationPath 'artifacts/Poise-Windows-x64.zip' -Force
    Invoke-Sdk @('publish', 'src/Poise.Setup/Poise.Setup.csproj', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=true', '-p:EnableSingleFileAnalyzer=false', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=None', '-p:NuGetAudit=false', '-o', 'artifacts/Poise-installer')
    Get-FileHash -LiteralPath 'artifacts/Poise-installer/Poise-Setup.exe' -Algorithm SHA256
}
