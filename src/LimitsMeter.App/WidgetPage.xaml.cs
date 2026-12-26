using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LimitsMeter.Core;
using LimitsMeter.Core.Pasta;

namespace LimitsMeter.App;

/// <summary>Choices about the widget. Each one works at once, there is nothing to confirm.</summary>
public partial class WidgetPage : UserControl
{
    private static readonly int[] Sizes = [75, 100, 125, 150, 175, 200, 250, 300], PanelSizes = [75, 100, 125, 150, 175, 200];
    private static readonly string[] Shortcuts = ["Отключена", .. Enumerable.Range('A', 26).Select(key => $"Ctrl+Alt+{(char)key}")];
    private Func<Settings>? current;
    private Func<Settings, bool>? apply;
    private Func<bool>? peekKeyAvailable;
    private Func<Service, double?>? share;
    private readonly Dictionary<Service, ServiceRow> rows = [];
    private bool drawing;

    public WidgetPage()
    {
        InitializeComponent();
        PeekKeyBox.ItemsSource = Shortcuts;
        CostumeBox.ItemsSource = Script.Costumes.Select(costume => costume.Name).Prepend("По календарю").ToArray();
        foreach (var service in LimitModel.Services)
        {
            var row = new ServiceRow(service.ToString());
            row.Changed += () => Edited(row, new RoutedEventArgs());
            row.Choose += () => new EaterWindow(service, current!, value => apply!(value)) { Owner = Window.GetWindow(this) }.ShowDialog();
            rows[service] = row;
            ServiceList.Children.Add(row);
        }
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
        foreach (var (service, row) in rows) row.Look = settings.Of(service);
        KeepOne();
        SimpleBox.IsChecked = settings.SimpleView;
        CostumeBox.SelectedIndex = settings.Costume is { } costume ? 1 + Array.FindIndex(Script.Costumes, item => item.Id == costume) : 0;
        PeekKeyBox.SelectedIndex = settings.PeekKey == "" ? 0 : settings.PeekKey[0] - 'A' + 1;
        SizeBox.ItemsSource = Sizes.Append(settings.Size).Distinct().Order().Select(size => $"{size} %").ToArray();
        SizeBox.SelectedItem = $"{settings.Size} %";
        PanelSizeBox.ItemsSource = PanelSizes.Append(settings.PanelSize).Distinct().Order().Select(size => $"{size} %").ToArray();
        PanelSizeBox.SelectedItem = $"{settings.PanelSize} %";
        ShareBox.Text = $"{settings.BoilerShare}";
        MeasuredText.Text = "По вашей истории: " + string.Join(", ", LimitModel.Services.Select(service =>
            $"{service} — {(share!(service) is { } part ? $"{part * 100:0} %" : "пока мало данных")}")) + ".";
        drawing = false;
        DrawShortcut();
    }

    /// <summary>The last one cannot be switched off.</summary>
    private void KeepOne()
    {
        var only = rows.Values.Count(row => row.Look.Shown) == 1;
        foreach (var row in rows.Values) row.Fixed = only && row.Look.Shown;
    }

    private void Edited(object sender, RoutedEventArgs e)
    {
        if (drawing || current == null) return;
        var old = current();
        var changed = old with
        {
            Topmost = TopmostBox.IsChecked == true, Paused = MotionBox.IsChecked != true, Notifications = NotificationsBox.IsChecked == true,
            SimpleView = SimpleBox.IsChecked == true, Costume = CostumeBox.SelectedIndex > 0 ? Script.Costumes[CostumeBox.SelectedIndex - 1].Id : null,
            PeekKey = PeekKeyBox.SelectedIndex <= 0 ? "" : ((char)('A' + PeekKeyBox.SelectedIndex - 1)).ToString(),
            Size = int.Parse(((string)SizeBox.SelectedItem).TrimEnd(' ', '%')), PanelSize = int.Parse(((string)PanelSizeBox.SelectedItem).TrimEnd(' ', '%')),
            BoilerShare = int.TryParse(ShareBox.Text, out var share) ? Math.Clamp(share, 0, 100) : old.BoilerShare,
        };
        foreach (var (service, row) in rows) changed = changed.With(service, row.Look);
        if (changed != old)
        {
            Tell(apply!(changed));
            KeepOne();
            DrawShortcut();
        }
    }

    private void Restore(object sender, RoutedEventArgs e)
    {
        var usual = new Settings();
        var settings = current!();
        foreach (var service in rows.Keys)
            settings = settings.With(service, settings.Of(service) with { Name = usual.Of(service).Name, Color = usual.Of(service).Color });
        Tell(apply!(settings));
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
            ProblemText.Text = "Windows не разрешила изменить автозапуск. Возможно, это запретил администратор компьютера, спросите у него.";
        }
        drawing = true;
        AutostartBox.IsChecked = Autostart.On;
        drawing = false;
    }
}
