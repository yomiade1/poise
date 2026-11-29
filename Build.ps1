[CmdletBinding()]
param(
    [switch]$Test,
    [switch]$Publish,
    [string]$Sdk,
    # Which Windows builds to publish. The first is the one the release checks run against.
    [string[]]$Runtime = @('win-x64', 'win-arm64'),
    # Builds with every English string replaced by a longer, accented one, to find text that is still
    # hard-coded or does not fit. Never for release. See docs/LOCALIZATION.md.
    [switch]$Pseudo
)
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
$onWindows = [Environment]::OSVersion.Platform -eq 'Win32NT'
# Compiling on another system (only ever to check that it compiles) needs the Windows targeting packs.
$extra = @(); if (-not $onWindows) { $extra += '-p:EnableWindowsTargeting=true' }
if ($Pseudo) { $extra += '-p:PoisePseudo=true' }
function Invoke-Sdk([string[]]$Arguments) { & $Sdk @Arguments; if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $LASTEXITCODE" } }
# Signs when a certificate is configured. Unsigned builds trigger SmartScreen and antivirus warnings, and say
# so in the name of what they produce: see docs/SIGNING.md.
$signed = [bool]$env:POISE_SIGN_CERT_THUMBPRINT
function Invoke-Sign([string]$Path) {
    if (-not $signed) { Write-Warning "Not signed (POISE_SIGN_CERT_THUMBPRINT is not set): $Path"; return }
    $signtool = (Get-Command signtool.exe -ErrorAction Stop).Source
    & $signtool sign /sha1 $env:POISE_SIGN_CERT_THUMBPRINT /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $Path
    if ($LASTEXITCODE -ne 0) { throw "Signing failed: $Path" }
}
function Get-Sha256([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
# UTF-8 without a byte-order mark, in Windows PowerShell and PowerShell 7 alike.
function Write-Text([string]$Path, [string]$Text) { [IO.File]::WriteAllText([IO.Path]::GetFullPath((Join-Path (Get-Location) $Path)), $Text, [Text.UTF8Encoding]::new($false)) }
Invoke-Sdk (@('restore', 'Poise.slnx', '--configfile', 'NuGet.Config') + $extra)
Invoke-Sdk (@('build', 'Poise.slnx', '-c', 'Release', '--no-restore') + $extra)
if ($Test) {
    if ($onWindows) { & 'tests/Poise.Tests/bin/Release/net10.0-windows/Poise.Tests.exe' } else { & $Sdk 'tests/Poise.Tests/bin/Release/net10.0-windows/Poise.Tests.dll' }
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
}
if ($Publish) {
    $version = ([xml](Get-Content -LiteralPath 'Directory.Build.props' -Raw)).Project.PropertyGroup.Version
    $release = 'artifacts/release'
    # Start from empty output folders so files from an earlier build never reach the installer payload.
    if (Test-Path -LiteralPath $release) { Remove-Item -LiteralPath $release -Recurse -Force }
    New-Item -ItemType Directory -Force $release | Out-Null
    $sdkRoot = Split-Path -Parent $Sdk
    $components = [Collections.Generic.List[object]]::new()
    $hashes = @{}
    foreach ($rid in $Runtime) {
        if ($rid -notmatch '^win-(x64|arm64)$') { throw "Unsupported runtime: $rid" }
        $arch = $Matches[1]
        # The x64 build stays where earlier versions put it; other architectures get a folder of their own.
        $root = if ($arch -eq 'x64') { 'artifacts' } else { "artifacts/$arch" }
        $app = "$root/Poise"; $installer = "$root/Poise-installer"; $zip = "artifacts/Poise-Windows-$arch.zip"
        foreach ($dir in @($app, $installer)) { if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force } }
        if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
        $common = @('-c', 'Release', '-r', $rid, '--self-contained', 'true', '-p:PublishSingleFile=true', '-p:EnableSingleFileAnalyzer=false', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=None') + $extra
        Invoke-Sdk (@('publish', 'src/Poise.Desktop/Poise.Desktop.csproj') + $common + @('-o', $app))
        Invoke-Sign "$app/Poise.exe" # Before it is zipped and embedded in the installer.
        Copy-Item -LiteralPath README.md, IMPLEMENTATION-STATUS.md, VALIDATION.md -Destination $app -Force
        Copy-Item -LiteralPath (Join-Path $sdkRoot 'LICENSE.txt') -Destination "$app/DOTNET-LICENSE.txt" -Force
        Copy-Item -LiteralPath (Join-Path $sdkRoot 'ThirdPartyNotices.txt') -Destination "$app/DOTNET-ThirdPartyNotices.txt" -Force
        Compress-Archive -Path "$app/*" -DestinationPath $zip -Force
        # What the app was built from, for the SBOM: read before the installer's restore replaces the file.
        $assets = Get-Content -LiteralPath 'src/Poise.Desktop/obj/project.assets.json' -Raw | ConvertFrom-Json
        foreach ($framework in $assets.project.frameworks.PSObject.Properties.Value) {
            foreach ($pack in @($framework.downloadDependencies)) {
                # Only what is inside the published app: the .NET runtime and the Windows Desktop runtime.
                if (-not $pack -or $pack.name -notmatch '^Microsoft\.(NETCore|WindowsDesktop)\.App\.Runtime\.') { continue }
                $packVersion = ($pack.version -replace '[\[\]\s]', '').Split(',')[0]
                if (-not ($components | Where-Object { $_.name -eq $pack.name -and $_.version -eq $packVersion })) {
                    $components.Add([ordered]@{ type = 'framework'; name = $pack.name; version = $packVersion; purl = "pkg:nuget/$($pack.name)@$packVersion"; description = "Bundled in the $arch build."; supplier = [ordered]@{ name = 'Microsoft Corporation' }; licenses = @(@{ license = @{ id = 'MIT' } }) })
                }
            }
        }
        foreach ($library in $assets.libraries.PSObject.Properties) {
            if ($library.Value.type -ne 'package') { continue }
            $name, $libraryVersion = $library.Name.Split('/')
            if (-not ($components | Where-Object { $_.name -eq $name -and $_.version -eq $libraryVersion })) { $components.Add([ordered]@{ type = 'library'; name = $name; version = $libraryVersion; purl = "pkg:nuget/$name@$libraryVersion" }) }
        }
        $payload = (Resolve-Path -LiteralPath $zip).Path
        Invoke-Sdk (@('publish', 'src/Poise.Setup/Poise.Setup.csproj') + $common + @("-p:PayloadZip=$payload", '-o', $installer))
        Invoke-Sign "$installer/Poise-Setup.exe"
        Copy-Item -LiteralPath $zip -Destination "$release/Poise-Windows-$arch.zip"
        Copy-Item -LiteralPath "$installer/Poise-Setup.exe" -Destination "$release/Poise-Setup-$arch.exe"
        $hashes[$arch] = Get-Sha256 "$release/Poise-Setup-$arch.exe"
    }
    # Group Policy template (docs/POLICY.md).
    Compress-Archive -Path 'packaging/policy/*' -DestinationPath "$release/Poise-policy-templates.zip" -Force
    # winget manifests, filled in from this build. Nothing here submits them anywhere: see packaging/winget/README.md.
    $winget = "$release/winget"; New-Item -ItemType Directory -Force $winget | Out-Null
    foreach ($template in Get-ChildItem -LiteralPath 'packaging/winget' -Filter '*.yaml') {
        $text = Get-Content -LiteralPath $template.FullName -Raw
        $text = $text.Replace('{{Version}}', $version).Replace('{{ReleaseDate}}', (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd'))
        foreach ($arch in @('x64', 'arm64')) { $text = $text.Replace("{{Sha256_$arch}}", $(if ($hashes[$arch]) { $hashes[$arch] } else { 'NOT-BUILT' })) }
        if ($text -match '\{\{') { throw "A placeholder was left in $($template.Name)." }
        Write-Text "$winget/$($template.Name)" $text
    }
    if (-not $signed) {
        Write-Text "$release/UNSIGNED-NOTICE.txt" @"
UNSIGNED BUILD

Poise $version in this folder is NOT code-signed. Windows SmartScreen and antivirus products will warn about
Poise-Setup-*.exe and Poise.exe, and Windows cannot tell you who published them.

This is a development build. Do not publish it as a release. Check the files against SHA256SUMS.txt, and see
docs/SIGNING.md in the repository for what a signed release needs.
"@
    }
    # Software bill of materials (CycloneDX 1.5): what is shipped, with hashes, and the .NET runtime packs inside it.
    $shipped = Get-ChildItem -LiteralPath $release -File -Recurse | Sort-Object FullName
    $base = (Resolve-Path -LiteralPath $release).Path
    function Get-Name($File) { $File.FullName.Substring($base.Length).TrimStart('\', '/').Replace('\', '/') }
    $files = foreach ($file in $shipped) {
        [ordered]@{ type = $(if ($file.Extension -eq '.exe') { 'application' } else { 'file' }); name = (Get-Name $file); version = $version; hashes = @(@{ alg = 'SHA-256'; content = (Get-Sha256 $file.FullName).ToLowerInvariant() }) }
    }
    $sbom = [ordered]@{
        bomFormat = 'CycloneDX'; specVersion = '1.5'; serialNumber = 'urn:uuid:' + [Guid]::NewGuid(); version = 1
        metadata = [ordered]@{
            timestamp = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
            tools = @(@{ name = 'Build.ps1'; vendor = 'Poise' })
            component = [ordered]@{ type = 'application'; name = 'Poise'; version = $version; description = "Windows tray utility. $(if ($signed) { 'Signed build.' } else { 'Unsigned build.' })" }
            properties = @(@{ name = 'poise:signed'; value = "$signed".ToLowerInvariant() }, @{ name = 'poise:dotnet-sdk'; value = (& $Sdk --version) }, @{ name = 'poise:commit'; value = $(if ($env:GITHUB_SHA) { $env:GITHUB_SHA } else { 'local' }) })
        }
        components = @($files) + @($components)
    }
    Write-Text "$release/Poise-$version.cdx.json" ($sbom | ConvertTo-Json -Depth 12)
    # Checksums of every shipped file, in the form sha256sum -c reads. Written last, so it covers the rest.
    $sums = foreach ($file in (Get-ChildItem -LiteralPath $release -File -Recurse | Sort-Object FullName)) {
        (Get-Sha256 $file.FullName).ToLowerInvariant() + '  ' + (Get-Name $file)
    }
    Write-Text "$release/SHA256SUMS.txt" (($sums -join "`n") + "`n")
    $name = "poise-$version-" + $(if ($signed) { 'signed' } else { 'unsigned' })
    if ($env:GITHUB_OUTPUT) { "release_name=$name" | Add-Content -LiteralPath $env:GITHUB_OUTPUT }
    "Release files ($name):"; $sums
}
