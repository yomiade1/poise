[CmdletBinding()]
param([switch]$Test, [switch]$Publish, [string]$Sdk)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if (-not $Sdk) {
    $localSdk = Join-Path $PSScriptRoot '.dotnet/dotnet.exe'
    if (Test-Path -LiteralPath $localSdk) { $Sdk = $localSdk }
    else { $Sdk = (Get-Command dotnet -ErrorAction Stop).Source }
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.build-profile'
$env:APPDATA = Join-Path $PSScriptRoot '.build-profile' # Keep per-user NuGet settings out of the build.
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
# Packages are cached in the repository so later builds work offline; the first restore downloads from nuget.org.
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.packages'
if (-not $env:DOTNET_ROOT) { $env:DOTNET_ROOT = Split-Path -Parent $Sdk }
function Invoke-Sdk([string[]]$Arguments) { & $Sdk @Arguments; if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $LASTEXITCODE" } }
# Signs when a certificate is configured. Unsigned builds trigger SmartScreen and antivirus warnings.
function Invoke-Sign([string]$Path) {
    if (-not $env:POISE_SIGN_CERT_THUMBPRINT) { Write-Warning "Not signed (POISE_SIGN_CERT_THUMBPRINT is not set): $Path"; return }
    $signtool = (Get-Command signtool.exe -ErrorAction Stop).Source
    & $signtool sign /sha1 $env:POISE_SIGN_CERT_THUMBPRINT /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $Path
    if ($LASTEXITCODE -ne 0) { throw "Signing failed: $Path" }
}
Invoke-Sdk @('restore', 'Poise.slnx', '--configfile', 'NuGet.Config')
Invoke-Sdk @('build', 'Poise.slnx', '-c', 'Release', '--no-restore')
if ($Test) { & 'tests/Poise.Tests/bin/Release/net10.0-windows/Poise.Tests.exe'; if ($LASTEXITCODE -ne 0) { throw 'Tests failed' } }
if ($Publish) {
    # Start from empty output folders so files from an earlier build never reach the installer payload.
    foreach ($dir in @('artifacts/Poise', 'artifacts/Poise-installer')) { if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force } }
    if (Test-Path -LiteralPath 'artifacts/Poise-Windows-x64.zip') { Remove-Item -LiteralPath 'artifacts/Poise-Windows-x64.zip' -Force }
    $common = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=true', '-p:EnableSingleFileAnalyzer=false', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=None')
    Invoke-Sdk (@('publish', 'src/Poise.Desktop/Poise.Desktop.csproj') + $common + @('-o', 'artifacts/Poise'))
    Invoke-Sign 'artifacts/Poise/Poise.exe' # Before it is zipped and embedded in the installer.
    Copy-Item -LiteralPath README.md, IMPLEMENTATION-STATUS.md, VALIDATION.md -Destination artifacts/Poise -Force
    $sdkRoot = Split-Path -Parent $Sdk
    Copy-Item -LiteralPath (Join-Path $sdkRoot 'LICENSE.txt') -Destination artifacts/Poise/DOTNET-LICENSE.txt -Force
    Copy-Item -LiteralPath (Join-Path $sdkRoot 'ThirdPartyNotices.txt') -Destination artifacts/Poise/DOTNET-ThirdPartyNotices.txt -Force
    Compress-Archive -Path 'artifacts/Poise/*' -DestinationPath 'artifacts/Poise-Windows-x64.zip' -Force
    Invoke-Sdk (@('publish', 'src/Poise.Setup/Poise.Setup.csproj') + $common + @('-o', 'artifacts/Poise-installer'))
    Invoke-Sign 'artifacts/Poise-installer/Poise-Setup.exe'
    Get-FileHash -LiteralPath 'artifacts/Poise-installer/Poise-Setup.exe' -Algorithm SHA256
}
