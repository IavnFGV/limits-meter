using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using LimitsMeter.Core;

namespace LimitsMeter.App;

/// <summary>Other sign-ins to the same services: add, name, choose where each one is seen, remove.</summary>
public partial class AccountsPage : UserControl
{
    private Func<Settings>? current;
    private Func<Settings, bool>? apply;
    private Func<Account, Connection>? connect;
    private Func<Account, bool>? remove;
    private readonly List<AccountRow> rows = [];
    private (Service, string)[] shown = [];

    public AccountsPage() => InitializeComponent();

    /// <param name="remove">False when the sign-in could not be deleted from the disk.</param>
    internal void Use(Func<Settings> current, Func<Settings, bool> apply, Func<Account, Connection> connect, Func<Account, bool> remove)
    {
        (this.current, this.apply, this.connect, this.remove) = (current, apply, connect, remove);
        Draw();
    }

    internal void Begin()
    {
        foreach (var row in rows) row.Check();
    }

    internal void Stop()
    {
        foreach (var row in rows) row.Stop();
        rows.Clear();
        shown = [];
    }

    internal void Draw()
    {
        var accounts = current!().AllAccounts();
        var wanted = accounts.Select(account => (account.Service, account.Id)).ToArray();
        if (!wanted.SequenceEqual(shown)) Build(accounts);
        shown = wanted;
        foreach (var (row, account) in rows.Zip(accounts)) row.Account = account;
        Compare();
    }

    private void Build(Account[] accounts)
    {
        Stop();
        List.Children.Clear();
        foreach (var service in LimitModel.Services)
        {
            var panel = new StackPanel();
            var title = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var sign = new Path { Width = 20, Height = 20, Stretch = Stretch.Uniform, Data = Logos.Of(service), Margin = new Thickness(0, 0, 10, 0) };
            sign.SetResourceReference(Shape.FillProperty, "Ink");
            title.Children.Add(sign);
            title.Children.Add(new TextBlock { Text = service.ToString(), FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(title);
            foreach (var account in accounts.Where(account => account.Service == service))
            {
                var row = new AccountRow(account, connect!(account));
                row.Changed += value => Tell(apply!(current!().With(value)));
                row.Removed += Remove;
                row.Known += Compare;
                rows.Add(row);
                panel.Children.Add(row);
            }
            var add = new Button { Content = "Добавить аккаунт", HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(add, $"Добавить аккаунт {service}");
            add.Click += (_, _) => Add(service);
            panel.Children.Add(add);
            var frame = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, 0, 0, 12), Child = panel };
            frame.SetResourceReference(Border.BackgroundProperty, "Raised");
            List.Children.Add(frame);
        }
    }

    /// <summary>A browser likes to offer the old account again, and then two rows would show the same limits.</summary>
    private void Compare()
    {
        foreach (var row in rows)
            row.Twin = row.Email == null ? null : rows.TakeWhile(other => other != row).FirstOrDefault(other => other.Account.Service == row.Account.Service
                && string.Equals(other.Email, row.Email, StringComparison.OrdinalIgnoreCase))?.Account.Label;
    }

    private void Add(Service service)
    {
        var account = Account.New(service, $"Аккаунт {current!().AccountsOf(service).Length + 1}");
        Tell(apply!(current().With(account)));
        Draw();
        var row = rows.First(row => row.Account.Id == account.Id);
        row.Check();
        row.Begin();
    }

    private void Remove(Account account)
    {
        var answer = MessageBox.Show(Window.GetWindow(this)!, $"Убрать аккаунт «{account.Label}» из виджета? Вход в него на этом компьютере тоже удалится. Сам аккаунт {account.Service} и история замеров останутся.",
            "Limits Meter", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK) return;
        var clean = remove!(account);
        Draw();
        ProblemText.Text = clean ? "" : "Аккаунт убран, но не все файлы его входа удалились: их держит другая программа. Папка: LimitsMeter\\accounts\\" + account.Id;
    }

    private void Tell(bool saved)
    {
        Draw();
        ProblemText.Text = saved ? "" : "Не удалось сохранить настройки: файл занят или папка закрыта для записи. До выхода они будут действовать.";
    }
}
