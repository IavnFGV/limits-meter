using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using LimitsMeter.Core;

namespace LimitsMeter.App;

/// <summary>One service: what is the matter with it and the one button that leads further.</summary>
public partial class ConnectCard : UserControl
{
    private Connection? connection;

    public ConnectCard() => InitializeComponent();

    internal void Use(Connection connection)
    {
        this.connection = connection;
        Sign.Data = Logos.Of(connection.Service);
        NameText.Text = connection.Service.ToString();
        connection.Changed += Draw;
        Draw();
    }

    internal void Stop() => connection!.Changed -= Draw;

    private void Draw()
    {
        var row = connection!.Reading;
        var need = connection.Service switch
        {
            Service.Claude => "Нужна программа Claude Code и подписка Claude Pro или Max. Виджет сам скачает её с сайта claude.ai.",
            Service.Codex => "Нужна программа Codex и аккаунт ChatGPT. Виджет сам скачает её с сайта chatgpt.com.",
            _ => "Нужна программа Antigravity CLI и аккаунт Google. Виджет сам скачает её с сайта antigravity.google.",
        };
        var (text, button) = connection.Step switch
        {
            ConnectStep.Missing => (need, "Установить"),
            ConnectStep.Installing => ("Скачиваю и устанавливаю. Это займёт несколько минут.", null),
            ConnectStep.InstallFailed => ("Не получилось установить. Проверьте интернет и попробуйте ещё раз или поставьте по инструкции.", "Попробовать ещё раз"),
            ConnectStep.SignIn => ("Программа установлена. Осталось войти в свой аккаунт.", "Войти"),
            ConnectStep.SigningIn => ("Откроются чёрное окно и браузер. Войдите в браузере, чёрное окно закроется само.", null),
            ConnectStep.Ready => ($"Подключено. Осталось: неделя {CardText.Percent(row.Weekly)}, 5 часов {CardText.Percent(row.Short)}.", null),
            ConnectStep.Old => ("Эта версия программы не показывает лимиты. Обновите её по инструкции.", null),
            ConnectStep.Error => ("Программа установлена, но не ответила. Проверьте интернет и нажмите ещё раз.", "Проверить снова"),
            _ => ("Проверяю…", (string?)null),
        };
        StateText.Text = text;
        MainButton.Content = button;
        Show(MainButton, button != null);
        Show(Bar, connection.Busy);
        Show(CancelButton, connection.Step is ConnectStep.Installing or ConnectStep.SigningIn);
        Show(HelpButton, connection.Step is ConnectStep.Missing or ConnectStep.InstallFailed or ConnectStep.Old);
        Show(Buttons, connection.Step is not (ConnectStep.Ready or ConnectStep.Checking));

        static void Show(UIElement element, bool visible) => element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Act(object sender, RoutedEventArgs e) => _ = connection!.Step switch
    {
        ConnectStep.Missing or ConnectStep.InstallFailed => connection.Install(),
        ConnectStep.SignIn => connection.SignIn(),
        _ => connection.Check(),
    };

    private void Cancel(object sender, RoutedEventArgs e) => connection!.Cancel();

    private void Help(object sender, RoutedEventArgs e)
    {
        var address = connection!.Service switch
        {
            Service.Claude => "https://code.claude.com/docs/en/setup",
            Service.Codex => "https://developers.openai.com/codex/cli",
            _ => "https://antigravity.google/docs/cli/install",
        };
        using var _ = Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
    }
}
