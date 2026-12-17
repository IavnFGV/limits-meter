param([switch]$InstallRainmeter, [switch]$NoLaunch)
$ErrorActionPreference = 'Stop'

$version = [version]'5.0.0.5385'
$url = 'https://github.com/rainmeter/rainmeter/releases/download/v5.0.0.5385/Rainmeter-5.0.exe'
$sha256 = '2282294f775ee9c3f26ff9f4dc0ff155e795011c0b52569d6e1fa50ba52bd1ec'
$managedRoot = Join-Path $env:LOCALAPPDATA 'LimitsMeter'
$managedEngine = Join-Path $managedRoot 'Rainmeter\Rainmeter.exe'

function Test-RainmeterVersion([string]$Path) {
    if (!$Path -or !(Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    $item = Get-Item -LiteralPath $Path
    $v = $item.VersionInfo
    return ($v.ProductName -like '*Rainmeter*' -and [version]::new($v.FileMajorPart,$v.FileMinorPart,$v.FileBuildPart,$v.FilePrivatePart) -ge $version)
}

function Find-Rainmeter {
    $sessionId = (Get-Process -Id $PID).SessionId
    $running = @(Get-Process -Name Rainmeter -ErrorAction SilentlyContinue | Where-Object SessionId -eq $sessionId)
    if ($running.Count) {
        foreach ($app in $running) {
            if (Test-RainmeterVersion $app.Path) { return $app.Path }
        }
        throw 'Rainmeter is running, but version 5.0.0.5385 or newer could not be verified. Close it or update it, then retry.'
    }
    $candidates = @(
        foreach ($key in @('HKCU:\Software\Rainmeter','HKLM:\SOFTWARE\Rainmeter','HKLM:\SOFTWARE\WOW6432Node\Rainmeter')) {
            $props = Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
            foreach ($folder in @($props.InstallPath, $props.'(default)', $props.PortableInstallPath)) {
                if ($folder) { Join-Path $folder 'Rainmeter.exe' }
            }
        }
        foreach ($folder in @($env:ProgramFiles, ${env:ProgramFiles(x86)})) {
            if ($folder) { Join-Path $folder 'Rainmeter\Rainmeter.exe' }
        }
        $managedEngine
    )
    foreach ($candidate in $candidates) {
        if (Test-RainmeterVersion $candidate) { return $candidate }
    }
}

function Install-PortableRainmeter {
    $downloads = Join-Path $managedRoot 'downloads'
    $setup = Join-Path $downloads "Rainmeter-$version.exe"
    [void](New-Item -Path $downloads -ItemType Directory -Force)
    if (!(Test-Path -LiteralPath $setup) -or (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash -ne $sha256) {
        $partial = "$setup.$([guid]::NewGuid().ToString('N')).part"
        try {
            Write-Host "Downloading Rainmeter $version from the official GitHub release..."
            Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $partial -TimeoutSec 120
            if ((Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash -ne $sha256) { throw 'Rainmeter SHA-256 mismatch; the download was not run.' }
            Move-Item -LiteralPath $partial -Destination $setup -Force
        }
        finally { if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial -Force } }
    }
    $destination = Split-Path -Parent $managedEngine
    $proc = Start-Process -FilePath $setup -ArgumentList "/S /PORTABLE=1 /RESTART=0 /D=$destination" -Wait -PassThru
    if ($proc.ExitCode -ne 0 -or !(Test-RainmeterVersion $managedEngine)) { throw "Portable Rainmeter setup failed ($($proc.ExitCode))." }
    return $managedEngine
}

function Get-RainmeterLocations([string]$Engine) {
    $folder = Split-Path -Parent $Engine
    $localIni = Join-Path $folder 'Rainmeter.ini'
    if (Test-Path -LiteralPath $localIni -PathType Leaf) {
        $ini = $localIni
        $skins = Join-Path $folder 'Skins'
    }
    else {
        $ini = Join-Path $env:APPDATA 'Rainmeter\Rainmeter.ini'
        $skins = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Rainmeter\Skins'
    }
    if (Test-Path -LiteralPath $ini -PathType Leaf) {
        $section = [regex]::Match([IO.File]::ReadAllText($ini),'(?im)^\[Rainmeter\]\s*\r?\n(?<body>[^\[]*)').Groups['body'].Value
        $path = [regex]::Match($section,'(?im)^\s*SkinPath\s*=\s*(.+?)\s*$').Groups[1].Value.Trim('"')
        if ($path) {
            $path = [Environment]::ExpandEnvironmentVariables($path)
            $skins = if ([IO.Path]::IsPathRooted($path)) { $path } else { Join-Path (Split-Path -Parent $ini) $path }
        }
    }
    return @{Ini=$ini; Skins=$skins}
}

function Copy-LimitsMeterSkin([string]$Source, [string]$SkinRoot) {
    $target = Join-Path $SkinRoot 'LimitsMeter'
    if ([IO.Path]::GetFullPath($target).TrimEnd('\') -ieq [IO.Path]::GetFullPath($Source).TrimEnd('\')) { return $target }
    foreach ($file in Get-ChildItem -LiteralPath $Source -Recurse -File) {
        $relative = $file.FullName.Substring($Source.Length+1)
        $out = Join-Path $target $relative
        if ($relative -in @('LimitsMeter.ini','@Resources\SteamSettings.inc') -and (Test-Path -LiteralPath $out -PathType Leaf)) { continue }
        [void](New-Item -Path (Split-Path -Parent $out) -ItemType Directory -Force)
        Copy-Item -LiteralPath $file.FullName -Destination $out -Force
    }
    return $target
}

function Invoke-LimitsMeterInstall {
    $source = Join-Path $PSScriptRoot 'LimitsMeter'
    if (!(Test-Path -LiteralPath (Join-Path $source 'SteamMeter.ini') -PathType Leaf)) { throw 'SteamMeter.ini is missing. Keep the installer next to the full LimitsMeter folder.' }
    $engine = Find-Rainmeter
    if (!$engine) {
        if (!$InstallRainmeter) {
            $answer = Read-Host "Rainmeter $version+ was not found. Download an official portable copy for this user? [y/N]"
            if ($answer -notmatch '^(y|yes)$') { Write-Host 'No changes made.'; return }
        }
        $engine = Install-PortableRainmeter
    }
    $locations = Get-RainmeterLocations $engine
    $skin = Copy-LimitsMeterSkin $source $locations.Skins
    Write-Host "Rainmeter: $engine"
    Write-Host "Limits Meter: $skin"
    if (!$NoLaunch) {
        Start-Process -FilePath $engine -WorkingDirectory (Split-Path -Parent $engine) -ArgumentList '[!Launch][!RefreshApp][!ActivateConfig "LimitsMeter" "SteamMeter.ini"]'
        Write-Host 'Requested SteamMeter.ini activation. Use the footer to cycle demo samples.'
    }
}

if ($MyInvocation.InvocationName -ne '.') { Invoke-LimitsMeterInstall }
