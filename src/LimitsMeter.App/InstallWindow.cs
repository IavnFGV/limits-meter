using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LimitsMeter.App;

/// <summary>
/// The engine on the screen while the files of the program are being replaced. PowerShell of Windows shows it, because nothing of the program may be open then.
/// It is only a picture of the work: when it cannot be shown, the update goes on without it.
/// </summary>
internal sealed class InstallWindow : IDisposable
{
    private static readonly TimeSpan Start = TimeSpan.FromSeconds(30), Answer = TimeSpan.FromSeconds(10); // A cold PowerShell on a busy computer is slow.
    private readonly Process process;

    private InstallWindow(Process process) => this.process = process;

    internal int Id => process.Id;

    /// <summary>What the window has to watch.</summary>
    /// <param name="Folder">For its own files, outside of the folder of the program.</param>
    /// <param name="Receipt">Lies there while the installation goes on.</param>
    /// <param name="Progress">The installer writes there how many percent are done.</param>
    /// <param name="Exe">The program that is to open again.</param>
    internal sealed record Watched(string Folder, string Receipt, string Progress, string Exe);

    /// <summary>Draws everything and starts the window, which is not seen yet.</summary>
    /// <param name="still">Without motion: the water and the numbers go on.</param>
    /// <param name="middle">Its centre in units of the main screen; null is the middle of that screen.</param>
    public static async Task<InstallWindow> PrepareAsync(Watched watched, string build, double scale, bool still, Point? middle)
    {
        var folder = Directory.CreateDirectory(watched.Folder).FullName;
        var art = new InstallArt(scale, build);
        var turns = still ? 1 : InstallArt.Turns;
        await Write("card.png", new(InstallArt.Whole), 1, (canvas, _) => art.Card(canvas));
        await Write("water.png", InstallArt.WaterArea, InstallArt.Levels, (canvas, i) => art.Water(canvas, i / (InstallArt.Levels - 1.0)));
        await Write("cold.png", InstallArt.EngineArea, turns, (canvas, i) => art.Engine(canvas, Turn(i), lit: false));
        await Write("lit.png", InstallArt.EngineArea, turns, (canvas, i) => art.Engine(canvas, Turn(i), lit: true));
        await Write("label.png", InstallArt.LabelArea, 101, art.Label);
        await File.WriteAllBytesAsync(Path.Combine(folder, "window.json"), JsonSerializer.SerializeToUtf8Bytes(new
        {
            title = "Ставим обновление", width = InstallArt.Whole.Width, height = InstallArt.Whole.Height, levels = InstallArt.Levels, turns,
            water = Box(InstallArt.WaterArea), engine = Box(InstallArt.EngineArea), label = Box(InstallArt.LabelArea),
            x = middle?.X - InstallArt.Whole.Width / 2, y = middle?.Y - InstallArt.Whole.Height / 2,
            receipt = watched.Receipt, progress = watched.Progress, exe = watched.Exe, process = Path.GetFileNameWithoutExtension(watched.Exe),
        }));
        using (var script = typeof(InstallWindow).Assembly.GetManifestResourceStream("install-window.ps1")!)
        using (var file = File.Create(Path.Combine(folder, "window.ps1"))) await script.CopyToAsync(file);

        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, WorkingDirectory = folder,
        };
        foreach (var word in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-STA", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(folder, "window.ps1") }) start.ArgumentList.Add(word);
        start.Environment.Remove("PSModulePath"); // That of PowerShell 7 hides the built-in commands.
        var window = new InstallWindow(Process.Start(start) ?? throw new IOException("PowerShell"));
        try { await window.Hear("READY", Start); }
        catch
        {
            window.Dispose();
            throw;
        }
        return window;

        static double Turn(int i) => .08 + (double)i / InstallArt.Turns;
        static double[] Box(Rect area) => [area.X, area.Y, area.Width, area.Height];

        async Task Write(string name, Rect area, int count, Action<DrawingContext, int> draw)
        {
            var sheet = art.Sheet(area, count, draw);
            await Task.Run(() =>
            {
                using var file = File.Create(Path.Combine(folder, name));
                new PngBitmapEncoder { Frames = { BitmapFrame.Create(sheet) } }.Save(file);
            });
            await Dispatcher.Yield(DispatcherPriority.Background); // The window of the program stays alive meanwhile.
        }
    }

    /// <summary>From now on it is seen and closes by itself: when the program has opened again, or when nobody works any more.</summary>
    public async Task ShowAsync()
    {
        await process.StandardInput.WriteLineAsync("SHOW");
        await process.StandardInput.FlushAsync();
        await Hear("SHOWN", Answer);
    }

    private async Task Hear(string word, TimeSpan patience)
    {
        if (await process.StandardOutput.ReadLineAsync().WaitAsync(patience) != word) throw new IOException("InstallWindow");
    }

    /// <summary>One that has not been shown goes away, a shown one stays.</summary>
    public void Dispose()
    {
        try { process.StandardInput.Close(); }
        catch (IOException) { }
        process.Dispose();
    }

    /// <summary>PowerShell counts in the scale of the main screen; on a screen with another one the place would be wrong, so it is left to Windows.</summary>
    public static Point? MiddleOf(Window? owner, double scale)
    {
        if (owner is not { IsVisible: true } || owner.WindowState == WindowState.Minimized || Math.Abs(GetDpiForSystem() / 96.0 - scale) > .01) return null;
        var pixels = owner.PointToScreen(new Point(owner.ActualWidth / 2, owner.ActualHeight / 2));
        return new(pixels.X / scale, pixels.Y / scale);
    }

    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
}
