[CmdletBinding()]
param([string]$Exe, [string]$Output, [string]$Installer, [string]$Architecture, [switch]$Locale)
# Runs the published app's UI smoke walk (every view of the flyout and Settings, in each theme and layout,
# with the checks listed in VALIDATION.md) and fails unless it exits 0 and writes smoke-result.json. Needs a desktop session.
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $Exe) { $Exe = Join-Path $project 'artifacts/Poise/Poise.exe' }
$Exe = (Resolve-Path -LiteralPath $Exe).Path
if (-not $Installer) { $Installer = Join-Path (Split-Path -Parent (Split-Path -Parent $Exe)) 'Poise-installer/Poise-Setup.exe' }
if (-not $Output) { $Output = Join-Path $project ('artifacts/smoke/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
$data = Join-Path $Output 'data'
$shots = Join-Path $Output 'screenshots'
New-Item -ItemType Directory -Force $Output | Out-Null
$p = Start-Process -FilePath $Exe -ArgumentList @('--data-dir', ('"' + $data + '"'), '--smoke', ('"' + $shots + '"')) -PassThru
$null = $p.Handle # Keeps the exit code readable after the process ends.
$finished = $p.WaitForExit(480000)
if (-not $finished) { $p.Kill(); [void]$p.WaitForExit(10000) }
$log = Join-Path $data 'logs/poise.log'
if (Test-Path -LiteralPath $log) { '--- poise.log ---'; Get-Content -LiteralPath $log; '--- end of log ---' }
if (-not $finished) { throw 'The smoke walk did not finish within eight minutes.' }
if ($p.ExitCode -ne 0) { throw "The smoke walk failed with exit code $($p.ExitCode). See the log above." }
$resultPath = Join-Path $data 'smoke-result.json'
if (-not (Test-Path -LiteralPath $resultPath)) { throw 'The smoke walk exited 0 but wrote no smoke-result.json.' }
$result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
if (-not $result.ok) { throw 'smoke-result.json does not report ok.' }
# -Architecture X64 or Arm64: the walk must have run as that kind of process, not emulated.
if ($Architecture -and $result.architecture -ne $Architecture) { throw "The smoke walk ran as $($result.architecture), not $Architecture." }
foreach ($name in @('main.png', 'main-all.png', 'backdrop.png', 'settings.png', 'general.png', 'welcome.png', 'about.png', 'taskbar-tray.png', 'feedback-confirmation.png', 'feedback-countdown.png', 'feedback-problem.png', 'keyboard-lock-progress.png', 'tray/attention-dark-16.png', 'feedback-consent.png', 'settings-links.png')) {
    if (-not (Test-Path -LiteralPath (Join-Path $shots $name))) { throw "Missing screenshot: $name" }
}
foreach ($theme in @('Dark', 'Light', 'Contrast')) {
    $count = @(Get-ChildItem -LiteralPath (Join-Path $shots $theme) -Filter *.png -ErrorAction SilentlyContinue).Count
    if ($count -lt 9) { throw "Expected at least 9 screenshots for the $theme theme, found $count" }
    foreach ($name in @('feedback-confirmation.png', 'feedback-countdown.png', 'feedback-problem.png', 'feedback-consent.png', 'feedback-consent-waiting.png', 'keyboard-lock.png', 'tray-menu.png', 'settings-scenes.png', 'settings-recovery.png')) {
        if (-not (Test-Path -LiteralPath (Join-Path (Join-Path $shots $theme) $name))) { throw "Missing $theme screenshot: $name" }
    }
}
# The installer's window, in every stage and theme, through the same view checks. Installs nothing.
$setupShots = Join-Path $shots 'setup'
$s = Start-Process -FilePath $Installer -ArgumentList @('--smoke', ('"' + $setupShots + '"'), '--error-file', ('"' + (Join-Path $Output 'setup-smoke-error.txt') + '"')) -PassThru
$null = $s.Handle
if (-not $s.WaitForExit(120000)) { $s.Kill(); throw 'The installer window check did not finish within two minutes.' }
$setupResult = Join-Path $setupShots 'setup-smoke.json'
if (-not (Test-Path -LiteralPath $setupResult)) { throw "The installer window check wrote no result (exit code $($s.ExitCode))." }
$setup = Get-Content -LiteralPath $setupResult -Raw | ConvertFrom-Json
if (-not $setup.ok -or $s.ExitCode -ne 0) { throw ('The installer window failed its view checks: ' + ($setup.problems -join '; ')) }
foreach ($theme in @('Dark', 'Light', 'Contrast')) {
    foreach ($name in @('setup-install-ready.png', 'setup-install-running.png', 'setup-install-working.png', 'setup-install-done.png', 'setup-install-failed.png', 'setup-uninstall-ready.png', 'setup-uninstall-done.png')) {
        if (-not (Test-Path -LiteralPath (Join-Path (Join-Path $setupShots $theme) $name))) { throw "Missing installer screenshot: $theme/$name" }
    }
}
if ($Locale) {
# The locale walk: every view again with pseudo-localized text (longer, accented, bracketed), then right to
# left. It fails on text that is not from the string resources and on text that is cut off (docs/LOCALIZATION.md).
$localeData = Join-Path $Output 'locale-data'
$localeShots = Join-Path $shots 'locale'
$l = Start-Process -FilePath $Exe -ArgumentList @('--data-dir', ('"' + $localeData + '"'), '--smoke-locale', ('"' + $localeShots + '"')) -PassThru
$null = $l.Handle
$localeFinished = $l.WaitForExit(420000)
if (-not $localeFinished) { $l.Kill(); [void]$l.WaitForExit(10000) }
$localeProblems = Join-Path $localeShots 'locale-problems.txt'
if (Test-Path -LiteralPath $localeProblems) { '--- locale-problems.txt ---'; Get-Content -LiteralPath $localeProblems; '--- end ---' }
if (-not $localeFinished) { throw 'The locale walk did not finish within seven minutes.' }
if ($l.ExitCode -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $localeData 'locale-result.json'))) {
    $localeLog = Join-Path $localeData 'logs/poise.log'
    if (Test-Path -LiteralPath $localeLog) { Get-Content -LiteralPath $localeLog -Tail 30 }
    throw "The locale walk failed with exit code $($l.ExitCode). Its findings are above."
}
$localeResult = Get-Content -LiteralPath (Join-Path $localeData 'locale-result.json') -Raw | ConvertFrom-Json
foreach ($name in @('pseudo/flyout-list.png', 'pseudo/settings-general-900.png', 'pseudo/settings-scenes-480.png', 'pseudo/feedback-consent.png', 'rtl/flyout-list.png', 'rtl/settings-general-900.png', 'rtl/feedback-consent.png')) {
    if (-not (Test-Path -LiteralPath (Join-Path $localeShots $name))) { throw "Missing locale screenshot: $name" }
}
# The installer's window the same way: pseudo-localized, then right to left as well.
foreach ($pass in @(@('setup-pseudo', '--pseudo'), @('setup-rtl', '--pseudo', '--rtl'))) {
    $passShots = Join-Path $shots $pass[0]
    $passArgs = @('--smoke', ('"' + $passShots + '"'), '--error-file', ('"' + (Join-Path $Output ($pass[0] + '-error.txt')) + '"')) + $pass[1..($pass.Length - 1)]
    $q = Start-Process -FilePath $Installer -ArgumentList $passArgs -PassThru
    $null = $q.Handle
    if (-not $q.WaitForExit(120000)) { $q.Kill(); throw "The installer window check ($($pass[0])) did not finish." }
    $passResult = Join-Path $passShots 'setup-smoke.json'
    if (-not (Test-Path -LiteralPath $passResult)) { throw "The installer window check ($($pass[0])) wrote no result." }
    $passed = Get-Content -LiteralPath $passResult -Raw | ConvertFrom-Json
    if (-not $passed.ok -or $q.ExitCode -ne 0) { throw ("The installer window ($($pass[0])) failed: " + ($passed.problems -join '; ')) }
}
"PASS locale walk: $($localeResult.views) views pseudo-localized and right to left; installer window likewise"
}
"PASS installer window: $($setup.windows) windows, $($setup.controls) controls checked, $($setup.architecture)"
"PASS UI smoke walk ($($result.architecture)): $($result.switches) switches; link guard on the real keyboard lock: $($result.linkGuard); tray menu keyboard: $($result.trayMenuKeyboard); consent card keyboard: $($result.consentKeyboard); kept apps: $($result.keptApps)"
"Evidence: $Output"
