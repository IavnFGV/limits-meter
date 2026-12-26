using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using LimitsMeter.Core;

namespace LimitsMeter.App;

/// <summary>One account: its name, its sign-in and where it is seen.</summary>
public partial class AccountRow : UserControl
{
    private readonly Connection connection;
    private Account account;
    private bool drawing = true;

    internal AccountRow(Account account, Connection connection)
    {
        InitializeComponent();
        (this.account, this.connection) = (account, connection);
        foreach (var (element, name) in new (FrameworkElement, string)[] { (NameBox, "Название"), (CardBox, "На карточке"), (QuickBox, "В быстром просмотре"), (RechargeBox, "Уведомление о перезарядке"), (RemoveButton, "Убрать") })
            AutomationProperties.SetName(element, $"{name}: {account.Service}, {account.Label}");
        RemoveButton.Visibility = account.Main ? Visibility.Collapsed : Visibility.Visible;
        connection.Changed += DrawState;
        Account = account;
    }

    internal event Action<Account>? Changed;
    internal event Action<Account>? Removed;
    /// <summary>It may have become clear whose account it is.</summary>
    internal event Action? Known;

    /// <summary>Whom the service itself names; null when there is no sign-in or the program does not tell.</summary>
    internal string? Email => connection.Reading.Account;

    /// <summary>Another row with the same account.</summary>
    internal string? Twin
    {
        set
        {
            TwinText.Text = value == null ? "" : $"Это тот же аккаунт, что «{value}». Уберите его, добавьте снова и войдите с другой почтой.";
            Show(TwinText, value != null);
        }
    }

    internal Account Account
    {
        get => account;
        set
        {
            account = value;
            drawing = true;
            if (!NameBox.IsKeyboardFocused) NameBox.Text = value.Label;
            (CardBox.IsChecked, CardBox.IsEnabled) = (value.OnCard, !value.OnCard); // It goes away when another one is chosen.
            (QuickBox.IsChecked, RechargeBox.SelectedIndex) = (value.Quick, (int)value.Recharge);
            drawing = false;
            DrawState();
        }
    }

    internal void Check() => _ = connection.Check();

    /// <summary>The name is what a new account needs first.</summary>
    internal void Begin()
    {
        BringIntoView();
        NameBox.Focus();
        NameBox.SelectAll();
    }

    internal void Stop()
    {
        connection.Changed -= DrawState;
    }

    private void DrawState()
    {
        var row = connection.Reading;
        EmailText.Text = Email ?? (connection.Step == ConnectStep.Ready ? "Почту программа не сообщила" : "");
        Show(EmailText, EmailText.Text != "");
        var (text, button) = connection.Step switch
        {
            ConnectStep.SignIn => ("Нажмите «Войти». Откроются чёрное окно и браузер. Если браузер сразу предложит старый аккаунт, смените его там или скопируйте ссылку из чёрного окна в окно инкогнито.", "Войти"),
            ConnectStep.SigningIn => ("Войдите в браузере в нужный аккаунт. Чёрное окно закроется само.", null),
            ConnectStep.Ready => ($"{(account.Main ? "Вход самой программы. " : "")}Осталось: неделя {CardText.Percent(row.Weekly)}, 5 часов {CardText.Percent(row.Short)}.", null),
            ConnectStep.Missing or ConnectStep.InstallFailed or ConnectStep.Installing => ("Сначала установите программу в разделе «Подключение».", "Проверить снова"),
            ConnectStep.Old => ("Эта версия программы не показывает лимиты. Обновите её.", "Проверить снова"),
            ConnectStep.Error => ("Программа не ответила. Проверьте интернет и нажмите ещё раз.", "Проверить снова"),
            _ => ("Проверяю…", (string?)null),
        };
        if (Stranger) (text, button) = ($"Сейчас здесь другой аккаунт. Название «{account.Label}» было дано {account.Email}, поэтому чужие лимиты под ним не показаны. Если так и должно быть, подтвердите.", "Всё верно");
        StateText.Text = text;
        MainButton.Content = button;
        Show(MainButton, button != null);
        Show(CancelButton, connection.Step == ConnectStep.SigningIn);
        Show(Buttons, button != null || connection.Step == ConnectStep.SigningIn);
        Show(Bar, connection.Busy);
        Known?.Invoke();
    }

    private bool Stranger => connection.Step == ConnectStep.Ready && account.Stranger(Email);

    private static void Show(UIElement element, bool visible) => element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    private void Act(object sender, RoutedEventArgs e)
    {
        if (Stranger) Changed?.Invoke(account with { Email = Email });
        else _ = connection.Step == ConnectStep.SignIn ? connection.SignIn() : connection.Check();
    }

    private void Cancel(object sender, RoutedEventArgs e) => connection.Cancel();

    private void Remove(object sender, RoutedEventArgs e) => Removed?.Invoke(account);

    private void Edited(object sender, RoutedEventArgs e)
    {
        if (drawing) return;
        var name = NameBox.Text.Trim();
        if (account.Main && name == new Account(account.Service).Label) name = "";
        var changed = account with
        {
            Name = name != "" || account.Main ? name : account.Name, OnCard = CardBox.IsChecked == true,
            Quick = QuickBox.IsChecked == true, Recharge = (Recharge)Math.Max(0, RechargeBox.SelectedIndex),
        };
        if (changed.Name != account.Name) changed = changed with { Email = null }; // A new name is given to whoever is here now.
        if (changed != account) Changed?.Invoke(changed);
    }
}
