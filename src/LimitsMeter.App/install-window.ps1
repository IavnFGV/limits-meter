# Started by InstallWindow. The program is closed and its files are being replaced, so nothing from its folder is opened here.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
$say = [IO.File]::ReadAllText("$PSScriptRoot\window.json") | ConvertFrom-Json

# Into the memory at once: nothing stays on the disk and nothing is held.
function Read-Sheet($name, $count) {
    $bytes = New-Object IO.MemoryStream (, [IO.File]::ReadAllBytes("$PSScriptRoot\$name"))
    $sheet = [Windows.Media.Imaging.BitmapFrame]::Create($bytes, 'None', 'OnLoad')
    [IO.File]::Delete("$PSScriptRoot\$name")
    $height = $sheet.PixelHeight / $count
    for ($i = 0; $i -lt $count; $i++) {
        $part = New-Object Windows.Media.Imaging.CroppedBitmap $sheet, (New-Object Windows.Int32Rect 0, ($i * $height), $sheet.PixelWidth, $height)
        $part.Freeze()
        $part
    }
}

function Add-Layer($box) {
    $image = New-Object Windows.Controls.Image
    $image.Stretch = 'Fill'
    $image.Width = $box[2]
    $image.Height = $box[3]
    [Windows.Controls.Canvas]::SetLeft($image, $box[0])
    [Windows.Controls.Canvas]::SetTop($image, $box[1])
    [void]$canvas.Children.Add($image)
    $image
}

$levels = @(Read-Sheet 'water.png' $say.levels)
$cold = @(Read-Sheet 'cold.png' $say.turns)
$lit = @(Read-Sheet 'lit.png' $say.turns)
$labels = @(Read-Sheet 'label.png' 101)
$canvas = New-Object Windows.Controls.Canvas
$water = Add-Layer $say.water
$card = Add-Layer @(0, 0, $say.width, $say.height)
$card.Source = @(Read-Sheet 'card.png' 1)[0]
$engine = Add-Layer $say.engine
$label = Add-Layer $say.label
$water.Source = $levels[0]
$engine.Source = $cold[0]

$window = New-Object Windows.Window
$window.Title = $say.title
$window.Icon = $card.Source
$window.WindowStyle = 'None'
$window.ResizeMode = 'NoResize'
$window.AllowsTransparency = $true
$window.Background = [Windows.Media.Brushes]::Transparent
$window.Width = $say.width
$window.Height = $say.height
$window.ShowActivated = $false
$window.Topmost = $true
$window.Content = $canvas
if ($null -ne $say.x) { $window.Left = $say.x; $window.Top = $say.y } else { $window.WindowStartupLocation = 'CenterScreen' }

[Console]::WriteLine('READY')
if ([Console]::ReadLine() -cne 'SHOW') { return }

$clock = [Diagnostics.Stopwatch]::StartNew()
$now = @{ Last = 0.0; Looked = 0.0; Share = -1; Level = 0.0; Turn = 0.0; Gone = $null; Idle = $null }

# The installer writes into the receipt how it has ended, the opened program takes it away.
function Test-Over($time) {
    if ($time -gt 900) { return $true }
    if (-not [IO.File]::Exists($say.receipt)) {
        if ($null -eq $now.Gone) { $now.Gone = $time }
        $opened = Get-Process -Name $say.process -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 -and $_.Path -eq $say.exe }
        return [bool]$opened -or $time - $now.Gone -gt 4 # A hidden widget has only its icon.
    }
    try { $lines = [IO.File]::ReadAllLines($say.receipt) } catch { return $false }
    if ($lines.Count -eq 3 -and $lines[1] -eq 'Pending' -and (Get-Process -Id $lines[2] -ErrorAction SilentlyContinue)) { $now.Idle = $null; return $false }
    if ($null -eq $now.Idle) { $now.Idle = $time }
    $time - $now.Idle -gt 10
}

function Read-Share {
    try {
        $file = New-Object IO.FileStream $say.progress, 'Open', 'Read', 'ReadWrite, Delete'
        try { $text = (New-Object IO.StreamReader $file).ReadToEnd() } finally { $file.Dispose() }
    }
    catch { return } # Not there yet, or it is being written just now.
    $value = 0
    if (-not [int]::TryParse($text, [ref]$value) -or $value -lt 0 -or $value -gt 100 -or $value -eq $now.Share) { return }
    $now.Share = $value
    $label.Source = $labels[$value]
    $window.Title = "$($say.title), $value %"
}

function Step-Engine($time) {
    $passed = [Math]::Min(.2, $time - $now.Last)
    $now.Last = $time
    # The water goes after the number softly: the news come in steps.
    if ($now.Share -ge 0) { $now.Level += ($now.Share / 100 - $now.Level) * (1 - [Math]::Exp(-6 * $passed)) }
    $water.Source = $levels[[int][Math]::Round($now.Level * ($levels.Count - 1))]
    $ready = $now.Share -eq 100 -and $now.Level -gt .99
    $now.Turn = ($now.Turn + $passed / $(if ($ready) { 1.4 } else { 4 })) % 1
    $frames = if ($ready) { $lit } else { $cold }
    $engine.Source = $frames[[int][Math]::Floor($now.Turn * $frames.Count)]
}

$timer = New-Object Windows.Threading.DispatcherTimer 'Render'
$timer.Interval = [TimeSpan]::FromMilliseconds(35)
$timer.Add_Tick({
    $time = $clock.Elapsed.TotalSeconds
    Step-Engine $time
    Read-Share
    if ($time - $now.Looked -lt .25) { return }
    $now.Looked = $time
    if (Test-Over $time) { $window.Close() }
})
$window.Add_ContentRendered({
    $window.Topmost = $false # Above the program that is closing, but not above a question of the installer.
    try { [Console]::WriteLine('SHOWN') } catch { }
})
$timer.Start()
[void]$window.ShowDialog()
$timer.Stop()
