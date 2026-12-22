using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LimitsMeter.Core;

namespace LimitsMeter.App;

/// <summary>Choices about the widget. Each one works at once, there is nothing to confirm.</summary>
public partial class WidgetPage : UserControl
{
    private static readonly int[] Sizes = [75, 100, 125, 150, 175, 200, 250, 300];
    private static readonly string[] Shortcuts = ["Отключена", .. Enumerable.Range('A', 26).Select(key => $"Ctrl+Alt+{(char)key}")];
    private Func<Settings>? current;
    private Func<Settings, bool>? apply;
    private Func<bool>? peekKeyAvailable;
    private Func<Service, double?>? share;
    private bool drawing;

    public WidgetPage()
    {
        InitializeComponent();
        PeekKeyBox.ItemsSource = Shortcuts;
    }

    /// <param name="apply">False when the choice works but could not be saved.</param>
    internal void Use(Func<Settings> current, Func<Settings, bool> apply, Func<bool> peekKeyAvailable, Func<Service, double?> share)
    {
        (this.current, this.apply, this.peekKeyAvailable, this.share) = (current, apply, peekKeyAvailable, share);
        Draw();
    }

    internal void Draw()
    {
        var settings = current!();
        drawing = true;
        AutostartBox.IsChecked = Autostart.On;
        TopmostBox.IsChecked = settings.Topmost;
        MotionBox.IsChecked = !settings.Paused;
        NotificationsBox.IsChecked = settings.Notifications;
        (CodexBox.IsChecked, ClaudeBox.IsChecked) = (settings.CodexShown, settings.ClaudeShown);
        KeepOne();
        ViewBox.SelectedIndex = settings.SimpleView ? 1 : 0;
        PeekKeyBox.SelectedIndex = settings.PeekKey == "" ? 0 : settings.PeekKey[0] - 'A' + 1;
        SizeBox.ItemsSource = Sizes.Append(settings.Size).Distinct().Order().Select(size => $"{size} %").ToArray();
        SizeBox.SelectedItem = $"{settings.Size} %";
        (CodexNameBox.Text, ClaudeNameBox.Text) = (settings.CodexName, settings.ClaudeName);
        (CodexColorBox.Text, ClaudeColorBox.Text) = (settings.CodexColor, settings.ClaudeColor);
        ShareBox.Text = $"{settings.BoilerShare}";
        MeasuredText.Text = "По вашей истории: " + string.Join(", ", LimitModel.Services.Select(service =>
            $"{service} — {(share!(service) is { } part ? $"{part * 100:0} %" : "пока мало данных")}")) + ".";
        drawing = false;
        DrawColors();
        DrawShortcut();
    }

    /// <summary>The last one cannot be switched off.</summary>
    private void KeepOne() => (CodexBox.IsEnabled, ClaudeBox.IsEnabled) = (ClaudeBox.IsChecked == true, CodexBox.IsChecked == true);

    private void DrawColors()
    {
        foreach (var (box, swatch) in new[] { (CodexColorBox, CodexSwatch), (ClaudeColorBox, ClaudeSwatch) })
            swatch.Background = Settings.ColorOf(box.Text) is { } color ? new SolidColorBrush(color) : Brushes.Transparent;
    }

    private void ColorTyped(object sender, RoutedEventArgs e)
    {
        if (drawing) return;
        DrawColors();
        if (Settings.ColorOf(((TextBox)sender).Text) != null) Edited(sender, e); // Half a color is not a choice yet.
    }

    private void Edited(object sender, RoutedEventArgs e)
    {
        if (drawing || current == null) return;
        var old = current();
        var changed = old with
        {
            Topmost = TopmostBox.IsChecked == true, Paused = MotionBox.IsChecked != true, Notifications = NotificationsBox.IsChecked == true,
            CodexShown = CodexBox.IsChecked == true, ClaudeShown = ClaudeBox.IsChecked == true,
            SimpleView = ViewBox.SelectedIndex == 1,
            PeekKey = PeekKeyBox.SelectedIndex <= 0 ? "" : ((char)('A' + PeekKeyBox.SelectedIndex - 1)).ToString(),
            Size = int.Parse(((string)SizeBox.SelectedItem).TrimEnd(' ', '%')),
            CodexName = Text(CodexNameBox, old.CodexName), ClaudeName = Text(ClaudeNameBox, old.ClaudeName),
            CodexColor = Settings.ColorOf(CodexColorBox.Text) != null ? CodexColorBox.Text : old.CodexColor,
            ClaudeColor = Settings.ColorOf(ClaudeColorBox.Text) != null ? ClaudeColorBox.Text : old.ClaudeColor,
            BoilerShare = int.TryParse(ShareBox.Text, out var share) ? Math.Clamp(share, 0, 100) : old.BoilerShare,
        };
        if (changed != old)
        {
            Tell(apply!(changed));
            KeepOne();
            DrawShortcut();
        }

        static string Text(TextBox box, string usual) => box.Text.Trim() is { Length: > 0 } text ? text : usual;
    }

    private void Restore(object sender, RoutedEventArgs e)
    {
        var usual = new Settings();
        Tell(apply!(current!() with { CodexName = usual.CodexName, ClaudeName = usual.ClaudeName, CodexColor = usual.CodexColor, ClaudeColor = usual.ClaudeColor }));
        Draw();
    }

    private void Tell(bool saved) => ProblemText.Text = saved ? "" : "Не удалось сохранить настройки: файл занят или папка закрыта для записи. До выхода они будут действовать.";

    private void DrawShortcut() => PeekKeyWarning.Visibility = peekKeyAvailable!() ? Visibility.Collapsed : Visibility.Visible;

    private void SwitchAutostart(object sender, RoutedEventArgs e)
    {
        if (drawing || current == null) return;
        try { Autostart.On = AutostartBox.IsChecked == true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            ProblemText.Text = "Windows не разрешила изменить автозапуск.";
        }
        drawing = true;
        AutostartBox.IsChecked = Autostart.On;
        drawing = false;
    }
}
