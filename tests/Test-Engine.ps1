$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'installer\engine.ps1')
$work = Join-Path $env:TEMP ('limits-meter-engine-' + [guid]::NewGuid().ToString('N'))
$portable = Join-Path $work (-join [char[]](0x442, 0x435, 0x441, 0x442))
[void](New-Item $portable -ItemType Directory -Force)
try {
    [IO.File]::WriteAllText("$portable\Rainmeter.ini", "[Rainmeter]`r`nSkinPath=Custom Skins`r`n[Other]`r`nSkinPath=Wrong`r`n")
    $skins = Get-SkinFolder "$portable\Rainmeter.exe"
    if ($skins -ne "$portable\Custom Skins") { throw 'Custom skin folder is not detected' }
    $target = Copy-Skin "$root\LimitsMeter" $skins ''
    $settings = "$target\@Resources\SteamSettings.inc"
    if (-not (Test-Path $settings) -or -not (Test-Path "$target\SteamMeter.ini")) { throw 'The skin is not complete' }
    [IO.File]::WriteAllText($settings, 'mine')
    [IO.File]::WriteAllText("$target\LimitsMeter.ini", 'old')
    [IO.File]::WriteAllText("$target\SteamMeter.ini", 'old')
    $null = Copy-Skin "$root\LimitsMeter" $skins ''
    if ((Get-Content $settings -Raw) -ne 'mine') { throw 'Settings are lost' }
    if ((Test-Path "$target\LimitsMeter.ini") -or (Get-Content "$target\SteamMeter.ini" -Raw) -eq 'old') { throw 'Old files stay' }
    Write-Host 'PASS skin folder, Russian path, settings kept, old files removed'
}
finally { Remove-Item -LiteralPath $work -Recurse -Force }
