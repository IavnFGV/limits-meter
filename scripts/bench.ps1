<#
Starts a second widget beside the usual one to repeat a failure from a report: with its own settings and with programs that only pretend to be codex, claude and agy.
The sign-ins, the history and the settings of the usual widget are not touched. How to read a report: docs/bench.md.

  scripts\bench.ps1 -Claude hang -Codex ok -DelayMs 3000
#>
param(
    [ValidateSet('ok', 'login', 'error', 'hang', 'spends', 'unknown-account', 'bad-account', 'missing')][string]$Codex = 'ok',
    [ValidateSet('ok', 'login', 'error', 'hang', 'spends', 'unknown-account', 'bad-account', 'no-limits', 'no-question', 'mute', 'heavy', 'missing')][string]$Claude = 'ok',
    [ValidateSet('ok', 'login', 'error', 'hang', 'spends', 'old', 'missing')][string]$Antigravity = 'ok',
    [int]$DelayMs = 0, # Before every answer.
    [int]$CodexDelayMs = -1, [int]$ClaudeDelayMs = -1, [int]$AntigravityDelayMs = -1, # -1: as DelayMs.
    [string]$Folder = "$env:TEMP\limits-meter-bench", # Its settings.json is the one to edit.
    [string]$Configuration = 'Release',
    [string[]]$Arguments = @(),
    [switch]$New # Starts from an empty folder.
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = "$root\src\LimitsMeter.App\bin\$Configuration\net8.0-windows\LimitsMeter.exe"
$fake = "$root\src\FakeCli\bin\$Configuration\net8.0\FakeCli.exe"
foreach ($file in $exe, $fake) { if (-not (Test-Path $file)) { throw "Build it first: dotnet build src\LimitsMeter.Tests -c $Configuration. Not found: $file" } }

$mark = "$Folder\bench.txt" # Only a folder made here is ever emptied.
if ((Test-Path $Folder) -and -not (Test-Path $mark) -and (Get-ChildItem $Folder -Force)) { throw "This folder is not empty and is not a bench: $Folder" }
if ($New -and (Test-Path $mark)) { Remove-Item $Folder -Recurse -Force }
foreach ($name in 'data', 'home', 'bin', 'board') { [void](New-Item "$Folder\$name" -ItemType Directory -Force) }
Set-Content $mark 'Limits Meter bench' -Encoding ASCII
# Without the key: Ctrl+Alt+L belongs to the usual widget.
if (-not (Test-Path "$Folder\data\settings.json")) { '{ "Introduced": true, "PastaOffered": true, "AntigravityShown": true, "PeekKey": "" }' | Set-Content "$Folder\data\settings.json" -Encoding ASCII }

$start = New-Object Diagnostics.ProcessStartInfo $exe, ($Arguments -join ' ')
$start.UseShellExecute = $false
$start.WorkingDirectory = $Folder
$set = $start.EnvironmentVariables
foreach ($name in 'CODEX_HOME', 'CLAUDE_CONFIG_DIR', 'ANTHROPIC_API_KEY', 'FAKE_CALLS', 'FAKE_MODE') { $set.Remove($name) }
foreach ($one in @(@('codex', $Codex, $CodexDelayMs), @('claude', $Claude, $ClaudeDelayMs), @('agy', $Antigravity, $AntigravityDelayMs))) {
    $name, $mode, $delay = $one
    $shim = "$Folder\bin\$name.cmd"
    if ($mode -eq 'missing') { if (Test-Path $shim) { Remove-Item $shim } }
    else { [IO.File]::WriteAllText($shim, "@set FAKE_NAME=$name`r`n@`"$fake`" %*`r`n", [Text.Encoding]::Default) }
    $set["FAKE_MODE_$name"] = $mode
    $set["FAKE_DELAY_$name"] = "$(if ($delay -ge 0) { $delay } else { $DelayMs })"
}
$set['LIMITS_METER_DATA'] = "$Folder\data"
$set['LIMITS_METER_HOME'] = "$Folder\home"
$set['LIMITS_METER_BOARD'] = "$Folder\board"
foreach ($name in 'USERPROFILE', 'APPDATA', 'LOCALAPPDATA') { $set[$name] = "$Folder\home" } # The programs are looked for there too.
$set['PATH'] = "$Folder\bin;$env:SystemRoot\System32"
$process = [Diagnostics.Process]::Start($start)
Write-Output "Started: $($process.Id). Settings and journal: $Folder\data"
