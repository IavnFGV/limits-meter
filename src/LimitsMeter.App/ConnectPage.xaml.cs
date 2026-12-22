using System.Windows;
using System.Windows.Controls;
using LimitsMeter.Core;

namespace LimitsMeter.App;

/// <summary>The way from a fresh computer to the first numbers. Opens by itself once, when nothing is connected.</summary>
public partial class ConnectPage : UserControl
{
    private IReadOnlyList<Connection> connections = [];

    public ConnectPage() => InitializeComponent();

    internal void Use(IReadOnlyList<Connection> connections)
    {
        this.connections = connections;
        foreach (var connection in connections)
        {
            CardOf(connection.Service).Use(connection);
            connection.Changed += Draw;
        }
        Draw();
    }

    internal void Begin()
    {
        foreach (var connection in connections) _ = connection.Check();
    }

    /// <summary>The connections live longer than this window: what has been started goes on.</summary>
    internal void Stop()
    {
        foreach (var connection in connections) connection.Changed -= Draw;
        foreach (var connection in connections) CardOf(connection.Service).Stop();
    }

    private ConnectCard CardOf(Service service) => service switch { Service.Codex => CodexCard, Service.Claude => ClaudeCard, _ => AntigravityCard };

    private void Draw()
    {
        var ready = connections.Any(connection => connection.Step == ConnectStep.Ready);
        TitleText.Text = ready ? "Готово, виджет показывает лимиты" : "Подключите Claude, Codex или Antigravity";
        IntroText.Text = ready ? "Окно можно закрыть. Остальные программы подключать не обязательно."
            : "Лимиты виджет узнаёт у программ самих сервисов. Подключите то, чем пользуетесь: хватит и одной.";
    }

    private void Again(object sender, RoutedEventArgs e) => Begin();
}
