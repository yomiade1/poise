[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$runRoot = Join-Path $project ('artifacts/validation/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force $runRoot | Out-Null
$exe = Join-Path $project 'artifacts/Poise/Poise.exe'
$installer = Join-Path $project 'artifacts/Poise-installer/Poise-Setup.exe'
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
try {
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
    $results | Set-Content -LiteralPath (Join-Path $runRoot 'results.txt') -Encoding UTF8
    $results
    "Evidence: $runRoot"
}
finally {
    if ($hostProcess -and -not $hostProcess.HasExited) {
        try { [void](Command 'restore'); [void](Command 'quit'); [void]$hostProcess.WaitForExit(10000) } catch { Write-Warning 'Owned test host may still be running. Restore its changes before closing it.' }
    }
}
