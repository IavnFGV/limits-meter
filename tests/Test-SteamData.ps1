$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$usage = Join-Path $root 'LimitsMeter\@Resources\SteamUsage.ps1'
$toast = Join-Path $root 'LimitsMeter\@Resources\SteamToast.ps1'
. $usage

function Assert-Equal($Expected, $Actual) {
    if ($Expected -cne $Actual) { throw "Expected [$Expected], got [$Actual]" }
}

$normal = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'fixtures\normal.json'))
$rows = @(ConvertTo-SteamLines $normal)
Assert-Equal "codex`t77`t-`t40`t-`t1797508800" $rows[0]
Assert-Equal "claude`t55`t-`t72`t-`t1797508800" $rows[1]

$example = @'
[{"provider":"codex","usage":{"primary":{"used_percent":100,"window_minutes":300,"resets_at":"2026-12-17T15:00:00+02:00"},"secondary":{"used_percent":20,"window_minutes":43200}}},{"provider":"claude","usage":{"primary":{"used_percent":1,"is_informational":true},"secondary":{"used_percent":90,"window_minutes":10080,"reset_at":"2026-12-17T13:00:00Z"}}}]
'@
$rows = @(ConvertTo-SteamLines $example)
$epoch = ([DateTimeOffset]::Parse('2026-12-17T13:00:00Z')).ToUnixTimeSeconds()
Assert-Equal "codex`t-`t-`t0`t$epoch`t-" $rows[0]
Assert-Equal "claude`t10`t$epoch`t-`t-`t-" $rows[1]

$powershell = Join-Path $PSHOME 'powershell.exe'
$tempRoot = Join-Path $env:TEMP ('limits-meter-steam-test-' + [guid]::NewGuid().ToString('N'))
[void](New-Item $tempRoot -ItemType Directory)
try {
    $fakeCli = Join-Path $tempRoot 'mock-codexbar.exe'
    $source = @'
using System;
using System.IO;
public static class SteamCliFixture {
    public static int Main(string[] args) {
        if (args.Length != 2 || args[0] != "usage" || args[1] != "--json") return 7;
        Console.Write(File.ReadAllText("normal.json"));
        return 0;
    }
}
'@
    Add-Type -TypeDefinition $source -OutputType ConsoleApplication -OutputAssembly $fakeCli
    [IO.File]::WriteAllText((Join-Path $tempRoot 'normal.json'), $normal)
    $success = @(& $powershell -NoProfile -File $usage -Path $fakeCli)
    Assert-Equal 'OK' $success[0]
    Assert-Equal "codex`t77`t-`t40`t-`t1797508800" $success[1]
    $failure = @(& $powershell -NoProfile -File $usage -Path (Join-Path $tempRoot 'missing.exe'))
    Assert-Equal 'ERROR' $failure[0]
    if ($failure[1] -notlike 'codexbar-cli.exe not found:*') { throw $failure[1] }
}
finally { Remove-Item -LiteralPath $tempRoot -Recurse -Force }

$alerts = @(& $toast -Alerts 'codex:weekly:10.000000,claude:short:7.5,claude:short:15,codex:weekly:10' -ValidateOnly)
Assert-Equal 2 $alerts.Count
Assert-Equal 'Codex - Weekly quota low: 10% left' $alerts[0]
Assert-Equal 'Claude - 5h quota low: 7.5% left' $alerts[1]
Write-Host 'PASS Steam data, mock CLI and notification formatting'
