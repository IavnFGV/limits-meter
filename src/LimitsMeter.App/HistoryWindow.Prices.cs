using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LimitsMeter.Core;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.App;

/// <summary>The other view of the window: how the prices of the models went.</summary>
internal sealed partial class HistoryWindow
{
    private const int UsualLines = 5;
    private readonly PriceChart priceChart = new();
    /// <summary>Models on the chart. The place is the color, so a model keeps it while the others come and go.</summary>
    private readonly Dictionary<Service, string?[]> shown = [];
    private readonly List<(PriceLine Line, TextBlock Value)> rows = [];
    private IReadOnlyList<(IReadOnlyList<Price> Prices, bool Used)> models = [];
    private string? strong;

    private bool PricesChosen => PricesView.IsChecked == true;

    private void PreparePrices()
    {
        PriceHost.Children.Add(priceChart);
        if (costs == null) ViewSwitch.Visibility = Visibility.Collapsed;
        foreach (var choice in new[] { LimitsView, PricesView }) choice.Checked += (_, _) => ShowView();
        foreach (var choice in new[] { InputPrice, OutputPrice, ReadPrice, WritePrice }) choice.Checked += (_, _) => DrawPrices();
        foreach (var choice in new[] { CodexOption, ClaudeOption, AntigravityOption }) choice.Checked += (_, _) => DrawPrices();
        if (costs != null)
        {
            costs.Changed += DrawPrices; // Not with every poll of the limits: the list would jump under the mouse.
            Closed += (_, _) => costs.Changed -= DrawPrices;
        }
        priceChart.SizeChanged += (_, _) => DrawPriceChart();
        priceChart.Pointed += ShowPricesOn;
    }

    private void ShowView()
    {
        var (limits, prices) = PricesChosen ? (Visibility.Collapsed, Visibility.Visible) : (Visibility.Visible, Visibility.Collapsed);
        foreach (var part in new UIElement[] { AccountOption, PeriodSwitch, RangeSwitch, ChartHost, LimitsLegend, LimitsStats }) part.Visibility = limits;
        PriceSwitch.Visibility = PricePanel.Visibility = prices;
        ApplyTheme(palette.IsPaper);
        DrawCosts(); // There is no choice of an account beside the prices.
        if (PricesChosen) DrawPrices();
        else QueueRebuild();
    }

    private void DrawPrices()
    {
        if (costs == null || closed || !PricesChosen) return;
        var service = Selection;
        models = costs.PriceHistory(service);
        if (!shown.TryGetValue(service, out var places))
        {
            // Until the logs are read nobody knows which models are at work: the newest ones stand in.
            var usual = models.Any(model => model.Used) ? models.Where(model => model.Used) : models.OrderByDescending(model => model.Prices[0].From);
            places = new string?[palette.Series.Count];
            foreach (var (name, place) in usual.Take(UsualLines).Select((model, place) => (model.Prices[0].Model, place))) places[place] = name;
            if (costs.Known) shown[service] = places;
        }

        rows.Clear();
        PriceList.Children.Clear();
        var full = places.All(name => name != null);
        foreach (var group in models.GroupBy(model => model.Used).OrderByDescending(group => group.Key))
        {
            PriceList.Children.Add(new TextBlock { Text = group.Key ? "Вы пользовались" : "Остальные", Style = (Style)FindResource("HistoryCaption"), Margin = new(4, PriceList.Children.Count == 0 ? 0 : 10, 0, 3) });
            foreach (var (prices, _) in group) PriceList.Children.Add(Row(prices, places, full));
        }
        ShowPricesOn(null);
        DrawPriceChart();
        var checkedOn = costs.PricesOf(service);
        Status.Text = $"Доллары за миллион токенов при обычной скорости, для запросов обычной длины. {(full ? "Больше восьми линий сразу не показать: снимите одну, чтобы добавить другую. " : "")}"
            + $"Ранние цены взяты из сохранённых копий официальных страниц, поэтому перемена могла случиться раньше отмеченного дня, иногда на несколько недель. Проверено {Date(checkedOn)}.";
        AutomationProperties.SetName(priceChart, $"График цен {service}. Цены моделей перечислены в списке рядом.");
    }

    private CheckBox Row(IReadOnlyList<Price> prices, string?[] places, bool full)
    {
        var name = prices[0].Model;
        var place = Array.IndexOf(places, name);
        var line = new PriceLine(name, place < 0 ? palette.Muted : palette.Series[place], Steps(prices));
        var value = new TextBlock { Margin = new(8, 0, 0, 0), FontWeight = FontWeights.SemiBold };
        DockPanel.SetDock(value, Dock.Right);
        var text = new DockPanel { Children = { value, new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis } } };
        var row = new CheckBox
        {
            Style = (Style)FindResource("HistoryModel"), Content = text, Tag = line.Brush, IsChecked = place >= 0, IsEnabled = place >= 0 || !full,
            ToolTip = $"{name}\n{string.Join("\n", line.Steps.Select(step => $"с {Date(step.From)}: {PriceChart.Money(step.Value)}"))}",
        };
        AutomationProperties.SetName(row, $"{name}, {PriceChart.Money(line.Steps[^1].Value)}");
        row.Click += (_, _) =>
        {
            shown[Selection] = places;
            if (place >= 0) places[place] = null;
            else places[Array.IndexOf(places, null)] = name;
            strong = null;
            DrawPrices();
            // The rows are new: the keyboard goes on from the same model.
            PriceList.Children.OfType<CheckBox>().FirstOrDefault(other => ((TextBlock)((DockPanel)other.Content).Children[1]).Text == name)?.Focus();
        };
        row.MouseEnter += (_, _) => { strong = name; DrawPriceChart(); };
        row.MouseLeave += (_, _) => { strong = null; DrawPriceChart(); };
        rows.Add((line, value));
        return row;
    }

    /// <summary>Only the days when the chosen kind of tokens changed its price.</summary>
    private List<(DateOnly From, double Value)> Steps(IReadOnlyList<Price> prices)
    {
        var steps = new List<(DateOnly From, double Value)>();
        foreach (var price in prices)
        {
            var rates = price.Usual;
            var value = OutputPrice.IsChecked == true ? rates.Output : ReadPrice.IsChecked == true ? rates.Read : WritePrice.IsChecked == true ? rates.Write : rates.Input;
            if (steps.Count == 0 || steps[^1].Value != value) steps.Add((price.From, value));
        }
        return steps;
    }

    private void DrawPriceChart()
    {
        if (closed || !PricesChosen || priceChart.ActualWidth <= 0 || models.Count == 0 || costs == null) return;
        var places = palette.Series;
        var lines = rows.Select(row => row.Line).Where(line => places.Contains(line.Brush)).ToArray();
        var today = Spending.DayOf(clock());
        priceChart.Rebuild(lines, lines.Select(line => line.Steps[0].From).Append(today.AddDays(-30)).Min(), today, strong, palette);
    }

    private void ShowPricesOn(DateOnly? day)
    {
        PriceDay.Text = day is { } chosen ? $"Цены на {Date(chosen)}" : "Цены сейчас";
        foreach (var (line, value) in rows)
            value.Text = (day is { } at ? line.On(at) : line.Steps[^1].Value) is { } price ? PriceChart.Money(price) : "—";
    }

    private static string Date(DateOnly day) => day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
