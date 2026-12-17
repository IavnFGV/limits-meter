using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using LimitsMeter.Core;

namespace LimitsMeter.App;

internal sealed partial class HistoryWindow : Window
{
    private readonly History history;
    private readonly Func<long> clock;
    private readonly Action<bool> savePaper;
    private readonly bool demo;
    private readonly HistoryChart chart = new();
    private HistoryPalette palette = HistoryPalette.Dark;
    private bool pending, closed;

    public HistoryWindow(History? history, Meter meter, bool paper, Action<bool> savePaper)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        this.savePaper = savePaper;
        demo = meter.Demo;
        clock = demo ? () => now : () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        this.history = demo ? HistoryDemo.Create(now) : history ?? new History(null, now);
        InitializeComponent();
        ChartHost.Children.Add(chart);
        PaperOption.IsChecked = paper;
        DarkOption.IsChecked = !paper;
        ApplyTheme(paper);
        foreach (var choice in new[] { CodexOption, ClaudeOption, WeekOption, ShortOption, RecentOption, AllOption })
            choice.Checked += (_, _) => QueueRebuild();
        DarkOption.Checked += (_, _) => ThemeChanged(false);
        PaperOption.Checked += (_, _) => ThemeChanged(true);
        this.history.Changed += SampleChanged;
        chart.SizeChanged += (_, _) => QueueRebuild();
        DpiChanged += (_, _) => QueueRebuild();
        SourceInitialized += (_, _) => ApplyFrame();
        Loaded += (_, _) => QueueRebuild();
        Closed += (_, _) =>
        {
            closed = true;
            this.history.Changed -= SampleChanged;
        };
    }

    private Service Selection => ClaudeOption.IsChecked == true ? Service.Claude : Service.Codex;

    private void SampleChanged(Service service)
    {
        if (service == Selection) QueueRebuild();
    }

    private void ThemeChanged(bool paper)
    {
        ApplyTheme(paper);
        savePaper(paper);
        QueueRebuild();
    }

    private void ApplyTheme(bool paper)
    {
        palette = paper ? HistoryPalette.Paper : HistoryPalette.Dark;
        Resources["HistoryBackground"] = palette.Background;
        Resources["HistorySurface"] = palette.Surface;
        Resources["HistoryInk"] = palette.Ink;
        Resources["HistoryMuted"] = palette.Muted;
        Resources["HistoryLine"] = palette.Line;
        Resources["HistorySelected"] = palette.Selected;
        Resources["HistoryTrace"] = palette.Trace;
        Resources["HistoryEven"] = palette.Even;
        Resources["HistoryForecast"] = palette.Forecast;
        Kicker.Text = $"LIMITS METER  /  {(demo ? "ДЕМО" : paper ? "БУМАЖНАЯ ЛЕНТА" : "ИСТОРИЯ")}";
        Heading.Text = paper ? "Самописец лимитов" : "История лимитов";
        Heading.FontFamily = new FontFamily(paper ? "Georgia" : "Segoe UI");
        ApplyFrame();
    }

    private void ApplyFrame() => Native.TintedTitle(new WindowInteropHelper(this).Handle,
        palette.IsPaper ? Color.FromRgb(51, 40, 30) : Color.FromRgb(21, 26, 34),
        palette.IsPaper ? Color.FromRgb(249, 232, 199) : Color.FromRgb(232, 239, 248));

    private void QueueRebuild()
    {
        if (pending || closed) return;
        pending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            pending = false;
            if (!closed) Rebuild();
        });
    }

    private void Rebuild()
    {
        if (chart.ActualWidth <= 0 || chart.ActualHeight <= 0) return;
        var shortPeriod = ShortOption.IsChecked == true;
        RecentOption.Content = shortPeriod ? "Последние 24 часа" : "Последние 7 дней";
        var all = AllOption.IsChecked == true;
        var now = clock();
        var plot = HistoryPlot.Build(history.Samples(Selection), shortPeriod ? HistoryPeriod.Short : HistoryPeriod.Weekly,
            all ? HistoryRange.All : HistoryRange.Recent, now, chart.Columns);
        chart.Rebuild(plot, palette);
        FirstStat.Text = FormatDate(plot.First);
        LastStat.Text = FormatDate(plot.Last);
        LeftStat.Text = plot.Last is { } last ? $"{Percent(last.Left)} / {Percent(plot.Minimum!.Value)}" : "—";
        CountStat.Text = plot.Count.ToString("N0", HistoryChart.Russian);
        var note = plot.Count switch
        {
            0 => all ? "Для этого лимита пока нет записей." : "В этом диапазоне нет записей. Попробуйте открыть всю историю.",
            1 => "Пока есть только один замер. Для графика нужны новые записи.",
            _ when plot.Forecast.Count == 0 => "Недостаточно данных текущего периода для прогноза.",
            _ when plot.Forecast[^1].At < now => "Прогноз построен от последней записи и не показывает текущий остаток.",
            _ => "Прогноз продолжает расход от последней записи до сброса."
        };
        Status.Text = plot.Count < 2 ? note : $"{note} Пропуск может означать простой или выключенный виджет.";
        AutomationProperties.SetName(chart, $"График остатков {Selection}. {Status.Text}");
    }

    private static string FormatDate(HistoryPoint? point) => point is not { } at ? "—"
        : DateTimeOffset.FromUnixTimeSeconds((long)at.At).LocalDateTime.ToString("dd.MM.yy HH:mm", CultureInfo.InvariantCulture);

    private static string Percent(double value) => value.ToString("0.#", HistoryChart.Russian) + "%";
}
