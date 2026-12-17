# Asks the official CLIs how much is left. They use their own sign-in; this script never reads tokens.
#   Codex:  codex app-server, request account/rateLimits/read
#   Claude: claude -p /usage, a built-in command that does not call the model
# Output: OK, then one tab-separated line per service:
#   service, weekly % left, weekly reset, 5h % left, 5h reset, observed, state (ok|missing|login|old|error)
param([ValidateSet('', 'codex', 'claude')][string]$Login = '', [string]$OutFile = '')
$ErrorActionPreference = 'Stop'
$data = Join-Path $env:LOCALAPPDATA 'LimitsMeter'
$utf8 = New-Object Text.UTF8Encoding($false)
# With the UTF-8 code page .NET starts the input of every program with a byte order mark, which breaks JSON.
try { if ([Console]::InputEncoding.CodePage -eq 65001) { [Console]::InputEncoding = $utf8 } } catch { }
$invariant = [Globalization.CultureInfo]::InvariantCulture

function Find-Cli([string]$Name) {
    $found = Get-Command $Name -CommandType Application -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -match '\.(exe|cmd|bat)$' } | Select-Object -First 1
    if ($found) { return $found.Path }
    foreach ($path in "$env:USERPROFILE\.local\bin\$Name.exe", "$env:APPDATA\npm\$Name.cmd") {
        if (Test-Path -LiteralPath $path -PathType Leaf) { return $path }
    }
}

function Start-Cli([string]$Path, [string]$Arguments) {
    $start = New-Object Diagnostics.ProcessStartInfo
    if ($Path -match '\.(cmd|bat)$') {
        $start.FileName = "$env:SystemRoot\System32\cmd.exe"
        $start.Arguments = "/d /s /c `"`"$Path`" $Arguments`""
    }
    else { $start.FileName = $Path; $start.Arguments = $Arguments }
    [void][IO.Directory]::CreateDirectory($data)
    $start.WorkingDirectory = $data # No project of the user, so no project settings either.
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $start.RedirectStandardOutput = $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = $start.StandardErrorEncoding = $utf8
    $process = [Diagnostics.Process]::Start($start)
    $process | Add-Member Errors $process.StandardError.ReadToEndAsync()
    $process
}

function Stop-Cli($Process) {
    try { $Process.StandardInput.Close() } catch { }
    # taskkill also ends what a .cmd wrapper has started; only our own process tree is touched.
    if (-not $Process.WaitForExit(2000)) { & "$env:SystemRoot\System32\taskkill.exe" /T /F /PID $Process.Id 2>&1 | Out-Null }
    $Process.Dispose()
}

function Invoke-Cli([string]$Path, [string]$Arguments, [int]$Seconds = 40) {
    $process = Start-Cli $Path $Arguments
    try {
        $process.StandardInput.Close()
        $output = $process.StandardOutput.ReadToEndAsync()
        if (-not $output.Wait($Seconds * 1000)) { throw 'CLI timed out' }
        $output.Result
    }
    finally { Stop-Cli $process }
}

function Format-Left($Used) {
    if ($null -eq $Used) { return '-' }
    (100.0 - [Math]::Max(0.0, [Math]::Min(100.0, [double]$Used))).ToString('0.######', $invariant)
}

function New-Row([string]$Service, [string]$State, $Weekly = @('-', '-'), $Short = @('-', '-')) {
    $now = if ($State -eq 'ok') { [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() } else { '-' }
    (@($Service) + $Weekly + $Short + @($now, $State)) -join "`t"
}

# ------------------------------------------------------------------ Codex
function ConvertFrom-CodexLimits($Limits) {
    $rows = @{ 300 = @('-', '-'); 10080 = @('-', '-') }
    foreach ($window in $Limits.primary, $Limits.secondary) {
        # Plans differ in what is primary, so the length decides.
        if (-not $window -or -not $rows.ContainsKey([int]$window.windowDurationMins)) { continue }
        $reset = if ($window.resetsAt) { [string]$window.resetsAt } else { '-' }
        $rows[[int]$window.windowDurationMins] = @((Format-Left $window.usedPercent), $reset)
    }
    if ($rows[10080][0] -eq '-' -and $rows[300][0] -eq '-') { return New-Row codex error }
    New-Row codex ok $rows[10080] $rows[300]
}

function Get-CodexRow([int]$Seconds = 40) {
    $path = Find-Cli codex
    if (-not $path) { return New-Row codex missing }
    $process = Start-Cli $path 'app-server'
    try {
        $send = {
            param($Message)
            $bytes = $utf8.GetBytes($Message + "`n")
            $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
            $process.StandardInput.BaseStream.Flush()
        }
        & $send '{"id":1,"method":"initialize","params":{"clientInfo":{"name":"limits-meter","version":"1"}}}'
        $deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
        while ($true) {
            $line = $process.StandardOutput.ReadLineAsync()
            $wait = [int]($deadline - [DateTime]::UtcNow).TotalMilliseconds
            if ($wait -le 0 -or -not $line.Wait($wait) -or $null -eq $line.Result) { return New-Row codex error }
            try { $message = $line.Result | ConvertFrom-Json } catch { continue }
            if ($message.id -eq 1) {
                if ($message.error) { return New-Row codex error }
                & $send '{"method":"initialized"}'
                & $send '{"id":2,"method":"account/rateLimits/read"}'
            }
            elseif ($message.id -eq 2) {
                if ($message.error) { return New-Row codex $(if ($message.error.message -match 'auth|log ?in') { 'login' } else { 'error' }) }
                return ConvertFrom-CodexLimits $message.result.rateLimits
            }
        }
    }
    finally { Stop-Cli $process }
}

# ------------------------------------------------------------------ Claude
function ConvertTo-Epoch([string]$Text, [DateTime]$Now = [DateTime]::Now) {
    $clean = ($Text -replace '\s+at\s+', ', ' -replace '\s+', ' ').Trim()
    $culture = [Globalization.CultureInfo]::GetCultureInfo('en-US')
    $time = [DateTime]::MinValue
    foreach ($format in 'MMM d, h:mmtt', 'MMM d, htt', 'h:mmtt', 'htt') {
        # The year is added before parsing: Feb 29 does not exist in every year.
        foreach ($year in $Now.Year, ($Now.Year + 1)) {
            $dated = $format -like 'MMM*'
            $value = if ($dated) { "$year $clean" } else { $Now.ToString('yyyy MMM d, ', $culture) + $clean }
            $full = if ($dated) { "yyyy $format" } else { "yyyy MMM d, $format" }
            if (-not [DateTime]::TryParseExact($value, $full, $culture, 'AssumeLocal', [ref]$time)) { continue }
            if (-not $dated -and $time -lt $Now.AddMinutes(-5)) { $time = $time.AddDays(1) }
            if ($time -lt $Now.AddDays(-60)) { continue } # It means January of the next year.
            return [string](New-Object DateTimeOffset $time).ToUnixTimeSeconds()
        }
    }
    '-'
}

function ConvertFrom-ClaudeUsage([string]$Text, [DateTime]$Now = [DateTime]::Now) {
    $read = {
        param($Title)
        $match = [regex]::Match($Text, "(?m)^$Title\s*:\s*(\d+(?:\.\d+)?)% used(?:.*?resets ([^(\r\n]+))?")
        if (-not $match.Success) { return @('-', '-') }
        $reset = if ($match.Groups[2].Success) { ConvertTo-Epoch $match.Groups[2].Value $Now } else { '-' }
        @((Format-Left ([double]::Parse($match.Groups[1].Value, $invariant))), $reset)
    }
    $short = & $read 'Current session'
    $weekly = & $read 'Current week \(all models\)'
    if ($short[0] -eq '-' -and $weekly[0] -eq '-') { return }
    New-Row claude ok $weekly $short
}

function Get-ClaudeRow {
    $path = Find-Cli claude
    if (-not $path) { return New-Row claude missing }
    # If some version takes /usage for an ordinary question, it would spend the quota on every poll.
    # One such answer is enough: that version is not asked again.
    $file = Get-Item -LiteralPath $path
    $version = '{0}|{1}|{2}' -f $path, $file.Length, $file.LastWriteTimeUtc.Ticks
    $guard = Join-Path $data 'claude-not-supported.txt'
    if ((Test-Path -LiteralPath $guard) -and [IO.File]::ReadAllText($guard) -eq $version) { return New-Row claude old }
    $output = Invoke-Cli $path '-p /usage --output-format json --no-session-persistence --safe-mode --tools "" --max-budget-usd 0.0001'
    try { $answer = $output | ConvertFrom-Json } catch { $answer = $null }
    if ($answer -and ($answer.num_turns -gt 0 -or $answer.total_cost_usd -gt 0)) {
        [IO.File]::WriteAllText($guard, $version)
        return New-Row claude old
    }
    $row = if ($answer) { ConvertFrom-ClaudeUsage $answer.result }
    if ($row) { return $row }
    $status = try { Invoke-Cli $path 'auth status' 15 | ConvertFrom-Json } catch { $null }
    New-Row claude $(if ($status -and -not $status.loggedIn) { 'login' } else { 'error' })
}

if ($MyInvocation.InvocationName -eq '.') { return }
if ($Login) {
    $path = Find-Cli $Login
    if (-not $path) { Write-Host "$Login is not installed."; Start-Sleep 5; exit 2 }
    if ($Login -eq 'claude') { & $path auth login } else { & $path login }
    exit $LASTEXITCODE
}
$lines = @('OK')
foreach ($service in 'codex', 'claude') {
    try { $lines += $(if ($service -eq 'codex') { Get-CodexRow } else { Get-ClaudeRow }) }
    catch { $lines += New-Row $service error }
}
$text = ($lines -join "`n") + "`n"
if ($OutFile) { [IO.File]::WriteAllText($OutFile, $text, $utf8) }
else {
    $stream = [Console]::OpenStandardOutput()
    $bytes = $utf8.GetBytes($text)
    $stream.Write($bytes, 0, $bytes.Length)
}
