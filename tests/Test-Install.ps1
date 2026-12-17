$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'Install-LimitsMeter.ps1')
$tempRoot = Join-Path $env:TEMP ('limits-meter-install-test-' + [guid]::NewGuid().ToString('N'))
$portable = Join-Path $tempRoot ('portable-' + [char]0x0442 + [char]0x0435 + [char]0x0441 + [char]0x0442)
[void](New-Item $portable -ItemType Directory -Force)
try {
    $ini = Join-Path $portable 'Rainmeter.ini'
    [IO.File]::WriteAllText($ini, "[Rainmeter]`r`nSkinPath=Custom Skins`r`n[Other]`r`nSkinPath=Wrong`r`n")
    $locations = Get-RainmeterLocations (Join-Path $portable 'Rainmeter.exe')
    if ($locations.Skins -ne (Join-Path $portable 'Custom Skins')) { throw 'Custom skin folder not detected.' }
    $source = Join-Path $root 'LimitsMeter'
    $target = Copy-LimitsMeterSkin $source $locations.Skins
    $settings = Join-Path $target '@Resources\SteamSettings.inc'
    $legacy = Join-Path $target 'LimitsMeter.ini'
    $skin = Join-Path $target 'SteamMeter.ini'
    if (!(Test-Path $settings) -or !(Test-Path $skin)) { throw 'Installation did not copy the full skin.' }
    [IO.File]::WriteAllText($settings, "[Variables]`r`nDataMode=Live`r`n")
    [IO.File]::WriteAllText($legacy, '[user settings]')
    [IO.File]::WriteAllText($skin, '[old skin]')
    $null = Copy-LimitsMeterSkin $source $locations.Skins
    if ((Get-Content $settings -Raw) -notmatch 'DataMode=Live' -or (Get-Content $legacy -Raw) -ne '[user settings]' -or (Get-Content $skin -Raw) -eq '[old skin]') {
        throw 'Reinstallation did not preserve settings or update the Steam skin.'
    }
    Write-Host 'PASS Install: portable skin path, Cyrillic path, settings preservation and update'
}
finally { Remove-Item -LiteralPath $tempRoot -Recurse -Force }
