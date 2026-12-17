$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $PSScriptRoot
$scriptPath = Join-Path $projectRoot 'LimitsMeter\@Resources\LimitsMeter.ps1'
$fixturesPath = Join-Path $PSScriptRoot 'fixtures'

. $scriptPath

$script:Passed = 0
$script:Failed = 0

function Assert-Equal {
    param(
        [AllowNull()]$Expected,
        [AllowNull()]$Actual,
        [string]$Because = ''
    )

    if ($Expected -cne $Actual) {
        throw "Expected [$Expected], got [$Actual]. $Because"
    }
}

function Assert-Match {
    param(
        [string]$Pattern,
        [AllowNull()][string]$Actual,
        [string]$Because = ''
    )

    if ($Actual -notmatch $Pattern) {
        throw "Expected [$Actual] to match /$Pattern/. $Because"
    }
}

function Invoke-TestCase {
    param(
        [string]$Name,
        [scriptblock]$Body
    )

    try {
        & $Body
        $script:Passed++
        Write-Host "PASS  $Name"
    }
    catch {
        $script:Failed++
        Write-Host "FAIL  $Name"
        Write-Host "      $($_.Exception.Message)"
    }
}

function Read-Fixture {
    param([string]$Name)

    $path = Join-Path $fixturesPath $Name
    return [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8)
}

Invoke-TestCase 'normal response: both windows for Codex/Claude and OpenRouter balance' {
    $lines = @(ConvertTo-LimitsMeterLines -Json (Read-Fixture 'normal.json'))
    Assert-Equal 3 $lines.Count
    Assert-Equal 'Codex: primary 40% left; weekly 77% left' $lines[0]
    Assert-Equal 'Claude: primary 72% left; weekly 55% left' $lines[1]
    Assert-Equal 'OpenRouter: $15.00 left' $lines[2]
}

Invoke-TestCase 'zero values: 0% remaining and $0.00 balance are real values, not Unavailable' {
    $lines = @(ConvertTo-LimitsMeterLines -Json (Read-Fixture 'zero-balance.json'))
    Assert-Equal 'Codex: primary 0% left; weekly 0% left' $lines[0]
    Assert-Equal 'Claude: primary 19.5% left; weekly 37.5% left' $lines[1]
    Assert-Equal 'OpenRouter: $0.00 left' $lines[2]
}

Invoke-TestCase 'one provider error: only that row is Unavailable, other rows keep values' {
    $lines = @(ConvertTo-LimitsMeterLines -Json (Read-Fixture 'provider-error.json'))
    Assert-Equal 'Codex: primary 38.5% left; weekly 70% left' $lines[0]
    Assert-Equal 'Claude: Unavailable' $lines[1]
    Assert-Equal 'OpenRouter: $6.80 left' $lines[2]
}

Invoke-TestCase 'missing data differs from zero: informational window and absent balance are Unavailable' {
    $lines = @(ConvertTo-LimitsMeterLines -Json (Read-Fixture 'missing-data.json'))
    Assert-Equal 'Codex: primary 88% left; weekly 66% left' $lines[0]
    Assert-Equal 'Claude: Unavailable' $lines[1]
    Assert-Equal 'OpenRouter: Unavailable' $lines[2]
}

Invoke-TestCase 'empty provider list: all three rows are Unavailable' {
    $lines = @(ConvertTo-LimitsMeterLines -Json '[]')
    Assert-Equal 3 $lines.Count
    Assert-Equal 'Codex: Unavailable' $lines[0]
    Assert-Equal 'Claude: Unavailable' $lines[1]
    Assert-Equal 'OpenRouter: Unavailable' $lines[2]
}

Invoke-TestCase 'malformed JSON is rejected' {
    $threw = $false
    try {
        [void](ConvertTo-LimitsMeterLines -Json '{not-json}')
    }
    catch {
        $threw = $true
        Assert-Match 'CLI JSON root is not an array' $_.Exception.Message
    }
    if (-not $threw) {
        throw 'Expected malformed JSON to throw.'
    }
}

Invoke-TestCase 'missing CLI: three Unavailable rows and a clear Error footer' {
    $missingPath = Join-Path $env:TEMP ('limits-meter-no-such-cli-' + [guid]::NewGuid().ToString('N') + '.exe')
    $lines = @(Invoke-LimitsMeter -CliPath $missingPath -TimeoutSeconds 5)
    Assert-Equal 4 $lines.Count
    Assert-Equal 'Codex: Unavailable' $lines[0]
    Assert-Equal 'Claude: Unavailable' $lines[1]
    Assert-Equal 'OpenRouter: Unavailable' $lines[2]
    Assert-Match '^Error: codexbar-cli\.exe not found: ' $lines[3]
}

Invoke-TestCase 'empty CLI path: clear configuration error footer' {
    $lines = @(Invoke-LimitsMeter -CliPath '' -TimeoutSeconds 5)
    Assert-Equal 4 $lines.Count
    Assert-Equal 'Codex: Unavailable' $lines[0]
    Assert-Equal 'Claude: Unavailable' $lines[1]
    Assert-Equal 'OpenRouter: Unavailable' $lines[2]
    Assert-Match '^Error: CLI path is empty\. Set CliPath in LimitsMeter\.ini\.$' $lines[3]
}

Write-Host ''
Write-Host ("Passed: {0}; Failed: {1}" -f $script:Passed, $script:Failed)

if ($script:Failed -gt 0) {
    exit 1
}

exit 0
