# Builds dist/LimitsMeter-<version>-build.<number>-win-x64-setup.exe. Number 0 is a trial that is never published.
# -Out puts the result elsewhere: the test of updating needs a second build.
param([int]$Build = 0, [string]$Out = 'dist', [switch]$Fast)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$full = '{0}-build.{1:0000}' -f (Get-Content VERSION -TotalCount 1).Trim(), $Build
$folder = Join-Path $PSScriptRoot $Out
if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
$payload = "$folder\LimitsMeter"
[void](New-Item "$payload\installer" -ItemType Directory)
$commit = git rev-parse HEAD
dotnet publish src/LimitsMeter.App -c Release -r win-x64 --self-contained -o "$payload\app" -nologo -v quiet `
    "-p:InformationalVersion=$full+$commit" -p:IncludeSourceRevisionInInformationalVersion=false -p:PublishReadyToRun=true -p:DebugType=none | Out-Host
if ($LASTEXITCODE) { throw 'publish failed' }
Copy-Item installer\processes.ps1, installer\update.ps1 "$payload\installer"
Copy-Item THIRD-PARTY.md $payload
$compiler = & ./installer/fetch-inno.ps1 | Select-Object -Last 1
$options = @('/Qp', "/DVersion=$full", "/DPayload=$payload", "/O$folder")
if ($Fast) { $options += '/DTrial' }
& $compiler @options installer/limits-meter.iss | Out-Host
if ($LASTEXITCODE) { throw 'installer failed' }
Write-Output $full
