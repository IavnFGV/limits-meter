# Installs, updates and removes the program for real. Only for a disposable Windows: it starts and closes Rainmeter.
param([string]$SetupPath)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$setup = if ($SetupPath) { (Get-Item -LiteralPath $SetupPath).FullName } else { (Get-Item "$root\dist\*-setup.exe").FullName }
if (Get-Process Rainmeter -ErrorAction SilentlyContinue) { throw 'Rainmeter is running. This test is for a disposable Windows only.' }
if (Test-Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{B4C5A0D7-52A4-4B7E-8B5D-1B7D0F1C6E92}_is1') { throw 'The program is installed on this computer.' }
$work = Join-Path ([IO.Path]::GetTempPath()) ('limits-meter-' + [guid]::NewGuid().ToString('N'))
$app = Join-Path $work ((-join [char[]](0x41F, 0x440, 0x43E, 0x432, 0x435, 0x440, 0x43A, 0x430)) + ' 1') # A Russian name with a space.
$engine = "$app\Rainmeter\Rainmeter.exe"
$skin = "$app\Rainmeter\Skins\LimitsMeter"
[void](New-Item $work -ItemType Directory)
function Check($Condition, $What) { if (-not $Condition) { throw "FAILED: $What" }; Write-Host "ok  $What" }
function Run($File, $Arguments) {
    # Not -Wait: it would also wait for Rainmeter, which keeps running.
    $process = Start-Process $File -ArgumentList $Arguments -PassThru
    $null = $process.Handle # Without it the exit code is lost.
    if (-not $process.WaitForExit(120000)) { throw "$File does not finish" }
    $process.ExitCode
}
function Install { Run $setup @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', "/LOG=`"$work\setup.log`"", "/DIR=`"$app`"") }
function Test-Window {
    # The skin is really open: Rainmeter has a window for it.
    Add-Type -ErrorAction SilentlyContinue @'
using System; using System.Text; using System.Runtime.InteropServices;
public static class Skins {
    delegate bool P(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    public static bool Open(string path) {
        bool found = false;
        EnumWindows((h, l) => { var s = new StringBuilder(1000); GetWindowText(h, s, 1000); if (string.Equals(s.ToString(), path, StringComparison.OrdinalIgnoreCase)) found = true; return true; }, IntPtr.Zero);
        return found;
    }
}
'@
    foreach ($i in 1..30) { if ([Skins]::Open("$skin\SteamMeter.ini")) { return $true }; Start-Sleep -Milliseconds 500 }
    return $false
}
try {
    Check ((Install) -eq 0) 'installs silently'
    Check (Test-Path $engine) 'Rainmeter is in the chosen folder'
    Check (@(Get-Process Rainmeter | Where-Object Path -EQ $engine).Count -eq 1) 'Rainmeter runs from there'
    Check (Test-Window) 'the widget is open'
    $version = [IO.Path]::GetFileName($setup) -replace '^LimitsMeter-(.+)-setup\.exe$', '$1'
    Check ((Get-Content "$skin\@Resources\version.txt") -eq $version) 'the version is right'

    Add-Content "$skin\@Resources\SteamSettings.inc" '; my mark'
    Set-Content "$skin\SteamMeter.ini" 'broken'
    Check ((Install) -eq 0) 'installs over a running one'
    Check ((Get-Content "$skin\@Resources\SteamSettings.inc" -Raw) -match 'my mark') 'settings are kept'
    Check ((Get-Content "$skin\SteamMeter.ini" -Raw) -notmatch 'broken') 'program files are replaced'
    Check (Test-Window) 'the widget is open after the update'

    Check ((Run "$app\unins000.exe" @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')) -eq 0) 'uninstalls'
    foreach ($i in 1..20) { if (-not (Test-Path $app)) { break }; Start-Sleep -Milliseconds 500 }
    Check (-not (Get-Process Rainmeter -ErrorAction SilentlyContinue)) 'its Rainmeter is closed'
    Check (-not (Test-Path $engine) -and -not (Test-Path $skin)) 'the files are gone'
    Check ((Get-Content "$env:LOCALAPPDATA\LimitsMeter\SteamSettings.inc" -Raw) -match 'my mark') 'settings stay aside'
}
catch { Get-Content "$work\setup.log" -Tail 60 -ErrorAction SilentlyContinue | Out-Host; throw }
