using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AppSupport;
using LimitsMeter.App;

namespace LimitsMeter.Tests;

/// <summary>What is seen while an update is being installed and after it has failed. With PAGES_FOLDER the moments are left there as pictures.</summary>
[Collection("windows")]
public sealed class InstallTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("limits install ").FullName;
    private string Progress => Path.Combine(folder, "a.progress");
    private string Receipt => Path.Combine(folder, "a.txt");

    public void Dispose()
    {
        try { Directory.Delete(folder, true); }
        catch (IOException) { } // PowerShell may still be leaving it, and the reason of a failure is more useful.
    }

    [Theory]
    [InlineData("opened")] // The new version has taken the receipt.
    [InlineData("failed")] // Nobody works any more and nobody has opened the program.
    public void The_picture_stays_while_the_installer_works(string end) => OnWindowThread(async () =>
    {
        using var window = await InstallWindow.PrepareAsync(new(Path.Combine(folder, "window"), Receipt, Progress, Path.Combine(folder, "app", "Nobody.exe")),
            "сборка 25", 1, still: end == "failed", new Point(-20000, -20000)); // Not in the way of whoever sits here.
        await File.WriteAllLinesAsync(Receipt, ["v1.0.0-build.0002", "Pending", $"{Environment.ProcessId}"]);
        await window.ShowAsync();
        using var shell = Process.GetProcessById(window.Id);
        await Task.Delay(1000);
        await Title("Ставим обновление");
        await File.WriteAllTextAsync(Progress, "64");
        await Title("Ставим обновление, 64 %");
        await File.WriteAllTextAsync(Progress, ""); // The installer is just writing.
        await Task.Delay(300);
        await File.WriteAllTextAsync(Progress, "100");
        await Title("Ставим обновление, 100 %");
        await Task.Delay(1500);
        Assert.False(shell.HasExited); // The program is not open yet.
        Assert.Equal(["window.json", "window.ps1"], Directory.GetFiles(Path.Combine(folder, "window")).Select(Path.GetFileName).Order());
        if (end == "opened") File.Delete(Receipt);
        else await File.WriteAllLinesAsync(Receipt, ["v1.0.0-build.0002", "Install:5", "1"]);
        await shell.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));

        async Task Title(string words)
        {
            for (var i = 0; i < 50 && shell.MainWindowTitle != words; i++, shell.Refresh()) await Task.Delay(100);
            Assert.Equal(words, shell.MainWindowTitle);
        }
    });

    [Fact]
    public void A_picture_that_was_not_shown_goes_away() => OnWindowThread(async () =>
    {
        Process shell;
        using (var window = await InstallWindow.PrepareAsync(new(Path.Combine(folder, "window"), Receipt, Progress, "Nobody.exe"), "сборка 25", 1, still: true, null))
            shell = Process.GetProcessById(window.Id);
        using (shell) await shell.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
    });

    [Fact]
    public void The_water_rises_and_the_fire_is_lit_at_the_end() => OnWindowThread(() =>
    {
        var art = new InstallArt(1, "сборка 25");
        var levels = Colors(art.Sheet(InstallArt.WaterArea, 3, (canvas, i) => art.Water(canvas, i / 2.0)));
        Assert.Equal(3, levels.Distinct().Count());
        var engine = Colors(art.Sheet(InstallArt.EngineArea, 4, (canvas, i) => art.Engine(canvas, i switch { 1 => .5, 3 => 1, _ => 0 }, i == 2)));
        Assert.Equal(3, engine.Distinct().Count());
        Assert.Equal(engine[0], engine[3]); // The end of a turn is its beginning.

        if (Environment.GetEnvironmentVariable("PAGES_FOLDER") is { Length: > 0 } pages)
            foreach (var (name, desk) in new[] { ("dark", Color.FromRgb(24, 28, 34)), ("light", Color.FromRgb(226, 232, 238)) }) Keep(art, Path.Combine(pages, $"install-{name}.png"), desk);
        return Task.CompletedTask;

        static string[] Colors(BitmapSource sheet)
        {
            var pixels = new byte[sheet.PixelWidth * sheet.PixelHeight * 4];
            sheet.CopyPixels(pixels, sheet.PixelWidth * 4, 0);
            var frames = sheet.PixelHeight / (sheet.PixelHeight % InstallArt.EngineArea.Height == 0 ? (int)InstallArt.EngineArea.Height : (int)InstallArt.WaterArea.Height);
            return [.. pixels.Chunk(pixels.Length / frames).Select(frame => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(frame)))];
        }

        static void Keep(InstallArt _, string file, Color desk)
        {
            const double scale = 1.5, gap = 24;
            var art = new InstallArt(scale, "сборка 25");
            var moments = new[] { (0, .08, false), (.25, .33, false), (.5, .58, false), (.75, .83, false), (1, .2, true), (1, .62, true) };
            var (width, height) = (InstallArt.Whole.Width + gap, InstallArt.Whole.Height + gap);
            var sheet = art.Sheet(new Rect(0, 0, 3 * width + gap, 2 * height + gap), 1, (canvas, _) =>
            {
                canvas.DrawRectangle(new SolidColorBrush(desk), null, new Rect(0, 0, 3 * width + gap, 2 * height + gap));
                for (var i = 0; i < moments.Length; i++)
                {
                    canvas.PushTransform(new TranslateTransform(gap + i % 3 * width, gap + i / 3 * height));
                    art.Moment(canvas, moments[i].Item1, moments[i].Item2, moments[i].Item3);
                    canvas.Pop();
                }
            });
            using var stream = File.Create(file);
            new PngBitmapEncoder { Frames = { BitmapFrame.Create(sheet) } }.Save(stream);
        }
    });

    [Fact]
    public void After_a_failure_the_page_offers_the_report() => OnWindowThread(() =>
    {
        var styles = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var theme in new[] { "Dark", "Styles" })
            styles.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/LimitsMeter;component/Themes/{theme}.xaml") });
        try
        {
            var app = new AppInfo("limits-meter", "owner/sample", "Sample", folder, new BuildVersion(0, 2, 0, 5), null);
            var journal = new Journal(app);
            var page = new UpdatePage();
            page.Use(new Updates(app, new UpdateChecker(app), new UpdateDownload(app, journal), new UpdateInstall(app, journal, folder, demo: false)), () => { });
            var button = (Button)page.FindName("ReportButton");
            Assert.Equal(Visibility.Collapsed, button.Visibility);
            page.Failed("Установщик не завершил обновление.");
            Assert.Equal((Visibility.Visible, "Обновление не установилось"), (button.Visibility, ((TextBlock)page.FindName("StateText")).Text));
            string? told = null;
            page.Reported += words => told = words;
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var message = new FeedbackPage();
            message.Use(new Feedback(app, journal, null));
            message.Problem(told!);
            Assert.Contains("Установщик не завершил", ((TextBox)message.FindName("MessageBox")).Text);
            Assert.True(((Button)message.FindName("SendButton")).IsEnabled);
        }
        finally { styles.Resources.MergedDictionaries.Clear(); }
        return Task.CompletedTask;
    });

    [Fact]
    public void A_failed_installation_tells_why_and_not_who()
    {
        var app = new AppInfo("sample", "owner/sample", "Sample", folder, new BuildVersion(0, 2, 0, 5), null);
        var root = Path.Combine(folder, "My Games");
        var (journal, install) = (new Journal(app), new UpdateInstall(app, new Journal(app), root, demo: false));
        Directory.CreateDirectory(Path.GetDirectoryName(install.Receipt)!);
        File.WriteAllLines(install.SetupLog, ["1   Setup command line: /DIR=\"" + root + "\"", "2   Original: C:\\Users\\Кто Нибудь\\a.exe",
            "3   -- File entry --", "4   Dest filename: C:\\secret.txt", $"5   User name: {Environment.UserName}", "6   Exception message:", "    No space"]);
        File.WriteAllLines(install.Receipt, [app.Version.Tag, "Install:5", "0"]);
        Assert.NotNull(install.TakeResult(relaunched: false)!.Value.Error);
        var report = Feedback.Describe(new Feedback(app, journal, null).Build(true, "", null));
        foreach (var kept in new[] { "Setup exit code 5", "No space", "{app}", "{user}" }) Assert.Contains(kept, report);
        foreach (var gone in new[] { "My Games", "Кто Нибудь", "secret.txt", $"User name: {Environment.UserName}" }) Assert.DoesNotContain(gone, report);
        Assert.False(File.Exists(install.SetupLog));

        // It is open, but the installer has stumbled: the user is not told, the journal is.
        File.WriteAllLines(install.SetupLog, ["1   Runtime error (at 7:201)"]);
        File.WriteAllLines(install.Receipt, [app.Version.Tag, "Pending", "0"]);
        Assert.Null(install.TakeResult(relaunched: true)!.Value.Error);
        Assert.Contains("AfterInstall", journal.Read());
    }

    private static void OnWindowThread(Func<Task> work)
    {
        Exception? error = null;
        var sta = new Thread(() =>
        {
            LimitsMeter.App.App.AnswerHere();
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.BeginInvoke(async () =>
            {
                try { await work(); }
                catch (Exception caught) { error = caught; }
                finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal); }
            });
            Dispatcher.Run();
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
    }
}
