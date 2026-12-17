$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$usage = Join-Path $root 'LimitsMeter\@Resources\SteamUsage.ps1'
$toast = Join-Path $root 'LimitsMeter\@Resources\SteamToast.ps1'
. $usage
function Assert-Equal($Expected, $Actual) { if ($Expected -cne $Actual) { throw "Expected [$Expected], got [$Actual]" } }
function Get-Fields($Row) { $f = $Row -split "`t"; ($f[0..4] + $f[6]) -join ' ' }

# Parsing
$now = [DateTime]'2026-12-17T19:00:00'
function Epoch($Text) { [string](New-Object DateTimeOffset ([DateTime]$Text)).ToUnixTimeSeconds() }
Assert-Equal (Epoch '2026-12-17T21:50:00') (ConvertTo-Epoch 'Dec 17, 9:50pm' $now)
Assert-Equal (Epoch '2026-12-22T21:00:00') (ConvertTo-Epoch 'Dec 22, 9pm' $now)
Assert-Equal (Epoch '2027-01-02T09:00:00') (ConvertTo-Epoch 'Jan 2 at 9am' $now)
Assert-Equal (Epoch '2026-12-18T01:30:00') (ConvertTo-Epoch '1:30am' $now)
Assert-Equal '-' (ConvertTo-Epoch 'soon' $now)
$text = "Plan`n`nCurrent session: 18% used $([char]0xB7) 2h of 5h $([char]0xB7) resets Dec 17, 9:50pm (Europe/Kyiv)`nCurrent week (all models): 50.5% used $([char]0xB7) resets Dec 22, 9pm (Europe/Kyiv)`nCurrent week (Opus): 99% used"
Assert-Equal "claude 49.5 $(Epoch '2026-12-22T21:00:00') 82 $(Epoch '2026-12-17T21:50:00') ok" (Get-Fields (ConvertFrom-ClaudeUsage $text $now))
Assert-Equal $null (ConvertFrom-ClaudeUsage 'Nothing about limits' $now)
# Weekly may come first, and some plans have no 5h window.
$limits = '{"primary":{"usedPercent":45,"windowDurationMins":10080,"resetsAt":1798059660},"secondary":null}' | ConvertFrom-Json
Assert-Equal 'codex 55 1798059660 - - ok' (Get-Fields (ConvertFrom-CodexLimits $limits))

# The whole script with stand-ins for both programs
$work = Join-Path $env:TEMP ('limits-meter-test-' + [guid]::NewGuid().ToString('N'))
[void](New-Item "$work\bin" -ItemType Directory)
$before = $env:Path, $env:LOCALAPPDATA, $env:USERPROFILE, $env:APPDATA
try {
    Add-Type -OutputType ConsoleApplication -OutputAssembly "$work\bin\fake.exe" -TypeDefinition @'
using System; using System.IO;
public static class Fake {
    public static int Main(string[] a) {
        string mode = Environment.GetEnvironmentVariable("FAKE_MODE");
        if (a[0] == "app-server") {
            string line;
            while ((line = Console.ReadLine()) != null) {
                if (line.StartsWith("{\"id\":1,")) Console.WriteLine("{\"id\":1,\"result\":{}}");
                if (line.StartsWith("{\"id\":2,")) Console.WriteLine(mode == "login"
                    ? "{\"id\":2,\"error\":{\"code\":-32600,\"message\":\"codex account authentication required\"}}"
                    : "{\"method\":\"note\"}\n{\"id\":2,\"result\":{\"rateLimits\":{\"primary\":{\"usedPercent\":100,\"windowDurationMins\":300,\"resetsAt\":1797534079},\"secondary\":{\"usedPercent\":45,\"windowDurationMins\":10080,\"resetsAt\":1798059660}}}}");
            }
            return 0;
        }
        if (a[0] == "auth") { Console.WriteLine("{\"loggedIn\":" + (mode == "login" ? "false" : "true") + "}"); return 0; }
        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "calls.txt"), "x");
        if (a[0] != "-p" || a[1] != "/usage" || Array.IndexOf(a, "--max-budget-usd") < 0) return 7;
        if (mode == "login") Console.WriteLine("{\"is_error\":true,\"num_turns\":0,\"total_cost_usd\":0,\"result\":\"Not logged in\"}");
        else if (mode == "spends") Console.WriteLine("{\"num_turns\":1,\"total_cost_usd\":0.1,\"result\":\"What is usage?\"}");
        else Console.WriteLine("{\"num_turns\":0,\"total_cost_usd\":0,\"result\":\"Current session: 10% used\\nCurrent week (all models): 20% used\"}");
        return 0;
    }
}
'@
    Copy-Item "$work\bin\fake.exe" "$work\bin\codex.exe"
    Copy-Item "$work\bin\fake.exe" "$work\bin\claude.exe"
    $powershell = Join-Path $PSHOME 'powershell.exe'
    $env:LOCALAPPDATA = "$work\data"; $env:USERPROFILE = "$work\user"; $env:APPDATA = "$work\roaming"
    function Read-Usage($Mode) {
        $env:FAKE_MODE = $Mode
        $rows = @(& $powershell -NoProfile -ExecutionPolicy Bypass -File $usage)
        Assert-Equal 'OK' $rows[0]
        Get-Fields $rows[1]; Get-Fields $rows[2]
    }
    $env:Path = "$work\bin;$env:SystemRoot\System32"
    $rows = Read-Usage 'good'
    Assert-Equal 'codex 55 1798059660 0 1797534079 ok' $rows[0]
    Assert-Equal 'claude 80 - 90 - ok' $rows[1]
    $rows = Read-Usage 'login'
    Assert-Equal 'codex - - - - login' $rows[0]
    Assert-Equal 'claude - - - - login' $rows[1]
    $null = Read-Usage 'spends'
    $calls = (Get-Item "$work\bin\calls.txt").Length
    Assert-Equal 'claude - - - - old' (Read-Usage 'spends')[1]
    Assert-Equal $calls (Get-Item "$work\bin\calls.txt").Length # Not asked again, so nothing more is spent.
    $env:Path = "$env:SystemRoot\System32"
    $rows = Read-Usage 'good'
    Assert-Equal 'codex - - - - missing' $rows[0]
    Assert-Equal 'claude - - - - missing' $rows[1]
}
finally {
    $env:Path, $env:LOCALAPPDATA, $env:USERPROFILE, $env:APPDATA = $before
    $env:FAKE_MODE = $null
    Remove-Item -LiteralPath $work -Recurse -Force
}

$alerts = @(& $toast -Alerts 'codex:weekly:10.000000,claude:short:7.5,claude:short:15,codex:weekly:10' -ValidateOnly)
Assert-Equal 2 $alerts.Count
Assert-Equal 'Codex - Weekly quota low: 10% left' $alerts[0]
Assert-Equal 'Claude - 5h quota low: 7.5% left' $alerts[1]

. (Join-Path $root 'LimitsMeter\@Resources\Updates.ps1') -Functions
Assert-Equal 12 (Get-BuildNumber 'v0.2.0-build.0012')
Assert-Equal 0 (Get-BuildNumber '0.2.0')
Write-Host 'PASS data from both programs, spending guard, notifications and versions'
