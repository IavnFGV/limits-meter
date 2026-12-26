# Installs the program, updates it to the next build and removes it, for real. Only for a disposable Windows.
# Nothing is stopped except what this script started.
param([string]$SetupPath, [string]$NextSetup)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (-not $SetupPath) { $SetupPath = "$root\dist\*-setup.exe" }
if (-not $NextSetup) { $NextSetup = "$root\dist\next\*-setup.exe" }
$setup = (Get-Item $SetupPath).FullName
$next = (Get-Item $NextSetup).FullName
function Get-Version($file) { [IO.Path]::GetFileName($file) -replace '^LimitsMeter-(.+)-win-x64-setup\.exe$', '$1' }
if ((Get-Version $setup) -eq (Get-Version $next)) { throw 'Two different builds are required' }
if (Test-Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{B4C5A0D7-52A4-4B7E-8B5D-1B7D0F1C6E92}_is1') { throw 'The program is installed on this computer. The test would replace it.' }
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Get-ItemProperty $runKey -Name LimitsMeter -ErrorAction SilentlyContinue) { throw 'Autostart is already taken.' }
$work = Join-Path ([IO.Path]::GetTempPath()) ('limits-meter-' + [guid]::NewGuid().ToString('N'))
$app = Join-Path $work ((-join [char[]](0x41F, 0x440, 0x43E, 0x432, 0x435, 0x440, 0x43A, 0x430)) + ' 1') # A Russian name with a space.
$exe = "$app\app\LimitsMeter.exe"
$snapshot = "$work\running.txt"
$oldData = $env:LOCALAPPDATA
$env:LOCALAPPDATA = "$work\data"
$demoData = "$env:LOCALAPPDATA\LimitsMeter\demo"
$window = $worker = $null
# With the UTF-8 code page Windows PowerShell starts the input of every program with a byte order mark.
[Console]::InputEncoding = New-Object Text.UTF8Encoding($false)

function Check($Condition, $What) { if (-not $Condition) { throw "FAILED: $What" }; Write-Host "ok  $What" }
function Run($File, $Arguments) {
    # Not -Wait: it would also wait for the widget that the installer starts.
    $process = Start-Process $File -ArgumentList $Arguments -PassThru
    $null = $process.Handle # Without it the exit code is lost.
    if (-not $process.WaitForExit(180000)) { throw "$File does not finish" }
    $process.ExitCode
}
function Install($File, $More = @()) { Run $File (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', "/LOG=`"$work\setup.log`"", "/DIR=`"$app`"") + $More) }
function Guard($More = @()) {
    Run 'powershell.exe' (@('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$app\installer\processes.ps1`"", '-Root', "`"$app`"", '-Snapshot', "`"$snapshot`"") + $More)
}
function Wait-Window($Process, $What) {
    foreach ($i in 1..80) { $Process.Refresh(); if ($Process.HasExited -or $Process.MainWindowHandle -ne [IntPtr]::Zero) { break }; Start-Sleep -Milliseconds 500 }
    Check (-not $Process.HasExited -and $Process.MainWindowHandle -ne [IntPtr]::Zero) $What
}
function Start-Widget { $process = Start-Process $exe '--demo' -PassThru; $null = $process.Handle; Wait-Window $process 'the widget is on the screen'; $process }
# No journal yet means that nothing has happened.
function Find-Event($Folder, $Pattern) { (Test-Path "$Folder\events.jsonl") -and [bool](Select-String -Path "$Folder\events.jsonl" -Pattern $Pattern -Quiet) }
function Read-Worker { $line = $worker.StandardOutput.ReadLineAsync(); if (-not $line.Wait(60000)) { throw 'The updater did not answer' }; $line.Result }

[void](New-Item "$demoData\updates" -ItemType Directory -Force)
try {
    Check ((Install $setup '/TASKS=autostart') -eq 0) 'installs silently'
    Check ((Get-Item $exe).VersionInfo.ProductVersion.StartsWith((Get-Version $setup))) 'the version is right'
    Check ((Get-ItemProperty $runKey).LimitsMeter -eq "`"$exe`"") 'it will start together with Windows'
    Check ((Run $exe @('--check', "`"$work\accounts.txt`"")) -eq 0 -and @(Get-Content "$work\accounts.txt").Count -eq 3) 'it can ask every service'
    Get-Content "$work\accounts.txt" | Out-Host

    # A usual start, not the demo. Another account is on the card, so the first question is asked before the window is there.
    $real = "$env:LOCALAPPDATA\LimitsMeter"
    '{"Introduced":true,"PastaOffered":true,"Accounts":[{"Service":"Codex","Id":"","Name":"a"},{"Service":"Codex","Id":"0000000a","Name":"b","OnCard":true}]}' | Set-Content "$real\settings.json" -Encoding ASCII
    $window = Start-Process $exe -PassThru
    $null = $window.Handle
    Wait-Window $window 'the widget starts with another account on its card'
    Check (-not $window.WaitForExit(15000)) 'and stays after the first answers'
    Check (-not (Find-Event $real '"operation":"(crash|window)"')) 'without an error in the journal'
    Check ($window.CloseMainWindow() -and $window.WaitForExit(15000)) 'it closes by itself'
    foreach ($line in 'start', 'state', 'place', 'ready', 'exit') { Check (Find-Event $real "`"operation`":`"$line`"") "the journal tells: $line" }
    Check (-not (Find-Event $real '0000000a|settings\.json')) 'and names no account and no file'

    '{"CodexName":"mine","Size":150}' | Set-Content "$demoData\settings.json" -Encoding ASCII
    'old' | Set-Content "$app\app\old-module.dll"
    $window = Start-Widget
    Check ((Install $next) -ne 0) 'a silent update refuses while the widget runs'
    Check (-not $window.HasExited -and (Test-Path "$app\app\old-module.dll")) 'and changes nothing'
    Check ((Guard) -eq 64) 'the running widget is found'
    $seen = Get-Content $snapshot -Encoding UTF8
    [IO.File]::WriteAllLines($snapshot, [string[]]@('something else'))
    Check ((Guard '-Stop') -eq 64 -and -not $window.HasExited) 'nothing is stopped when the list has changed'
    [IO.File]::WriteAllLines($snapshot, [string[]]@($seen))
    Check ((Guard '-Stop') -eq 0 -and $window.WaitForExit(1000) -and $window.ExitCode -eq 0) 'after consent the widget leaves by itself'

    # A second start: the running widget comes forward. When it hangs, the second one says so.
    Add-Type -Namespace Test -Name Nt -MemberDefinition '[DllImport("ntdll.dll")] public static extern int NtSuspendProcess(IntPtr h); [DllImport("ntdll.dll")] public static extern int NtResumeProcess(IntPtr h);'
    $window = Start-Widget
    Check ((Run $exe '--demo') -eq 0 -and -not (Find-Event $real 'NotResponding')) 'a second start calls the running widget'
    [void][Test.Nt]::NtSuspendProcess($window.Handle)
    try {
        $second = Start-Process $exe '--demo' -PassThru
        $null = $second.Handle
        Wait-Window $second 'a second start speaks when the widget hangs'
        Check (Find-Event $real 'NotResponding') 'and writes it to the journal'
    }
    finally {
        if ($second -and -not $second.HasExited) { $second.Kill() }
        [void][Test.Nt]::NtResumeProcess($window.Handle)
    }
    Check ($window.CloseMainWindow() -and $window.WaitForExit(15000)) 'the widget goes on and closes'

    # The way of the button in the updates window, without downloading.
    $window = Start-Widget
    $file = "$work\update.exe"
    Copy-Item -LiteralPath $next -Destination $file
    $digest = [Security.Cryptography.SHA256]::Create()
    $id = [BitConverter]::ToString($digest.ComputeHash([Text.Encoding]::UTF8.GetBytes($app.ToUpperInvariant()))).Replace('-', '')
    $receipt = "$demoData\updates\result-$id.txt"
    $start = New-Object Diagnostics.ProcessStartInfo "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
    $start.Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$app\installer\update.ps1`""
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $start.RedirectStandardInput = $start.RedirectStandardOutput = $true
    $values = @{ FILE = $file; HASH = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash; ROOT = $app; PARENT = "$($window.Id)"; PARENT_EXE = $exe
        RECEIPT = $receipt; TAG = "v$(Get-Version $next)"; DEMO = '1'; EXTRA = "/PROGRESS=`"$work\percent.txt`" /LOG=`"$work\update.log`"" }
    foreach ($name in $values.Keys) { $start.EnvironmentVariables["APP_UPDATE_$name"] = $values[$name] }
    $worker = [Diagnostics.Process]::Start($start)
    Check ((Read-Worker) -eq 'READY') 'the updater has checked the installer'
    $worker.StandardInput.WriteLine('GO')
    Check ((Read-Worker) -eq 'GO') 'the updater remembers what it is doing'
    $worker.StandardInput.WriteLine('EXIT')
    $worker.StandardInput.Close()
    Start-Sleep 1
    Check (-not $worker.HasExited -and (Test-Path "$app\app\old-module.dll")) 'it waits for the widget to leave'
    $oldId = $window.Id
    Check ($window.CloseMainWindow() -and $window.WaitForExit(15000)) 'the widget closes'
    # Nobody sees the installer: how far it has come is in a file, for the picture of the widget.
    $percents = @()
    $seen = $false
    $deadline = (Get-Date).AddSeconds(180)
    while (-not $worker.HasExited -and (Get-Date) -lt $deadline) {
        try { $percents += [IO.File]::ReadAllText("$work\percent.txt") } catch { }
        if (Get-Process -Name 'update*' -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero -and $_.MainWindowTitle }) { $seen = $true }
        Start-Sleep -Milliseconds 50
    }
    Check ($worker.HasExited) 'the update finishes'
    Check (-not $seen) 'the window of the installer is not seen'
    $steps = @($percents | Where-Object { $_ } | Select-Object -Unique)
    Check ($steps.Count -gt 3 -and $steps[-1] -eq '100') "it tells how far it has come: $($steps.Count) steps"
    Check (Select-String -LiteralPath "$work\update.log" -Pattern 'Installation process succeeded' -Quiet) 'it keeps its log for a report'
    foreach ($i in 1..80) {
        $new = Get-CimInstance Win32_Process -Filter "Name='LimitsMeter.exe'" | Where-Object { $_.ExecutablePath -eq $exe -and $_.ProcessId -ne $oldId } | Select-Object -First 1
        if ($new) { break }
        Start-Sleep -Milliseconds 500
    }
    Check ($new -and $new.CommandLine -match '--updated --demo') 'the new widget is started'
    $window = Get-Process -Id $new.ProcessId
    $null = $window.Handle
    Wait-Window $window 'and it is on the screen'
    Check ((Get-Item $exe).VersionInfo.ProductVersion.StartsWith((Get-Version $next))) 'it is the next build'
    Check (-not (Test-Path -LiteralPath $receipt)) 'it has read how the update ended'
    Check (-not (Test-Path "$app\app\old-module.dll")) 'files of the old version are gone'
    Check ((Get-Content "$demoData\settings.json" -Raw) -match 'mine') 'settings are kept'
    Check ((Get-ItemProperty $runKey).LimitsMeter -eq "`"$exe`"") 'the choice about Windows start is kept'
    Check ($window.CloseMainWindow() -and $window.WaitForExit(15000)) 'it closes'

    Check ((Run "$app\unins000.exe" @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')) -eq 0) 'uninstalls'
    foreach ($i in 1..40) { if (-not (Test-Path $app)) { break }; Start-Sleep -Milliseconds 500 }
    Check (-not (Test-Path $exe)) 'the files are gone'
    Check (-not (Get-ItemProperty $runKey -Name LimitsMeter -ErrorAction SilentlyContinue)) 'Windows does not start it any more'
    Check (Test-Path "$demoData\settings.json") 'settings stay'
}
catch {
    Get-Content "$work\setup.log" -Tail 40 -ErrorAction SilentlyContinue | Out-Host
    Get-Content "$demoData\events.jsonl" -Tail 10 -ErrorAction SilentlyContinue | Out-Host
    throw
}
finally {
    if ($worker -and -not $worker.HasExited) { try { $worker.StandardInput.Close() } catch { } }
    if ($window -and -not $window.HasExited) { $window.Kill() }
    $env:LOCALAPPDATA = $oldData
}
