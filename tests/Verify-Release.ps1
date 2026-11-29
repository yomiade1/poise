[CmdletBinding()]
# -InstallerOnly runs just the installer checks (the part that needs no audio device, display or desktop
# switches), which is what CI runs. Without it, everything runs, on a real Windows 11 PC.
param([switch]$InstallerOnly, [string]$Exe, [string]$Installer)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$runRoot = Join-Path $project ('artifacts/validation/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force $runRoot | Out-Null
$exe = if ($Exe) { $Exe } else { Join-Path $project 'artifacts/Poise/Poise.exe' }
$installer = if ($Installer) { $Installer } else { Join-Path $project 'artifacts/Poise-installer/Poise-Setup.exe' }
$data = Join-Path $runRoot 'data'
$results = [Collections.Generic.List[string]]::new()
function Run-Exe([string]$Path, [string[]]$Arguments, [int]$Seconds = 45, [int[]]$Allowed = @(0)) {
    $quoted = @($Arguments | ForEach-Object { '"' + $_.Replace('"', '\"') + '"' })
    $p = Start-Process -FilePath $Path -ArgumentList $quoted -PassThru -WindowStyle Hidden
    if (-not $p.WaitForExit($Seconds * 1000)) { throw "Timed out waiting for owned process $($p.Id) ($Path)." }
    $p.Refresh()
    if ($Allowed -notcontains $p.ExitCode) { throw "Process failed ($($p.ExitCode)): $Path" }
}
function Command([string]$Action, [string]$Id = '', [switch]$AllowError) {
    $output = Join-Path $runRoot ([Guid]::NewGuid().ToString('N') + '.json')
    $arguments = @('--data-dir', $data, '--command', $Action)
    if ($Id) { $arguments += $Id }
    $arguments += @('--output', $output)
    # Exit code 2 means the command ran and reported an error in its JSON.
    Run-Exe $exe $arguments -Allowed $(if ($AllowError) { @(0, 2) } else { @(0) })
    $response = Get-Content -LiteralPath $output -Raw | ConvertFrom-Json
    if (-not $response.ok -and -not $AllowError) { throw "Command $Action $Id failed: $($response.error)" }
    return $response
}
function Assert([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message }; $results.Add('PASS ' + $Message) }
$hostProcess = $null
function Start-Host {
    $readyFile = Join-Path $runRoot ([Guid]::NewGuid().ToString('N') + '.ready')
    $process = Start-Process -FilePath $exe -ArgumentList @('--data-dir', ('"' + $data + '"'), '--background', '--ready-file', ('"' + $readyFile + '"')) -PassThru -WindowStyle Hidden
    for ($attempt = 0; $attempt -lt 150; $attempt++) {
        if (Test-Path -LiteralPath $readyFile) { return $process }
        if ($process.HasExited) { throw 'Background host exited during startup.' }
        Start-Sleep -Milliseconds 100
    }
    throw "Host $($process.Id) did not become ready."
}
# A copy of Poise that was installed, run with its own data folder: started, asked something, found, awaited.
function Start-Installed([string]$Folder, [string]$DataDir) {
    $readyFile = Join-Path $runRoot ([Guid]::NewGuid().ToString('N') + '.ready')
    $process = Start-Process -FilePath (Join-Path $Folder 'Poise.exe') -ArgumentList @('--data-dir', ('"' + $DataDir + '"'), '--background', '--ready-file', ('"' + $readyFile + '"')) -PassThru -WindowStyle Hidden
    $null = $process.Handle # Keeps the exit code readable after the process ends.
    for ($attempt = 0; $attempt -lt 200; $attempt++) { if (Test-Path -LiteralPath $readyFile) { return $process }; if ($process.HasExited) { throw 'The installed Poise exited during startup.' }; Start-Sleep -Milliseconds 100 }
    throw "The installed Poise ($($process.Id)) did not become ready."
}
function Ask-Installed([string]$Folder, [string]$DataDir, [string]$Action, [string]$Id = '') {
    $output = Join-Path $runRoot ([Guid]::NewGuid().ToString('N') + '.json')
    $arguments = @('--data-dir', $DataDir, '--command', $Action); if ($Id) { $arguments += $Id }; $arguments += @('--output', $output)
    Run-Exe (Join-Path $Folder 'Poise.exe') $arguments -Allowed @(0, 2)
    return Get-Content -LiteralPath $output -Raw | ConvertFrom-Json
}
function Get-Installed([string]$Folder) {
    $path = Join-Path $Folder 'Poise.exe'
    @(Get-Process -Name Poise -ErrorAction SilentlyContinue | Where-Object { try { $_.Path -eq $path } catch { $false } })
}
function Wait-Installed([string]$Folder, [int]$Count, [int]$Seconds = 30) {
    for ($i = 0; $i -lt $Seconds * 4; $i++) { if (@(Get-Installed $Folder).Count -eq $Count) { return $true }; Start-Sleep -Milliseconds 250 }
    return $false
}
try {
  if (-not $InstallerOnly) {
    $hostProcess = Start-Host
    $ready = $false
    for ($i = 0; $i -lt 20; $i++) {
        if ($hostProcess.HasExited) { throw 'Host exited before ready.' }
        try { $status = Command 'status'; $ready = $true; break } catch { Start-Sleep -Milliseconds 250 }
    }
    Assert $ready 'self-contained host startup and current-user IPC'
    Assert ($status.switches.Count -eq 16) 'all sixteen feature identifiers are reported'
    $status | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $runRoot 'native-status.json') -Encoding UTF8
    $on = Command 'on' 'keepAwake'
    Assert (($on.switches | Where-Object Id -eq 'keepAwake').state.Value.On -eq $true) 'native power request enabled'
    $off = Command 'off' 'keepAwake'
    Assert (($off.switches | Where-Object Id -eq 'keepAwake').state.Value.On -eq $false) 'native power request restored'
    foreach ($id in @('microphone', 'alertSounds', 'darkMode', 'taskbar')) {
        $before = ($status.switches | Where-Object Id -eq $id).state
        if (-not $before.Ok) { $results.Add('UNAVAILABLE ' + $id + ': ' + $before.Error.Message); continue }
        $applied = Command -Action 'on' -Id $id -AllowError
        $restored = Command 'restore'
        $after = ($restored.switches | Where-Object Id -eq $id).state
        if (-not $applied.ok) {
            $results.Add('UNVERIFIED native apply ' + $id + ': ' + $applied.error)
            Assert ($after.Ok -and $after.Value.Identity -eq $before.Value.Identity -and $after.Value.Value -eq $before.Value.Value) ($id + ' failed apply preserves its original state')
        }
        else { Assert ($after.Ok -and $after.Value.Identity -eq $before.Value.Identity -and $after.Value.Value -eq $before.Value.Value) ($id + ' native round-trip preserves its original state') }
    }
    foreach ($id in @('backdrop', 'spotlight', 'keyboardLock')) {
        $on = Command 'on' $id
        Assert (($on.switches | Where-Object Id -eq $id).state.Value.On -eq $true) ($id + ' enabled')
        $off = Command 'off' $id
        Assert (($off.switches | Where-Object Id -eq $id).state.Value.On -eq $false) ($id + ' restored')
    }
    [void](Command 'restore')
    [void](Command 'quit')
    Assert ($hostProcess.WaitForExit(15000)) 'host quits after restoration'
    $prefs = @{ Recording = @('keepAwake', 'spotlight'); Countdown = $false }
    $prefs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $data 'preferences.json') -Encoding UTF8
    $hostProcess = Start-Host
    $recording = Command 'recording-start'; Assert $recording.recording 'manual Recording Mode starts'
    $stopped = Command 'recording-stop'; Assert (-not $stopped.recording -and $stopped.pending -eq 0) 'Recording Mode restores every owned change'
    [void](Command 'on' 'keepAwake'); [void](Command 'on' 'spotlight')
    $hostProcess.Kill(); Assert ($hostProcess.WaitForExit(10000)) 'owned host can be terminated for interruption testing'
    $hostProcess = Start-Host
    $recovered = Command 'status'; Assert ($recovered.pending -eq 0) 'actual process interruption recovers the persisted journal'
    [void](Command 'quit'); [void]$hostProcess.WaitForExit(15000)
    $cold = Command 'status'; Assert $cold.ok 'cold command starts a host and returns without waiting for host exit'
    [void](Command 'quit')
    Run-Exe $exe @('--data-dir', (Join-Path $runRoot 'smoke-data'), '--smoke', (Join-Path $runRoot 'screenshots')) 90
    Assert (Test-Path -LiteralPath (Join-Path $runRoot 'screenshots/settings.png')) 'WPF screenshots rendered and app shut down'
    Assert (Test-Path -LiteralPath (Join-Path $runRoot 'smoke-data/smoke-result.json')) 'UI smoke walk visited every view twice without an unhandled exception'
  }
    $target = Join-Path $runRoot 'installed'
    Run-Exe $installer @('--quiet', '--isolated', '--target', $target, '--error-file', (Join-Path $runRoot 'installer-error.txt'))
    Assert (Test-Path -LiteralPath (Join-Path $target 'Poise.exe')) 'EXE installer extracts a self-contained application'
    Run-Exe (Join-Path $target 'Poise.exe') @('--data-dir', (Join-Path $runRoot 'installed-data'), '--command', 'status', '--once', '--output', (Join-Path $runRoot 'installed-status.json'))
    Assert ((Get-Content -LiteralPath (Join-Path $runRoot 'installed-status.json') -Raw | ConvertFrom-Json).ok) 'installed application runs independently'
    Run-Exe $installer @('--quiet', '--isolated', '--target', $target, '--error-file', (Join-Path $runRoot 'upgrade-error.txt'))
    Assert (@(Get-ChildItem -LiteralPath $runRoot -Filter 'installed.backup-*.zip').Count -eq 1) 'reinstall retains a previous-installation backup'
    Set-Content -LiteralPath (Join-Path $target 'user-note.txt') -Value 'Preserve this file.'
    Run-Exe $installer @('--quiet', '--isolated', '--uninstall', '--target', $target, '--error-file', (Join-Path $runRoot 'uninstall-error.txt'))
    Assert (-not (Test-Path -LiteralPath (Join-Path $target 'Poise.exe'))) 'uninstaller removes owned application files'
    Assert (Test-Path -LiteralPath (Join-Path $target 'user-note.txt')) 'uninstaller preserves unowned files'
    # --- 0.6.0 ---
    # A quiet install while Poise is running refuses, as before, unless it is told to ask Poise to close.
    # Asked, Poise restores what it changed, exits by itself, and is started again once the files are in place.
    Remove-Item -LiteralPath (Join-Path $target 'user-note.txt') -Force
    Run-Exe $installer @('--quiet', '--isolated', '--target', $target, '--error-file', (Join-Path $runRoot 'again-error.txt'))
    $closeData = Join-Path $runRoot 'close-data'
    $running = Start-Installed $target $closeData
    $turnedOn = Ask-Installed $target $closeData 'on' 'keepAwake'
    Assert (($turnedOn.switches | Where-Object Id -eq 'keepAwake').state.Value.On -eq $true -and $turnedOn.pending -eq 1) 'the installed Poise is running with a change to restore'
    $refusedFile = Join-Path $runRoot 'running-error.txt'
    Run-Exe $installer @('--quiet', '--isolated', '--target', $target, '--data-dir', $closeData, '--error-file', $refusedFile) -Allowed @(1)
    Assert ((Get-Content -LiteralPath $refusedFile -Raw) -match 'Quit Poise from its tray menu' -and -not $running.HasExited) 'a quiet install refuses while Poise is running, and leaves it running'
    Run-Exe $installer @('--quiet', '--isolated', '--close-app', '--target', $target, '--data-dir', $closeData, '--error-file', (Join-Path $runRoot 'close-error.txt')) 120
    Assert ($running.WaitForExit(5000)) 'with --close-app the running Poise is asked to quit, and exits by itself'
    Assert ($running.ExitCode -eq 0) 'it exited normally: it was asked, not ended'
    Assert (Wait-Installed $target 1) 'Poise is started again after the install'
    $after = $null; for ($i = 0; $i -lt 40; $i++) { try { $after = Ask-Installed $target $closeData 'status'; if ($after.ok) { break } } catch { Start-Sleep -Milliseconds 250 } }
    Assert ($after.ok -and $after.pending -eq 0 -and ($after.switches | Where-Object Id -eq 'keepAwake').state.Value.On -eq $false) 'what Poise had changed was restored before it closed'
    Assert (@(Get-ChildItem -LiteralPath $runRoot -Filter 'installed.backup-*.zip').Count -eq 1) 'the upgrade kept one backup of the previous installation'
    # --no-launch: closed, installed, and not started again.
    Run-Exe $installer @('--quiet', '--isolated', '--close-app', '--no-launch', '--target', $target, '--data-dir', $closeData, '--error-file', (Join-Path $runRoot 'nolaunch-error.txt')) 120
    Assert (Wait-Installed $target 0 5) 'with --no-launch Poise is closed and not started again'
    # Uninstalling while it runs: asked to close first, then removed, and nothing is started.
    $running = Start-Installed $target $closeData
    Run-Exe $installer @('--quiet', '--isolated', '--uninstall', '--close-app', '--target', $target, '--data-dir', $closeData, '--error-file', (Join-Path $runRoot 'close-uninstall-error.txt')) 120
    Assert ($running.WaitForExit(5000) -and -not (Test-Path -LiteralPath (Join-Path $target 'Poise.exe')) -and @(Get-Installed $target).Count -eq 0) 'uninstall with --close-app closes Poise, removes it, and starts nothing'
    Assert (Test-Path -LiteralPath (Join-Path $closeData 'preferences.json')) 'user data is kept by install and uninstall'
    # The installer's window: every stage, in each theme, through the same view checks as the app.
    $setupShots = Join-Path $runRoot 'setup-screenshots'
    Run-Exe $installer @('--smoke', $setupShots, '--error-file', (Join-Path $runRoot 'setup-smoke-error.txt')) 120 -Allowed @(0, 1)
    $setupSmoke = Get-Content -LiteralPath (Join-Path $setupShots 'setup-smoke.json') -Raw | ConvertFrom-Json
    Assert ($setupSmoke.ok) ('the installer window passes the view checks in every theme: ' + ($setupSmoke.problems -join '; '))
    foreach ($theme in @('Dark', 'Light', 'Contrast')) { foreach ($shot in @('setup-install-ready.png', 'setup-install-running.png', 'setup-install-working.png', 'setup-install-done.png', 'setup-install-failed.png', 'setup-uninstall-ready.png')) { Assert (Test-Path -LiteralPath (Join-Path (Join-Path $setupShots $theme) $shot)) "installer screenshot $theme/$shot" } }
    $results | Set-Content -LiteralPath (Join-Path $runRoot 'results.txt') -Encoding UTF8
    $results
    "Evidence: $runRoot"
}
finally {
    if ($hostProcess -and -not $hostProcess.HasExited) {
        try { [void](Command 'restore'); [void](Command 'quit'); [void]$hostProcess.WaitForExit(10000) } catch { Write-Warning 'Owned test host may still be running. Restore its changes before closing it.' }
    }
}
