using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LimitsMeter.App;
using LimitsMeter.Core;

namespace LimitsMeter.Tests;

[Collection("windows")] // One after another: windows share the styles of the application.
public sealed class HistoryPlotTests
{
    private const long Now = 1_798_000_000;

    [Fact]
    public void Migration_preserves_the_original_and_only_assigns_pre_upgrade_rows()
    {
        var folder = Directory.CreateTempSubdirectory("limits-meter-migration-").FullName;
        var path = Path.Combine(folder, "history.csv");
        try
        {
            File.WriteAllText(path, $"{Now - 900},Codex,90,,100,\n{Now - 600},Claude,80,,70,\n{Now - 300},Codex,another,99,,100,\npartial tail");
            var history = new History(path, Now);
            history.Add(Service.Codex, new(80, Short: 40, State: ReadingState.Ok), Now);
            const string codex = "текущий,\nаккаунт";
            var accounts = new Dictionary<Service, string> { [Service.Codex] = codex, [Service.Claude] = "claude@example.com" };
            var original = File.ReadAllBytes(path);
            Assert.Equal(1, history.LegacyCount(Service.Codex));
            Assert.Equal(3, history.AllSamples(Service.Codex).Count);

            var (count, backup) = history.AssignLegacyAccounts(accounts, Now);
            Assert.Equal(2, count);
            Assert.Equal(original, File.ReadAllBytes(backup!));
            Assert.Equal(Now - 900, Assert.Single(history.Samples(Service.Codex, codex)).At);
            Assert.Equal(Now - 600, Assert.Single(history.Samples(Service.Claude, accounts[Service.Claude])).At);
            Assert.Equal(Now, Assert.Single(history.Samples(Service.Codex)).At);
            Assert.Single(history.Samples(Service.Codex, "another"));

            history.Add(Service.Codex, new(80, Short: 40, State: ReadingState.Ok, Account: codex), Now + 300);
            var reloaded = new History(path, Now + 300);
            Assert.Equal(0, reloaded.LegacyCount(Service.Claude));
            Assert.Equal(0, reloaded.LegacyCount(Service.Codex));
            Assert.Equal((0, (string?)null), reloaded.AssignLegacyAccounts(accounts, Now + 300));
            Assert.Equal(new[] { Now - 900, Now - 300, Now, Now + 300 }, reloaded.AllSamples(Service.Codex).Select(row => row.At));
            Assert.Contains("partial tail", File.ReadAllLines(path));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void All_accounts_shows_snapshots_without_fitting_a_shared_forecast()
    {
        var history = new History(null, Now);
        var sample = new Reading(Short: 90, ShortReset: Now + 3600, State: ReadingState.Ok, Account: "first");
        history.Add(Service.Codex, sample, Now - 900);
        history.Add(Service.Codex, sample with { Account = "second", Short = 55 }, Now - 600);
        history.Add(Service.Codex, sample with { Short = 60 }, Now);
        var overview = HistoryPlot.Build(history.AllSamples(Service.Codex), HistoryPeriod.Short, HistoryRange.All, Now, 800);
        Assert.True(overview.MixedAccounts);
        Assert.Equal(3, overview.Count);
        Assert.Equal(new[] { 90.0, 55, 60 }, overview.Recorded.Select(row => row.Left));
        Assert.Empty(overview.Forecast);
        Assert.Empty(overview.Even);

        var selected = HistoryPlot.Build(history.Samples(Service.Codex, "first"), HistoryPeriod.Short, HistoryRange.All, Now, 800);
        Assert.False(selected.MixedAccounts);
        Assert.NotEmpty(selected.Forecast);
    }

    [Fact]
    public void The_cache_keeps_old_and_partial_samples_and_recovers_from_a_truncated_tail()
    {
        var folder = Directory.CreateTempSubdirectory("limits-meter-chart-").FullName;
        var path = Path.Combine(folder, "usage.csv");
        try
        {
            var old = Now - 51 * 86400;
            var contents = $"{Now - 600},Claude,39.5,,81,\n{old},Claude,22,,66,\n{old},Codex,90,,95,\n{Now},Claude,NaN,,101,\nnot quite";
            File.WriteAllText(path, contents);
            var history = new History(path, Now);
            Assert.Equal(contents, File.ReadAllText(path));
            Assert.Equal(new[] { old, Now - 600 }, history.Samples(Service.Claude).Select(sample => sample.At));
            var changed = new List<Service>();
            history.Changed += (service, _) => changed.Add(service);
            history.Add(Service.Claude, new(36.5, State: ReadingState.Ok), Now);
            history.Add(Service.Claude, new(36.5, State: ReadingState.Ok), Now + 300);
            history.Add(Service.Claude, new(36.5, Now + 86400, State: ReadingState.Ok), Now + 600);
            Assert.Equal(new[] { Service.Claude, Service.Claude }, changed);
            Assert.StartsWith(contents + "\n", File.ReadAllText(path));
            var reloaded = new History(path, Now + 600);
            Assert.Equal(4, reloaded.Samples(Service.Claude).Count);
            Assert.Equal(36.5, reloaded.Samples(Service.Claude)[^1].Reading.Weekly);
            Assert.Null(reloaded.Samples(Service.Claude)[^1].Reading.Short);
            Assert.Single(reloaded.Samples(Service.Codex));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Range_and_period_select_their_own_records_and_honor_the_recording_start()
    {
        var history = new History(null, Now);
        var old = Now - 42 * 86400;
        history.Add(Service.Codex, new(40, Short: 30, State: ReadingState.Ok), old);
        history.Add(Service.Codex, new(50, State: ReadingState.Ok), Now - 2 * 86400);
        history.Add(Service.Codex, new(Short: 20, State: ReadingState.Ok), Now - 500);
        history.Add(Service.Claude, new(80, Short: 70, State: ReadingState.Ok), Now);

        var rows = history.Samples(Service.Codex);
        var all = HistoryPlot.Build(rows, HistoryPeriod.Weekly, HistoryRange.All, Now, 800);
        Assert.Equal(old, all.Start);
        Assert.Equal(2, all.Count);
        Assert.Equal(new HistoryPoint(old, 40), all.First);
        Assert.Equal(50, all.Last!.Value.Left);
        var recent = HistoryPlot.Build(rows, HistoryPeriod.Weekly, HistoryRange.Recent, Now, 800);
        Assert.Equal(Now - LimitModel.Week, recent.Start);
        Assert.Equal(1, recent.Count);
        var shorter = HistoryPlot.Build(rows, HistoryPeriod.Short, HistoryRange.Recent, Now, 800);
        Assert.Equal(Now - 86400, shorter.Start);
        Assert.Equal(new HistoryPoint(Now - 500, 20), shorter.Last);
        Assert.Equal(1, shorter.Count);
        Assert.Empty(shorter.Forecast);
        Assert.Empty(shorter.Even);
    }

    [Fact]
    public void Reset_is_vertical_and_forecast_is_based_on_the_latest_window_and_starts_at_the_last_sample()
    {
        var reset = Now - 1500;
        var next = reset + LimitModel.FiveHours;
        var history = new History(null, Now);
        Add(reset - 200, 8, reset);
        Add(reset + 300, 89, next);
        Add(reset + 900, 45, next);
        var plot = HistoryPlot.Build(history.Samples(Service.Codex), HistoryPeriod.Short, HistoryRange.All, Now, 800);

        Assert.Equal(new[] { 8.0, 100.0 }, plot.Recorded.Where(point => point.At == reset).Select(point => point.Left));
        Assert.Contains(plot.Even, point => point.At == reset && point.Left == 0);
        Assert.Contains(plot.Even, point => point.At == reset && point.Left == 100);
        Assert.Equal(plot.Last, plot.Forecast[0]);
        Assert.Equal(reset + 900 + (45 * 600 / 44.0), plot.Forecast[1].At, 6);
        Assert.Equal(new HistoryPoint(next, 0), plot.Forecast[^1]);

        void Add(long at, double left, long deadline) => history.Add(Service.Codex, new(Short: left, ShortReset: deadline, State: ReadingState.Ok), at);
    }

    [Fact]
    public void A_long_gap_after_a_known_reset_is_not_drawn_as_one_long_slope()
    {
        var reset = Now - 9 * 3600;
        var history = new History(null, Now);
        history.Add(Service.Claude, new(Short: 30, ShortReset: reset, State: ReadingState.Ok), reset - 1200);
        history.Add(Service.Claude, new(Short: 20, ShortReset: Now + 1200, State: ReadingState.Ok), Now);
        var plot = HistoryPlot.Build(history.Samples(Service.Claude), HistoryPeriod.Short, HistoryRange.All, Now, 800);
        Assert.True(plot.Recorded[^1].BreakBefore);
        Assert.Empty(plot.Forecast);
    }

    [Theory]
    [InlineData(50, 15)]
    [InlineData(40, 10)]
    [InlineData(.5, .15)]
    [InlineData(.0125, .005)]
    [InlineData(0, .00025)]
    public void Four_even_steps_hold_the_highest_price(double highest, double step) => Assert.Equal(step, PriceChart.NiceStep(highest), 9);

    [Fact]
    public void Dense_history_keeps_extremes_without_creating_geometry_for_every_record()
    {
        var history = new History(null, Now);
        const int count = 30000;
        for (var i = 0; i < count; i++)
        {
            var left = i % 100 != 0 ? 50 + i % 2 : 1;
            history.Add(Service.Codex, new(Weekly: left, State: ReadingState.Ok), Now - count + i);
        }
        var plot = HistoryPlot.Build(history.Samples(Service.Codex), HistoryPeriod.Weekly, HistoryRange.All, Now, 200);
        Assert.Equal(count, plot.Count);
        Assert.InRange(plot.Recorded.Count, 200, 800);
        Assert.Contains(plot.Recorded, point => point.Left == 1);
        Assert.Contains(plot.Recorded, point => point.Left == 51);
        Assert.Equal(plot.Last!.Value.Left, plot.Recorded[^1].Left);
    }

    [Fact]
    public void Synthetic_history_has_every_service_and_ranges_and_renders_in_both_themes()
    {
        var demo = HistoryDemo.Create(Now);
        foreach (var service in LimitModel.Services)
        foreach (var period in Enum.GetValues<HistoryPeriod>())
        {
            var all = HistoryPlot.Build(demo.Samples(service), period, HistoryRange.All, Now, 650);
            var recent = HistoryPlot.Build(demo.Samples(service), period, HistoryRange.Recent, Now, 650);
            Assert.True(all.First!.Value.At < recent.First!.Value.At);
            Assert.True(all.Count > recent.Count);
            Assert.NotEmpty(all.Even);
        }
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var chart = new HistoryChart();
                chart.Measure(new(680, 300));
                chart.Arrange(new Rect(0, 0, 680, 300));
                var plot = HistoryPlot.Build(demo.Samples(Service.Codex), HistoryPeriod.Weekly, HistoryRange.Recent, Now, chart.Columns);
                var dark = Render(HistoryPalette.Dark);
                var paper = Render(HistoryPalette.Paper);
                Assert.NotEqual(dark, paper);
                var saved = new List<bool>();
                var meter = new Meter(true, () => Now, _ => throw new InvalidOperationException(), () => throw new InvalidOperationException());
                var window = new HistoryWindow(null, meter, paper: true, saved.Add);
                var darkChoice = Assert.IsType<RadioButton>(window.FindName("DarkOption"));
                var paperChoice = Assert.IsType<RadioButton>(window.FindName("PaperOption"));
                Assert.True(paperChoice.IsChecked);
                Assert.Empty(saved); // Loading the preference doesn't cause a redundant write.
                Assert.StartsWith("$", Assert.IsType<TextBlock>(window.FindName("CostWeek")).Text);
                Assert.Equal(Visibility.Visible, Assert.IsType<StackPanel>(window.FindName("CreditsPanel")).Visibility);
                Assert.IsType<RadioButton>(window.FindName("ClaudeOption")).IsChecked = true;
                Assert.Equal(Visibility.Collapsed, Assert.IsType<StackPanel>(window.FindName("CreditsPanel")).Visibility);
                CheckPrices(window);
                darkChoice.IsChecked = true;
                Assert.Equal(new[] { false }, saved);
                window.Close();

                var history = new History(null, Now);
                const string account = "long-account-name-for-testing@example.com";
                history.Add(Service.Codex, new(80, State: ReadingState.Ok, Account: account), Now);
                var liveMeter = new Meter(false, () => Now, _ => throw new InvalidOperationException(), () => throw new InvalidOperationException());
                var liveWindow = new HistoryWindow(history, liveMeter, paper: true, _ => { });
                try
                {
                    liveWindow.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    var combo = Assert.IsType<ComboBox>(liveWindow.FindName("AccountOption"));
                    AssertLabel("Все аккаунты");
                    combo.SelectedIndex = 1;
                    AssertLabel(account);
                    Assert.IsType<RadioButton>(liveWindow.FindName("DarkOption")).IsChecked = true;
                    AssertLabel(account);

                    void AssertLabel(string expected)
                    {
                        combo.Measure(new(212, 40));
                        combo.Arrange(new Rect(0, 0, 212, 40));
                        combo.UpdateLayout();
                        var presenter = Assert.IsType<ContentPresenter>(combo.Template.FindName("AccountLabel", combo));
                        var text = Assert.IsType<TextBlock>(VisualTreeHelper.GetChild(presenter, 0));
                        Assert.Equal(expected, text.Text);
                        Assert.Equal(TextTrimming.CharacterEllipsis, text.TextTrimming);
                    }
                }
                finally { liveWindow.Close(); }

                static void CheckPrices(HistoryWindow window)
                {
                    Choose("PricesView");
                    Assert.Equal(Visibility.Collapsed, Assert.IsType<Grid>(window.FindName("ChartHost")).Visibility);
                    Choose("CodexOption");
                    Assert.Equal(4, Marked().Length); // The models at work.
                    var sol = Marked().Single(row => Name(row) == "gpt-5.6-sol");
                    Assert.Contains("$4", (string)sol.ToolTip); // It was cheaper for a while.
                    var color = sol.Tag;
                    Click(Marked().First(row => row != sol));
                    Assert.Equal(3, Marked().Length);
                    Assert.Same(color, Marked().Single(row => Name(row) == "gpt-5.6-sol").Tag);
                    while (Marked().Length < 8) Click(Rows().First(row => row.IsChecked == false));
                    Assert.DoesNotContain(Rows(), row => row.IsChecked == false && row.IsEnabled);
                    Choose("OutputPrice");
                    Assert.Contains("$30", (string)Marked().Single(row => Name(row) == "gpt-5.6-sol").ToolTip);
                    Choose("LimitsView");
                    Assert.Equal(Visibility.Visible, Assert.IsType<Grid>(window.FindName("ChartHost")).Visibility);
                    Assert.Equal(Visibility.Collapsed, Assert.IsType<DockPanel>(window.FindName("PricePanel")).Visibility);

                    void Choose(string name) => Assert.IsType<RadioButton>(window.FindName(name)).IsChecked = true;
                    CheckBox[] Rows() => [.. Assert.IsType<StackPanel>(window.FindName("PriceList")).Children.OfType<CheckBox>()];
                    CheckBox[] Marked() => [.. Rows().Where(row => row.IsChecked == true)];
                    static string Name(CheckBox row) => ((TextBlock)((DockPanel)row.Content).Children[1]).Text;
                    static void Click(CheckBox row) => row.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                }

                byte[] Render(HistoryPalette palette)
                {
                    chart.Rebuild(plot, palette);
                    chart.UpdateLayout();
                    var image = new RenderTargetBitmap(680, 300, 96, 96, PixelFormats.Pbgra32);
                    image.Render(chart);
                    var sample = new byte[4];
                    image.CopyPixels(new Int32Rect(1, 1, 1, 1), sample, 4, 0);
                    Assert.Equal(255, sample[3]);
                    return sample;
                }
            }
            catch (Exception caught) { error = caught; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
    }
}
