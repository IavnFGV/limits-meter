# Window "Version and updates": installed version, the newest release, what has changed, install.
param([switch]$Functions)
$ErrorActionPreference = 'Stop'
$repository = 'IavnFGV/limits-meter'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

function Get-BuildNumber([string]$Version) {
    if ($Version -match '^v?\d+\.\d+\.\d+-build\.(\d{4,})$') { [int]$Matches[1] } else { 0 }
}

function Get-LatestRelease {
    try { $release = Invoke-RestMethod "https://api.github.com/repos/$repository/releases/latest" -UseBasicParsing -TimeoutSec 20 -Headers @{ 'User-Agent' = 'limits-meter' } }
    catch {
        if ($_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 404) { return }
        throw
    }
    $setup = @($release.assets | Where-Object name -Match '^LimitsMeter-.+-setup\.exe$')[0]
    $sums = @($release.assets | Where-Object name -EQ 'SHA256SUMS.txt')[0]
    if (-not $setup -or -not $sums) { return }
    [pscustomobject]@{ Version = $release.tag_name.TrimStart('v'); Notes = $release.body; Name = $setup.name; Setup = $setup.browser_download_url; Sums = $sums.browser_download_url }
}

function Save-Release($Release) {
    $folder = Join-Path ([IO.Path]::GetTempPath()) ('limits-meter-update-' + [guid]::NewGuid().ToString('N'))
    [void](New-Item $folder -ItemType Directory)
    $file = Join-Path $folder $Release.Name
    $sums = Join-Path $folder 'SHA256SUMS.txt'
    Invoke-WebRequest $Release.Sums -OutFile $sums -UseBasicParsing -TimeoutSec 60
    Invoke-WebRequest $Release.Setup -OutFile $file -UseBasicParsing -TimeoutSec 300
    $expected = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash + '  ' + $Release.Name
    if (@(Get-Content -LiteralPath $sums) -notcontains $expected) {
        Remove-Item -LiteralPath $folder -Recurse -Force
        throw 'Контрольная сумма не совпала, файл удалён.'
    }
    $file
}

if ($Functions) { return }
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
# Started hidden or minimized, so that no console flashes; the window itself must still appear.
Add-Type -Namespace LimitsMeter -Name Native -MemberDefinition '[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);'
[Windows.Forms.Application]::EnableVisualStyles()
$installed = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'version.txt') -TotalCount 1).Trim()

$form = New-Object Windows.Forms.Form -Property @{
    Text = 'Limits Meter: версия и обновления'; ClientSize = '520,400'; StartPosition = 'CenterScreen'
    Font = (New-Object Drawing.Font 'Segoe UI', 10); MinimumSize = '420,300'
    BackColor = [Drawing.Color]::FromArgb(18, 27, 34); ForeColor = [Drawing.Color]::FromArgb(255, 248, 232)
}
$title = New-Object Windows.Forms.Label -Property @{ Text = "Установлена версия $installed"; Location = '20,16'; Size = '480,28'; Font = (New-Object Drawing.Font 'Segoe UI Semibold', 13) }
$status = New-Object Windows.Forms.Label -Property @{ Text = 'Проверяю...'; Location = '20,48'; Size = '480,24'; ForeColor = [Drawing.Color]::FromArgb(236, 180, 100); Anchor = 'Top,Left,Right' }
$notes = New-Object Windows.Forms.TextBox -Property @{
    Multiline = $true; ReadOnly = $true; ScrollBars = 'Vertical'; Location = '20,80'; Size = '480,256'; Anchor = 'Top,Bottom,Left,Right'
    BorderStyle = 'FixedSingle'; BackColor = [Drawing.Color]::FromArgb(10, 16, 21); ForeColor = $form.ForeColor; TabStop = $false
}
$button = New-Object Windows.Forms.Button -Property @{
    Text = 'Скачать и установить'; Location = '20,350'; Size = '200,34'; Anchor = 'Bottom,Left'; Enabled = $false; FlatStyle = 'Flat'
}
$form.Controls.AddRange(@($title, $status, $notes, $button))
$script:release = $null
$form.Add_Shown({
    [void][LimitsMeter.Native]::ShowWindow($form.Handle, 5); [void][LimitsMeter.Native]::ShowWindow($form.Handle, 9)
    $form.Activate(); $form.Refresh()
    try {
        $script:release = Get-LatestRelease
        if (-not $release) { $status.Text = 'Выпусков пока нет.'; return }
        $notes.Text = $release.Notes -replace "`r?`n", "`r`n"
        if ((Get-BuildNumber $release.Version) -gt (Get-BuildNumber $installed)) {
            $status.Text = "Есть новая версия $($release.Version). Что изменилось:"; $button.Enabled = $true
        }
        else { $status.Text = 'Это последняя версия. Что в ней изменилось:' }
    }
    catch { $status.Text = 'GitHub не ответил. Проверьте интернет и откройте окно снова.' }
})
$button.Add_Click({
    $button.Enabled = $false; $status.Text = 'Скачиваю...'; $form.Refresh()
    try { Start-Process -FilePath (Save-Release $release); $form.Close() }
    catch { $status.Text = "Не получилось: $($_.Exception.Message)"; $button.Enabled = $true }
})
[void]$form.ShowDialog()
