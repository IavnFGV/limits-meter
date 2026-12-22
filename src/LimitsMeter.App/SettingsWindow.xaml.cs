using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using AppSupport;
using LimitsMeter.Core;

namespace LimitsMeter.App;

internal enum Section { Widget, Connect, Accounts, Update, Feedback }

/// <summary>Who the program is, what is new and how to get it.</summary>
internal sealed record Updates(AppInfo App, UpdateChecker Checker, UpdateDownload Download, UpdateInstall Installer);

public partial class SettingsWindow : Window
{
    internal SettingsWindow(Func<Settings> current, Func<Settings, bool> apply, Func<bool> peekKeyAvailable, Func<Service, double?> share,
        IReadOnlyList<Connection> connections, Func<Account, Connection> connect, Func<Account, bool> remove, Updates updates, Feedback feedback, Action exit)
    {
        InitializeComponent();
        WidgetScreen.Use(current, apply, peekKeyAvailable, share);
        ConnectScreen.Use(connections);
        AccountsScreen.Use(current, apply, connect, remove);
        UpdateScreen.Use(updates, exit);
        UpdateScreen.Changed += () => NewDot.Visibility = updates.Checker.State == UpdateState.Available ? Visibility.Visible : Visibility.Collapsed;
        FeedbackScreen.Use(feedback);
        VersionText.Text = $"Версия {UpdatePage.Title(updates.App.Version)}";
        SourceInitialized += (_, _) => Native.DarkTitle(new WindowInteropHelper(this).Handle);
        Closed += (_, _) =>
        {
            UpdateScreen.Stop();
            ConnectScreen.Stop();
            AccountsScreen.Stop();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    internal void Open(Section section)
    {
        Navigation.SelectedIndex = (int)section;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>The same choices are in the menu of the widget.</summary>
    internal void Redraw()
    {
        WidgetScreen.Draw();
        AccountsScreen.Draw();
    }

    private void SelectSection(object sender, SelectionChangedEventArgs e)
    {
        UIElement[] screens = [WidgetScreen, ConnectScreen, AccountsScreen, UpdateScreen, FeedbackScreen];
        for (var i = 0; i < screens.Length; i++)
            screens[i].Visibility = i == Navigation.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
        if (Navigation.SelectedIndex == (int)Section.Connect) ConnectScreen.Begin();
        if (Navigation.SelectedIndex == (int)Section.Accounts) AccountsScreen.Begin();
        if (Navigation.SelectedIndex == (int)Section.Update) UpdateScreen.Begin();
    }
}
