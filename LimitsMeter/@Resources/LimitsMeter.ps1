param(
    [string]$CliPath = '',
    [ValidateRange(1, 600)]
    [int]$TimeoutSeconds = 90
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

function Get-JsonProperty {
    param(
        [AllowNull()]$Object,
        [string]$Name
    )

    if ($null -eq $Object) {
        return $null
    }

    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) {
        return $null
    }

    return $property.Value
}

function ConvertTo-FiniteNumber {
    param([AllowNull()]$Value)

    if ($null -eq $Value -or $Value -is [bool] -or $Value -is [string]) {
        return $null
    }

    try {
        $number = [double]$Value
    }
    catch {
        return $null
    }

    if ([double]::IsNaN($number) -or [double]::IsInfinity($number)) {
        return $null
    }

    return $number
}

function ConvertFrom-CodexBarUsageJson {
    param([AllowNull()][string]$Json)

    if ([string]::IsNullOrWhiteSpace($Json)) {
        throw 'CLI returned empty output.'
    }

    $trimmed = $Json.Trim()
    if (-not ($trimmed.StartsWith('[') -and $trimmed.EndsWith(']'))) {
        throw 'CLI JSON root is not an array.'
    }

    try {
        $parsed = ConvertFrom-Json -InputObject $trimmed -ErrorAction Stop
    }
    catch {
        throw "CLI returned invalid JSON: $($_.Exception.Message)"
    }

    $items = @()
    if ($null -ne $parsed) {
        $items = @($parsed)
    }

    return ,$items
}

function Get-ProviderRow {
    param(
        [AllowNull()][AllowEmptyCollection()][object[]]$Rows,
        [string]$Provider
    )

    foreach ($row in @($Rows)) {
        $name = Get-JsonProperty -Object $row -Name 'provider'
        if ($name -is [string] -and $name -ieq $Provider) {
            return $row
        }
    }

    return $null
}

function Get-RemainingPercent {
    param(
        [AllowNull()]$Row,
        [string]$WindowName
    )

    $usage = Get-JsonProperty -Object $Row -Name 'usage'
    $window = Get-JsonProperty -Object $usage -Name $WindowName
    if ($null -eq $window) {
        return $null
    }

    $informational = Get-JsonProperty -Object $window -Name 'is_informational'
    if ($informational -eq $true) {
        return $null
    }

    $used = ConvertTo-FiniteNumber -Value (Get-JsonProperty -Object $window -Name 'used_percent')
    if ($null -eq $used) {
        return $null
    }

    if ($used -lt 0) {
        $used = 0
    }
    elseif ($used -gt 100) {
        $used = 100
    }

    return 100 - $used
}

function Format-PercentValue {
    param([double]$Value)

    $rounded = [Math]::Round($Value, 1, [MidpointRounding]::AwayFromZero)
    if ($rounded -eq 0) {
        $rounded = 0.0
    }

    return $rounded.ToString('0.#', [Globalization.CultureInfo]::InvariantCulture) + '%'
}

function Test-RowHasError {
    param([AllowNull()]$Row)

    $rowError = Get-JsonProperty -Object $Row -Name 'error'
    if ($null -eq $rowError) {
        return $false
    }

    return -not [string]::IsNullOrWhiteSpace([string]$rowError)
}

function Format-RateProviderLine {
    param(
        [string]$Label,
        [AllowNull()]$Row
    )

    if ($null -eq $Row -or (Test-RowHasError -Row $Row)) {
        return "${Label}: Unavailable"
    }

    $primary = Get-RemainingPercent -Row $Row -WindowName 'primary'
    $weekly = Get-RemainingPercent -Row $Row -WindowName 'secondary'
    if ($null -eq $primary -or $null -eq $weekly) {
        return "${Label}: Unavailable"
    }

    $primaryText = Format-PercentValue -Value $primary
    $weeklyText = Format-PercentValue -Value $weekly
    return "${Label}: primary $primaryText left; weekly $weeklyText left"
}

function Format-BalanceLine {
    param([AllowNull()]$Row)

    if ($null -eq $Row -or (Test-RowHasError -Row $Row)) {
        return 'OpenRouter: Unavailable'
    }

    $cost = Get-JsonProperty -Object $Row -Name 'cost'
    $balance = ConvertTo-FiniteNumber -Value (Get-JsonProperty -Object $cost -Name 'balance')
    if ($null -eq $balance -or $balance -lt 0) {
        return 'OpenRouter: Unavailable'
    }

    $currency = Get-JsonProperty -Object $cost -Name 'currency_code'
    $amount = $balance.ToString('F2', [Globalization.CultureInfo]::InvariantCulture)
    if ($currency -is [string] -and $currency.Trim() -ieq 'USD') {
        $amount = '$' + $amount
    }
    elseif ($currency -is [string] -and -not [string]::IsNullOrWhiteSpace($currency)) {
        $amount = $amount + ' ' + $currency.Trim().ToUpperInvariant()
    }

    return "OpenRouter: $amount left"
}

function ConvertTo-LimitsMeterLines {
    param([AllowNull()][string]$Json)

    $rows = ConvertFrom-CodexBarUsageJson -Json $Json
    $codexRow = Get-ProviderRow -Rows $rows -Provider 'codex'
    $claudeRow = Get-ProviderRow -Rows $rows -Provider 'claude'
    $openRouterRow = Get-ProviderRow -Rows $rows -Provider 'openrouter'

    return @(
        (Format-RateProviderLine -Label 'Codex' -Row $codexRow),
        (Format-RateProviderLine -Label 'Claude' -Row $claudeRow),
        (Format-BalanceLine -Row $openRouterRow)
    )
}

function ConvertTo-SingleLine {
    param(
        [AllowNull()][string]$Text,
        [int]$MaxLength = 100
    )

    if ([string]::IsNullOrWhiteSpace($Text)) {
        return ''
    }

    $clean = ($Text -replace '\s+', ' ').Trim()
    if ($clean.Length -gt $MaxLength) {
        $clean = $clean.Substring(0, $MaxLength - 3) + '...'
    }

    return $clean
}

function Invoke-CodexBarUsage {
    param(
        [AllowNull()][string]$Path,
        [int]$TimeoutSeconds = 90
    )

    if ([string]::IsNullOrWhiteSpace($Path)) {
        throw 'CLI path is empty. Set CliPath in LimitsMeter.ini.'
    }

    $candidate = [Environment]::ExpandEnvironmentVariables($Path.Trim())
    if ($candidate.Length -ge 2 -and $candidate.StartsWith('"') -and $candidate.EndsWith('"')) {
        $candidate = $candidate.Substring(1, $candidate.Length - 2)
    }

    if ([string]::IsNullOrWhiteSpace($candidate)) {
        throw 'CLI path is empty. Set CliPath in LimitsMeter.ini.'
    }

    if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
        throw "codexbar-cli.exe not found: $candidate"
    }

    $resolvedPath = [IO.Path]::GetFullPath($candidate)
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    $process = New-Object System.Diagnostics.Process
    $process.StartInfo.FileName = $resolvedPath
    $process.StartInfo.Arguments = 'usage --json'
    $process.StartInfo.WorkingDirectory = [IO.Path]::GetDirectoryName($resolvedPath)
    $process.StartInfo.UseShellExecute = $false
    $process.StartInfo.CreateNoWindow = $true
    $process.StartInfo.RedirectStandardOutput = $true
    $process.StartInfo.RedirectStandardError = $true
    $process.StartInfo.StandardOutputEncoding = $utf8
    $process.StartInfo.StandardErrorEncoding = $utf8

    $exitCode = -1
    $stdout = ''
    $stderr = ''

    try {
        try {
            $started = $process.Start()
        }
        catch {
            throw "Cannot start codexbar-cli.exe: $($_.Exception.Message)"
        }

        if (-not $started) {
            throw 'Cannot start codexbar-cli.exe.'
        }

        $stdoutTask = $process.StandardOutput.ReadToEndAsync()
        $stderrTask = $process.StandardError.ReadToEndAsync()

        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            try {
                $process.Kill()
            }
            catch {
            }

            try {
                [void]$process.WaitForExit(5000)
            }
            catch {
            }

            [void]$stdoutTask.Wait(1000)
            [void]$stderrTask.Wait(1000)
            throw "CLI timed out after $TimeoutSeconds seconds."
        }

        $stdout = $stdoutTask.GetAwaiter().GetResult()
        $stderr = $stderrTask.GetAwaiter().GetResult()
        $process.WaitForExit()
        $exitCode = $process.ExitCode
    }
    finally {
        $process.Dispose()
    }

    if ($exitCode -ne 0) {
        $detail = ConvertTo-SingleLine -Text $stderr -MaxLength 100
        if ([string]::IsNullOrWhiteSpace($detail)) {
            $detail = ConvertTo-SingleLine -Text $stdout -MaxLength 100
        }

        $message = "CLI exited with code $exitCode"
        if (-not [string]::IsNullOrWhiteSpace($detail)) {
            $message = $message + ': ' + $detail
        }

        throw $message
    }

    return $stdout
}

function Invoke-LimitsMeter {
    param(
        [AllowNull()][string]$CliPath = '',
        [int]$TimeoutSeconds = 90
    )

    try {
        $json = Invoke-CodexBarUsage -Path $CliPath -TimeoutSeconds $TimeoutSeconds
        $lines = @(ConvertTo-LimitsMeterLines -Json $json)
        $updatedAt = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'

        return @(
            $lines[0],
            $lines[1],
            $lines[2],
            "Updated: $updatedAt"
        )
    }
    catch {
        $message = ConvertTo-SingleLine -Text $_.Exception.Message -MaxLength 100

        return @(
            'Codex: Unavailable',
            'Claude: Unavailable',
            'OpenRouter: Unavailable',
            "Error: $message"
        )
    }
}

if ($MyInvocation.InvocationName -ne '.') {
    $outputLines = @(Invoke-LimitsMeter -CliPath $CliPath -TimeoutSeconds $TimeoutSeconds)
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $standardOutput = [Console]::OpenStandardOutput()
    $writer = New-Object System.IO.StreamWriter($standardOutput, $utf8NoBom)

    try {
        $writer.NewLine = "`n"
        foreach ($line in $outputLines) {
            $writer.WriteLine($line)
        }
        $writer.Flush()
    }
    finally {
        $writer.Dispose()
    }

    exit 0
}
