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
            (connection.Service == Service.Codex ? CodexCard : ClaudeCard).Use(connection);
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
        CodexCard.Stop();
        ClaudeCard.Stop();
    }

    private void Draw()
    {
        var ready = connections.Any(connection => connection.Step == ConnectStep.Ready);
        TitleText.Text = ready ? "Готово, виджет показывает лимиты" : "Подключите Claude или Codex";
        IntroText.Text = ready ? "Окно можно закрыть. Вторую программу подключать не обязательно."
            : "Лимиты виджет узнаёт у программ самих сервисов. Подключите то, чем пользуетесь: хватит и одной.";
    }

    private void Again(object sender, RoutedEventArgs e) => Begin();
}
