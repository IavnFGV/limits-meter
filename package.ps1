# Builds dist/LimitsMeter-<version>-build.<number>-setup.exe. Number 0 is a trial that is never published.
param([int]$Build = 0)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$full = '{0}-build.{1:0000}' -f (Get-Content VERSION -TotalCount 1).Trim(), $Build
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
$payload = Join-Path $PSScriptRoot 'dist\LimitsMeter'
[void](New-Item dist -ItemType Directory)
Copy-Item LimitsMeter $payload -Recurse
[IO.File]::WriteAllText("$payload\@Resources\version.txt", "$full`r`n")
$compiler = & ./installer/fetch-inno.ps1 | Select-Object -Last 1
& $compiler /Qp "/DVersion=$full" "/DPayload=$payload" "/O$PSScriptRoot\dist" installer/limits-meter.iss | Out-Host
if ($LASTEXITCODE) { throw 'installer failed' }
Write-Output $full
