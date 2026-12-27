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
    private Asking? asking;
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
    internal void Use(Func<Settings> current, Func<Settings, bool> apply, Func<bool> peekKeyAvailable, Func<Service, double?> share, Asking asking)
    {
        this.asking = asking;
        asking.Meter.Changed += DrawAsking;
        (this.current, this.apply, this.peekKeyAvailable, this.share) = (current, apply, peekKeyAvailable, share);
        Draw();
    }

    internal void Stop() => asking!.Meter.Changed -= DrawAsking;

    internal void Draw()
    {
        var settings = current!();
        drawing = true;
        AutostartBox.IsChecked = Autostart.On;
        TopmostBox.IsChecked = settings.Topmost;
        MotionBox.IsChecked = !settings.Paused;
        NotificationsBox.IsChecked = settings.Notifications;
        WatchBox.IsChecked = settings.Watch;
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
        DrawAsking();
    }

    private void DrawAsking()
    {
        var meter = asking!.Meter;
        AskButton.IsEnabled = !meter.Busy;
        WatchText.Text = WatchLine(meter.Held, meter.FromBoard);
        var (own, programs, questions) = asking.Expense.Today();
        CostTable.Children.Clear();
        CostTable.RowDefinitions.Clear();
        string[][] lines =
        [
            ["", "Виджет", "Программы для вопросов"],
            ["Процессор", Processor(own), Processor(programs)],
            ["Память", Memory(own), Memory(programs)],
            ["Прочитано с диска", Size(own.Read), Size(programs.Read)],
            ["Интернет", $"около {Size(own.Traffic)}", $"около {Size(programs.Traffic)}"],
            ["Вопросов", "–", $"{questions.Values.Sum()}"],
        ];
        for (var row = 0; row < lines.Length; row++)
        {
            CostTable.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var column = 0; column < 3; column++)
            {
                var cell = new TextBlock { Text = lines[row][column], FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 16, 4) };
                if (row == 0 || column == 0) cell.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                CostTable.Children.Add(cell);
            }
        }
        CostText.Text = CostLine(questions);
    }

    internal static string WatchLine(Hold held, bool board) => held switch
    {
        Hold.Off => "Сейчас виджет никого не спрашивает. Видны последние числа, рядом – сколько времени прошло.",
        Hold.Metered => "Сеть лимитная, поэтому виджет никого не спрашивает. Видны последние числа. Спросить можно кнопкой.",
        _ when board => "Спрашивает Очанка, сам виджет никого не запускает.",
        _ => "Claude виджет спрашивает раз в 5 минут, Antigravity – раз в 15, только пока вы в них работаете. Остаток Codex берёт из его журнала. Никто не работает – никого не спрашивает.",
    };

    internal static string CostLine(IReadOnlyDictionary<Service, int> questions) =>
        (questions.Values.Sum() == 0 ? "" : $"Спрошено: {string.Join(", ", questions.Where(item => item.Value > 0).Select(item => $"{item.Key} – {item.Value}"))}. ")
        + "Процессор, память и диск измерены. Интернет посчитан по числу вопросов, без скачивания обновлений.";

    private static string Processor(Bill bill) => $"{Number(bill.Processor)} с, {(bill.Share is > 0 and < .001 ? "меньше 0,1" : Number(bill.Share * 100))} % ядра";
    private static string Memory(Bill bill) => bill.MostMemory == 0 ? "0 МБ" : $"{Size(bill.Memory)}, было до {Size(bill.MostMemory)}";
    internal static string Size(long bytes) => bytes == 0 ? "0 МБ" : bytes < 104858 ? "0,1 МБ" : bytes < 1L << 30 ? $"{Number(bytes / 1048576.0)} МБ" : $"{Number(bytes / 1073741824.0)} ГБ";
    private static string Number(double value) => value.ToString(value < 10 ? "0.#" : "0", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));

    private void Ask(object sender, RoutedEventArgs e) => asking!.AskNow();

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
            Topmost = TopmostBox.IsChecked == true, Paused = MotionBox.IsChecked != true, Notifications = NotificationsBox.IsChecked == true, Watch = WatchBox.IsChecked == true,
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
