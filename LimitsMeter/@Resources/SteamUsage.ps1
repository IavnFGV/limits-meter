param([string]$Path = '', [int]$Deadline = 90)

. (Join-Path $PSScriptRoot 'LimitsMeter.ps1')

function ConvertTo-SteamEpoch {
    param([AllowNull()]$Value)
    if ($Value -is [DateTimeOffset]) { return $Value.ToUnixTimeSeconds() }
    if ($Value -is [DateTime]) { return ([DateTimeOffset]$Value).ToUnixTimeSeconds() }
    if ($Value -isnot [string] -or $Value -notmatch '^\d{4}-\d{2}-\d{2}T.*(?:Z|[+-]\d{2}:?\d{2})$') { return '-' }
    $stamp = [DateTimeOffset]::MinValue
    if ([DateTimeOffset]::TryParse($Value, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$stamp)) {
        return $stamp.ToUnixTimeSeconds()
    }
    return '-'
}

function Get-SteamWindowFields {
    param($Row, [string]$Window, [int]$Minutes)
    $usage = Get-JsonProperty -Object $Row -Name 'usage'
    $item = Get-JsonProperty -Object $usage -Name $Window
    $length = Get-JsonProperty -Object $item -Name 'window_minutes'
    $remain = Get-RemainingPercent -Row $Row -WindowName $Window
    if ($null -eq $remain -or ($null -ne $length -and $length -ne $Minutes)) { return @('-', '-') }
    $reset = '-'
    foreach ($key in @('resets_at', 'reset_at', 'resetAt')) {
        $reset = ConvertTo-SteamEpoch (Get-JsonProperty -Object $item -Name $key)
        if ($reset -ne '-') { break }
    }
    return @($remain.ToString('0.######', [Globalization.CultureInfo]::InvariantCulture), $reset)
}

function ConvertTo-SteamLines {
    param([string]$Json)
    $rows = ConvertFrom-CodexBarUsageJson -Json $Json
    foreach ($provider in @('codex','claude')) {
        $row = Get-ProviderRow -Rows $rows -Provider $provider
        if ($null -eq $row -or (Test-RowHasError -Row $row)) {
            (@($provider, '-', '-', '-', '-', '-') -join "`t")
            continue
        }
        $usage = Get-JsonProperty -Object $row -Name 'usage'
        $stamp = ConvertTo-SteamEpoch (Get-JsonProperty -Object $usage -Name 'updated_at')
        $weekly = @(Get-SteamWindowFields -Row $row -Window 'secondary' -Minutes 10080)
        $short = @(Get-SteamWindowFields -Row $row -Window 'primary' -Minutes 300)
        ((@($provider) + $weekly + $short + @($stamp)) -join "`t")
    }
}

if ($MyInvocation.InvocationName -ne '.') {
    try { $lines = @('OK') + @(ConvertTo-SteamLines -Json (Invoke-CodexBarUsage -Path $Path -TimeoutSeconds $Deadline)) }
    catch { $lines = @('ERROR', (ConvertTo-SingleLine -Text $_.Exception.Message -MaxLength 180)) }
    $writer = New-Object IO.StreamWriter([Console]::OpenStandardOutput(), (New-Object Text.UTF8Encoding($false)))
    try { foreach ($line in $lines) { $writer.WriteLine($line) } }
    finally { $writer.Dispose() }
}
