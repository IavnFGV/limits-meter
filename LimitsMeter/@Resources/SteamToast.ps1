param([string]$Alerts, [switch]$ValidateOnly)
$ErrorActionPreference = 'Stop'

$messages = @(
    foreach ($entry in ($Alerts -split ',')) {
        if ($entry -notmatch '^(codex|claude):(weekly|short):(\d{1,2}(?:\.\d{1,6})?)$') { continue }
        $value = [double]::Parse($Matches[3], [Globalization.CultureInfo]::InvariantCulture)
        if ($value -gt 10) { continue }
        $service = (Get-Culture).TextInfo.ToTitleCase($Matches[1])
        $window = if ($Matches[2] -eq 'weekly') { 'Weekly' } else { '5h' }
        '{0} - {1} quota low: {2}% left' -f $service, $window, $value.ToString('0.######', [Globalization.CultureInfo]::InvariantCulture)
    }
) | Select-Object -Unique
if ($ValidateOnly) { $messages; return }
if (!$messages) { return }

# Native shell notification, no modules or permanent registration required.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$icon = New-Object Windows.Forms.NotifyIcon
try {
    $icon.Icon = [Drawing.SystemIcons]::Warning
    $icon.Text = 'Limits Meter'
    $icon.Visible = $true
    $icon.ShowBalloonTip(7000, 'Limits Meter', ($messages -join "`n"), [Windows.Forms.ToolTipIcon]::Warning)
    $until = [DateTime]::UtcNow.AddSeconds(8)
    while ([DateTime]::UtcNow -lt $until) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 100
    }
}
finally { $icon.Dispose() }
