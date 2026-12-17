using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using AppSupport;

namespace LimitsMeter.App;

/// <summary>Installed version, the newest one, what changed in it and how to get it.</summary>
public partial class UpdatePage : UserControl
{
    private Updates? updates;
    private Action? exit;
    private CancellationTokenSource? transfer;
    private VerifiedUpdate? verified;
    private DownloadProgress progress;
    private string? problem;
    private bool canInstall, installing;

    public UpdatePage() => InitializeComponent();

    internal event Action? Changed;

    /// <param name="exit">Closes the program: the new files come only after that.</param>
    internal void Use(Updates value, Action exit)
    {
        (updates, this.exit, canInstall) = (value, exit, value.Installer.CanInstall);
        Draw();
    }

    internal void Stop() => transfer?.Cancel();

    public void Begin()
    {
        if (updates!.Checker.State is UpdateState.NotChecked or UpdateState.Failed) _ = CheckAsync();
    }

    private async Task CheckAsync()
    {
        if (transfer != null || installing) return;
        var check = updates!.Checker.CheckAsync();
        (verified, problem, progress) = (null, null, default);
        Draw();
        await check;
        Draw();
        Changed?.Invoke();
    }

    private void Draw()
    {
        var (checker, version) = (updates!.Checker, updates.App.Version);
        var newest = checker.Newest;
        var available = checker.State == UpdateState.Available;
        StateText.Text = installing ? "Готовимся к установке" : verified != null ? "Обновление готово"
            : progress.Checking ? "Проверяем установщик" : transfer != null ? "Скачиваем обновление" : checker.State switch
        {
            UpdateState.Available => newest!.Version.Product == version.Product ? $"Есть сборка {newest.Version.Build}" : $"Вышла версия {Title(newest.Version)}",
            UpdateState.Latest => "У вас последняя версия",
            UpdateState.NoReleases => "Доступных выпусков пока нет",
            UpdateState.Failed => "Не удалось проверить обновления",
            _ => "Проверяем…",
        };
        StateText.SetResourceReference(TextBlock.ForegroundProperty, checker.State == UpdateState.Failed ? "Warning" : "Ink");
        InstalledText.Text = $"Установлена {Title(version)}";
        if (available && newest!.Published is { } date) InstalledText.Text += $". Новая вышла {date.LocalDateTime:d MMMM}";
        NotesText.Text = Plain(newest?.Notes ?? "");
        Show(Notes, NotesText.Text != "");
        var active = transfer != null || installing;
        Show(DownloadButton, !active && available);
        DownloadButton.Content = !canInstall ? "Скачать в браузере" : verified != null ? "Установить" : progress.Done > 0 ? "Продолжить" : "Обновить";
        Show(CancelButton, transfer != null);
        Show(ManualButton, canInstall && available);
        Show(ProgressPanel, progress.Done > 0);
        Bar.Value = progress.Total is > 0 and var total ? (double)progress.Done / total : 0;
        Amounts.Text = progress.Total is > 0 and var all ? $"{Size(progress.Done)} из {Size(all)}" : $"Скачано {Size(progress.Done)}";
        CheckButton.IsEnabled = !active && checker.State != UpdateState.Checking;
        HowText.Text = problem ?? (installing ? "Виджет закроется и откроется снова после установки."
            : canInstall && available ? "Виджет сам скачает установщик, проверит его и поставит. Настройки сохранятся."
            : available ? "Скачайте установщик и запустите его. Настройки сохранятся."
            : "Программа спрашивает у GitHub только список версий. О вас ничего не отправляется.");
        HowText.SetResourceReference(TextBlock.ForegroundProperty, problem == null ? "Muted" : "Warning");
    }

    internal static string Title(BuildVersion version) => version.Released ? $"{version.Product}, сборка {version.Build}" : $"{version.Product}, собрана вручную";

    private static string Size(long bytes) => $"{bytes / 1048576.0:0.0} МБ";

    /// <summary>Release notes are Markdown; headings and bold marks are only noise here.</summary>
    private static string Plain(string notes) => string.Join("\n", notes.Replace("\r", "").Replace("**", "").Split('\n')
        .Select(line => line.StartsWith('#') ? line.TrimStart('#', ' ') : line.StartsWith("- ") ? "• " + line[2..] : line));

    private static void Show(UIElement element, bool visible) => element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    private void Check(object sender, RoutedEventArgs e) => _ = CheckAsync();

    private async void Update(object sender, RoutedEventArgs e)
    {
        if (!canInstall)
        {
            Manual(sender, e);
            return;
        }
        if (verified == null && !await DownloadAsync(updates!.Checker.Newest!.Version)) return;
        await InstallAsync();
    }

    private async Task<bool> DownloadAsync(BuildVersion version)
    {
        problem = null;
        using var cancel = transfer = new CancellationTokenSource();
        var samples = new Progress<DownloadProgress>(value =>
        {
            if (transfer != cancel) return;
            progress = value;
            Draw();
        });
        Draw();
        try { verified = await updates!.Download.DownloadAsync(version, samples, cancel.Token); }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { problem = "Скачивание остановлено. Его можно продолжить."; }
        catch (UpdateException error)
        {
            problem = error.Message;
            if (error.Kind is "ChecksumMismatch" or "Checksums" or "Size") progress = default; // It starts from the beginning.
        }
        finally
        {
            transfer = null;
            progress = progress with { Checking = false };
            Draw();
        }
        return verified != null;
    }

    private async Task InstallAsync()
    {
        (installing, problem) = (true, null);
        Draw();
        try
        {
            using var prepared = await updates!.Installer.PrepareAsync(verified!);
            try
            {
                await updates.Installer.ArmAsync(prepared);
                updates.Installer.Commit(prepared);
                exit!();
            }
            finally
            {
                try { prepared.StandardInput.Close(); }
                catch (IOException) { } // It has already gone.
            }
        }
        catch (UpdateException error)
        {
            problem = error.Message;
            if (error.Kind == "VerifyBeforeLaunch") (verified, progress) = (null, default);
        }
        finally
        {
            installing = false;
            Draw();
        }
    }

    private void Cancel(object sender, RoutedEventArgs e) => transfer?.Cancel();

    private void Manual(object sender, RoutedEventArgs e) => Open(updates!.Checker.Newest!.Download);

    private void OpenRelease(object sender, RoutedEventArgs e) =>
        Open(updates!.Checker.Newest?.Page ?? new Uri($"https://github.com/{updates.App.Repo}/releases"));

    private static void Open(Uri address) => Process.Start(new ProcessStartInfo(address.ToString()) { UseShellExecute = true })?.Dispose();
}
