# Finds or sets up Rainmeter and puts the skin into it. Called by the installer.
# Exit codes: 0 done, 2 no Rainmeter, 3 an unsuitable Rainmeter is running, 1 error (text in -Result).
param(
    [ValidateSet('', 'Find', 'Close', 'Install', 'Remove')][string]$Action = '',
    [string]$App, [string]$Setup, [string]$Result
)
$ErrorActionPreference = 'Stop'
$minimum = [version]'5.0.0.5385'
$obsolete = 'LimitsMeter.ini', '@Resources\LimitsMeter.ps1' # Files of versions before 0.2.0.
$settingsName = '@Resources\SteamSettings.inc'

function Test-Engine([string]$Path) {
    if (-not $Path -or -not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    $v = (Get-Item -LiteralPath $Path).VersionInfo
    $v.ProductName -like '*Rainmeter*' -and [version]::new($v.FileMajorPart, $v.FileMinorPart, $v.FileBuildPart, $v.FilePrivatePart) -ge $minimum
}

function Get-RunningEngines {
    $session = (Get-Process -Id $PID).SessionId
    @(Get-Process -Name Rainmeter -ErrorAction SilentlyContinue | Where-Object SessionId -EQ $session)
}

# Windows clears the temporary folder, so a Rainmeter there is no place for the widget.
function Test-Suitable([string]$Path, [string]$Own) {
    if ($Path -eq $Own) { return Test-Engine $Path }
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    (Test-Engine $Path) -and -not $Path.StartsWith($temp, 'OrdinalIgnoreCase')
}

function Find-Engine([string]$Own) {
    $candidates = @(
        foreach ($key in 'HKCU:\Software\Rainmeter', 'HKLM:\SOFTWARE\Rainmeter', 'HKLM:\SOFTWARE\WOW6432Node\Rainmeter') {
            $item = Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
            foreach ($folder in $item.InstallPath, $item.'(default)') { if ($folder) { Join-Path $folder 'Rainmeter.exe' } }
        }
        Join-Path $env:ProgramFiles 'Rainmeter\Rainmeter.exe'
        $Own
    )
    $candidates | Where-Object { Test-Suitable $_ $Own } | Select-Object -First 1
}

function Get-SkinFolder([string]$Engine) {
    $folder = Split-Path $Engine
    $ini = Join-Path $folder 'Rainmeter.ini'
    $skins = Join-Path $folder 'Skins'
    if (-not (Test-Path -LiteralPath $ini -PathType Leaf)) {
        $ini = Join-Path $env:APPDATA 'Rainmeter\Rainmeter.ini'
        $skins = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Rainmeter\Skins'
    }
    if (Test-Path -LiteralPath $ini -PathType Leaf) {
        $section = [regex]::Match([IO.File]::ReadAllText($ini), '(?im)^\[Rainmeter\]\s*\r?\n(?<body>[^\[]*)').Groups['body'].Value
        $path = [regex]::Match($section, '(?im)^\s*SkinPath\s*=\s*(.+?)\s*$').Groups[1].Value.Trim('"')
        if ($path) {
            $path = [Environment]::ExpandEnvironmentVariables($path)
            $skins = if ([IO.Path]::IsPathRooted($path)) { $path } else { Join-Path (Split-Path $ini) $path }
        }
    }
    $skins
}

# Replaces the program files and keeps the user's settings.
function Copy-Skin([string]$Source, [string]$Skins, [string]$Saved) {
    $target = Join-Path $Skins 'LimitsMeter'
    foreach ($file in Get-ChildItem -LiteralPath $Source -Recurse -File) {
        $relative = $file.FullName.Substring($Source.TrimEnd('\').Length + 1)
        $out = Join-Path $target $relative
        [void](New-Item (Split-Path $out) -ItemType Directory -Force)
        if ($relative -eq $settingsName) {
            if (Test-Path -LiteralPath $out) { continue }
            if ($Saved -and (Test-Path -LiteralPath $Saved)) { Copy-Item -LiteralPath $Saved -Destination $out; continue }
        }
        Copy-Item -LiteralPath $file.FullName -Destination $out -Force
    }
    foreach ($name in $obsolete) {
        $old = Join-Path $target $name
        if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Force }
    }
    $target
}

function Send-Bang([string]$Engine, [string[]]$Bang) {
    # Not -Wait: it also waits for everything the program has started.
    $process = Start-Process -FilePath $Engine -ArgumentList $Bang -WorkingDirectory (Split-Path $Engine) -PassThru
    [void]$process.WaitForExit(10000)
}

function Stop-Engine($Process) {
    $path = $Process.Path
    Send-Bang $path '!Quit'
    if (-not $Process.WaitForExit(10000)) { throw 'Rainmeter did not close. Close it from the tray and try again.' }
}

function Invoke-Action {
    $own = Join-Path $App 'Rainmeter\Rainmeter.exe'
    $saved = Join-Path $env:LOCALAPPDATA 'LimitsMeter\SteamSettings.inc'
    $note = Join-Path $App 'installed.txt' # Line 1: engine, line 2: folder of the skin.
    $running = @(Get-RunningEngines)
    switch ($Action) {
        'Find' {
            $bad = @($running | Where-Object { -not (Test-Suitable $_.Path $own) })
            if ($bad.Count) { return 3, [string]$bad[0].Path }
            $engine = if ($running.Count) { $running[0].Path } else { Find-Engine $own }
            if ($engine) { return 0, $engine } else { return 2, '' }
        }
        'Close' {
            foreach ($process in $running) { if (-not (Test-Suitable $process.Path $own)) { Stop-Engine $process } }
            return 0, ''
        }
        'Install' {
            $engine = if ($running.Count) { $running[0].Path } else { Find-Engine $own }
            if (-not $engine) {
                $process = Start-Process $Setup -ArgumentList "/S /PORTABLE=1 /RESTART=0 /D=$(Split-Path $own)" -Wait -PassThru
                if ($process.ExitCode -or -not (Test-Engine $own)) { throw "Rainmeter setup failed ($($process.ExitCode))" }
                $engine = $own
                $ini = Join-Path (Split-Path $own) 'Rainmeter.ini'
                # Prepared settings: only our widget opens, without the sample skins of a first start.
                [IO.File]::WriteAllText($ini, "[Rainmeter]`r`nLogging=0`r`n`r`n[LimitsMeter]`r`nActive=1`r`nWindowX=40`r`nWindowY=40`r`n")
            }
            $skin = Copy-Skin (Join-Path $App 'skin') (Get-SkinFolder $engine) $saved
            [IO.File]::WriteAllLines($note, [string[]]@($engine, $skin))
            if (-not $running.Count) {
                Start-Process $engine -WorkingDirectory (Split-Path $engine)
                Start-Sleep 4
            }
            Send-Bang $engine '!RefreshApp'
            Start-Sleep 2
            Send-Bang $engine '!ActivateConfig', 'LimitsMeter', 'SteamMeter.ini'
            return 0, $engine
        }
        'Remove' {
            if (-not (Test-Path -LiteralPath $note)) { return 0, '' }
            $engine, $skin = @(Get-Content -LiteralPath $note -Encoding UTF8)[0, 1]
            $process = $running | Where-Object Path -EQ $engine | Select-Object -First 1
            if ($process) {
                Send-Bang $engine '!DeactivateConfig', 'LimitsMeter'
                Start-Sleep 1
                if ($engine -eq $own) { Stop-Engine $process }
            }
            # Only a folder that is certainly ours is deleted. Settings of the user are kept aside.
            if ($skin -and (Split-Path $skin -Leaf) -eq 'LimitsMeter' -and (Test-Path -LiteralPath (Join-Path $skin 'SteamMeter.ini'))) {
                $settings = Join-Path $skin $settingsName
                if (Test-Path -LiteralPath $settings) {
                    [void](New-Item (Split-Path $saved) -ItemType Directory -Force)
                    Copy-Item -LiteralPath $settings -Destination $saved -Force
                }
                Remove-Item -LiteralPath $skin -Recurse -Force
            }
            return 0, ''
        }
    }
}

if (-not $Action) { return }
try { $code, $text = Invoke-Action }
catch { $code = 1; $text = $_.Exception.Message }
if ($Result) { [IO.File]::WriteAllText($Result, [string]$text, (New-Object Text.UTF8Encoding($true))) }
exit $code
