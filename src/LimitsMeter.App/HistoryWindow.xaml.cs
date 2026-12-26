using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using LimitsMeter.Core;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.App;

internal sealed partial class HistoryWindow : Window
{
    private readonly History history;
    private readonly Func<long> clock;
    private readonly Action<bool> savePaper;
    private readonly Func<CancellationToken, Task<Dictionary<Service, string>>>? readAccounts;
    private readonly CancellationTokenSource lifetime = new();
    private readonly bool demo;
    private readonly Meter meter;
    private readonly Costs? costs;
    private readonly DispatcherTimer costsCheck = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly HistoryChart chart = new();
    private sealed record AccountChoice(string Label, string? Account = null, bool All = false);
    private static readonly AccountChoice AllAccounts = new("Все аккаунты", All: true);
    private readonly Dictionary<Service, AccountChoice> selectedAccounts = [];
    private HistoryPalette palette = HistoryPalette.Dark;
    private bool pending, closed;

    public HistoryWindow(History? history, Meter meter, bool paper, Action<bool> savePaper,
        Func<CancellationToken, Task<Dictionary<Service, string>>>? readAccounts = null, Costs? costs = null)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        this.savePaper = savePaper;
        this.readAccounts = readAccounts;
        demo = meter.Demo;
        this.meter = meter;
        this.costs = demo ? Costs.Demo(now) : costs;
        clock = demo ? () => now : () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        this.history = demo ? HistoryDemo.Create(now) : history ?? new History(null, now);
        InitializeComponent();
        ChartHost.Children.Add(chart);
        PaperOption.IsChecked = paper;
        DarkOption.IsChecked = !paper;
        ApplyTheme(paper);
        UpdateLegacyButton();
        foreach (var choice in new[] { WeekOption, ShortOption, RecentOption, AllOption })
            choice.Checked += (_, _) => QueueRebuild();
        CodexOption.Checked += (_, _) => { RebuildAccountList(); QueueRebuild(); };
        ClaudeOption.Checked += (_, _) => { RebuildAccountList(); QueueRebuild(); };
        AntigravityOption.Checked += (_, _) => { RebuildAccountList(); QueueRebuild(); };
        DarkOption.Checked += (_, _) => ThemeChanged(false);
        PaperOption.Checked += (_, _) => ThemeChanged(true);
        this.history.Changed += SampleChanged;
        meter.Changed += DrawCosts; // The credits come with the limits.
        foreach (var choice in new[] { CodexOption, ClaudeOption, AntigravityOption }) choice.Checked += (_, _) => DrawCosts();
        if (this.costs is { } sums)
        {
            sums.Changed += CostsChanged;
            costsCheck.Tick += async (_, _) => await sums.Refresh(looking: true);
            Loaded += async (_, _) => { costsCheck.Start(); await sums.Refresh(looking: true); };
        }
        PreparePrices();
        DrawCosts();
        chart.SizeChanged += (_, _) => QueueRebuild();
        DpiChanged += (_, _) => QueueRebuild();
        SourceInitialized += (_, _) => ApplyFrame();
        Loaded += (_, _) => { RebuildAccountList(); QueueRebuild(); };
        Closed += (_, _) =>
        {
            closed = true;
            lifetime.Cancel();
            lifetime.Dispose();
            this.history.Changed -= SampleChanged;
            meter.Changed -= DrawCosts;
            costsCheck.Stop();
            if (this.costs != null) this.costs.Changed -= CostsChanged;
        };
    }

    private Service Selection => ClaudeOption.IsChecked == true ? Service.Claude : AntigravityOption.IsChecked == true ? Service.Antigravity : Service.Codex;
    private AccountChoice SelectedAccount => AccountOption.SelectedItem as AccountChoice ?? AllAccounts;

    private void SampleChanged(Service service, string? account)
    {
        if (service != Selection) return;
        if (!AccountOption.Items.OfType<AccountChoice>().Any(item => !item.All && item.Account == account)) RebuildAccountList();
        if (SelectedAccount.All || account == SelectedAccount.Account) QueueRebuild();
    }

    /// <summary>Fills the account drop-down for the currently chosen service.</summary>
    private void RebuildAccountList()
    {
        var choices = new List<AccountChoice> { AllAccounts };
        var known = history.Accounts(Selection).Concat(SpendingAccounts(Selection)).Distinct(StringComparer.OrdinalIgnoreCase);
        choices.AddRange(known.Order(StringComparer.OrdinalIgnoreCase)
            .Select(account => new AccountChoice(account ?? (Selection == Service.Antigravity ? LimitModel.OwnGroup : "Без аккаунта"), account)));
        var want = selectedAccounts.GetValueOrDefault(Selection, Selection == Service.Antigravity ? new(LimitModel.OwnGroup) : AllAccounts); // Its groups of limits have nothing in common.
        AccountOption.ItemsSource = choices;
        AccountOption.SelectedItem = choices.Contains(want) ? want : AllAccounts;
    }

    private void AccountChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (AccountOption.SelectedItem is not AccountChoice item) return;
        selectedAccounts[Selection] = item;
        DrawCosts();
        QueueRebuild();
    }

    private void UpdateLegacyButton() => AssignLegacy.Visibility = !demo && readAccounts != null && LimitModel.Services.Any(service => history.LegacyCount(service) > 0)
        ? Visibility.Visible : Visibility.Collapsed;

    private async void AssignLegacyClicked(object sender, RoutedEventArgs e)
    {
        if (readAccounts == null) return;
        AssignLegacy.IsEnabled = false;
        var stop = lifetime.Token;
        const string title = "Привязка старых замеров";
        try
        {
            var accounts = await readAccounts(stop);
            if (closed) return;
            var targets = new Dictionary<Service, string>();
            var summary = new List<string>();
            foreach (var service in LimitModel.Services)
            {
                var count = history.LegacyCount(service);
                if (count == 0) continue;
                if (accounts.TryGetValue(service, out var account))
                {
                    targets[service] = account;
                    summary.Add($"{service}: {count} → {account}");
                }
                else summary.Add($"{service}: {count} останутся без аккаунта — текущий аккаунт не определён.");
            }
            var preview = string.Join("\n", summary);
            if (targets.Count == 0)
            {
                MessageBox.Show(this, preview, title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show(this, $"{preview}\n\nПродолжайте, только если эти замеры сделаны под указанными аккаунтами. Будет создана резервная копия.",
                title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes || closed) return;
            var (assigned, backup) = history.AssignLegacyAccounts(targets, clock());
            UpdateLegacyButton();
            RebuildAccountList();
            QueueRebuild();
            MessageBox.Show(this, assigned > 0 ? $"Привязано замеров: {assigned}.\nРезервная копия: {backup}" : "Нет записей для переноса.",
                title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (!closed) MessageBox.Show(this, "Не удалось перенести замеры: файл истории занят или закрыт для записи. Закройте программы, в которых он открыт, и попробуйте ещё раз.", title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { if (!closed) AssignLegacy.IsEnabled = true; }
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
        Heading.Text = PricesChosen ? "История цен" : paper ? "Самописец лимитов" : "История лимитов";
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
        if (PricesChosen) { DrawPrices(); return; }
        if (chart.ActualWidth <= 0 || chart.ActualHeight <= 0) return;
        var shortPeriod = ShortOption.IsChecked == true;
        RecentOption.Content = shortPeriod ? "Последние 24 часа" : "Последние 7 дней";
        var all = AllOption.IsChecked == true;
        var now = clock();
        var account = SelectedAccount;
        var rows = account.All ? history.AllSamples(Selection) : history.Samples(Selection, account.Account);
        var plot = HistoryPlot.Build(rows, shortPeriod ? HistoryPeriod.Short : HistoryPeriod.Weekly,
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
            _ when plot.MixedAccounts => "Замеры разных аккаунтов показаны точками. Выберите один аккаунт, чтобы увидеть его график и прогноз.",
            _ when plot.Forecast.Count == 0 => "Недостаточно данных текущего периода для прогноза.",
            _ when plot.Forecast[^1].At < now => "Прогноз построен от последней записи и не показывает текущий остаток.",
            _ => "Прогноз продолжает расход от последней записи до сброса."
        };
        Status.Text = plot.Count < 2 || plot.MixedAccounts ? note : $"{note} Пропуск может означать простой или выключенный виджет.";
        AutomationProperties.SetName(chart, $"График остатков {Selection}. {Status.Text}");
    }

    /// <summary>Antigravity does not tell whose request it was.</summary>
    private IReadOnlyList<string?> SpendingAccounts(Service service) => service == Service.Antigravity || costs == null ? [] : costs.Accounts(service);

    private void CostsChanged()
    {
        if (SpendingAccounts(Selection).Any(email => !AccountOption.Items.OfType<AccountChoice>().Any(item => !item.All && string.Equals(item.Account, email, StringComparison.OrdinalIgnoreCase)))) RebuildAccountList();
        DrawCosts();
    }

    private void DrawCosts()
    {
        CostPanel.Visibility = costs == null ? Visibility.Collapsed : Visibility.Visible;
        if (costs == null || closed) return;
        var service = Selection;
        var today = new DateTimeOffset(DateTimeOffset.FromUnixTimeSeconds(clock()).LocalDateTime.Date).ToUnixTimeSeconds();
        var account = service == Service.Antigravity || PricesChosen || SelectedAccount.All ? null : new AccountFilter(SelectedAccount.Account);
        var (now, all, first) = (clock(), costs.Total(service, 0, account), costs.First(service));
        var waiting = !costs.Known && first == null;
        CostToday.Text = Show(costs.Total(service, today, account));
        CostWeek.Text = Show(costs.Total(service, now - 7 * 86400, account));
        CostMonth.Text = Show(costs.Total(service, now - 30 * 86400, account));
        CostAll.Text = Show(all);
        CostSince.Text = first is { } start ? $"С {Spending.DayOf(start).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}" : "Всё время";
        var credits = service == Service.Codex ? meter.Demo ? 134.1 : meter.Model[service].Now.Credits : null;
        CreditsPanel.Visibility = credits == null ? Visibility.Collapsed : Visibility.Visible;
        CreditsLeft.Text = credits is { } left ? $"{left.ToString("N0", HistoryChart.Russian)} ≈ {Money(left * Costs.DollarsPerCredit)}" : "";

        var notes = new List<string>();
        if (waiting) notes.Add("Считаю по журналам программы, в первый раз это может занять минуту.");
        else if (all.Tokens == 0) notes.Add(account == null ? "В журналах этой программы на компьютере расхода нет." : "На этом компьютере расхода этого аккаунта нет.");
        else
        {
            var accounts = SpendingAccounts(service);
            notes.Add($"По журналам на этом компьютере, {(account == null ? "все аккаунты вместе" : account.Email ?? "расход, у которого аккаунт определить не удалось")}. По подписке эти деньги не списываются. Цены от {costs.PricesOf(service).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}, обновляются сами; прежний расход считается по прежним ценам.");
            if (account == null && accounts.Count > 1)
                notes.Add($"За 30 дней: {string.Join(", ", accounts.Select(email => (Email: email, costs.Total(service, now - 30 * 86400, new(email)).Dollars)).Where(item => item.Dollars > 0).Select(item => $"{item.Email ?? "без аккаунта"} {Money(item.Dollars)}"))}.");
            if (costs.NewPrices(service) is { Count: > 0 } changed)
                notes.Add($"Новая цена: {string.Join(", ", changed.Select(price => $"{price.Model} с {price.From.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}"))}.");
            if (service == Service.Antigravity) notes.Add("У Antigravity расчёт приблизительный.");
            if (all.Unpriced.Count > 0) notes.Add($"Не вошло, цена неизвестна: {string.Join(", ", all.Unpriced.Select(item => $"{(item.Key == "?" ? "модель не названа" : item.Key)} ({Tokens(item.Value)})"))}.");
        }
        CostNote.Text = string.Join(" ", notes);

        string Show(Sum sum) => waiting ? "…" : Money(sum.Dollars);
        static string Money(double dollars) => "$" + dollars.ToString(dollars < 100 ? "N2" : "N0", HistoryChart.Russian);
        static string Tokens(long count) => count >= 1_000_000 ? $"{(count / 1e6).ToString("0.#", HistoryChart.Russian)} млн токенов" : $"{count.ToString("N0", HistoryChart.Russian)} токенов";
    }

    private static string FormatDate(HistoryPoint? point) => point is not { } at ? "—"
        : DateTimeOffset.FromUnixTimeSeconds((long)at.At).LocalDateTime.ToString("dd.MM.yy HH:mm", CultureInfo.InvariantCulture);

    private static string Percent(double value) => value.ToString("0.#", HistoryChart.Russian) + "%";
}
