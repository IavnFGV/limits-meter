using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LimitsMeter.App;
using LimitsMeter.Core;

namespace LimitsMeter.Tests;

/// <summary>The choices about services. With PAGES_FOLDER the pages are left there as pictures to look at.</summary>
[Collection("windows")]
public sealed class PagesTests
{
    [Fact]
    public void Each_service_chooses_its_view_and_its_eater()
    {
        Exception? error = null;
        Application? styles = null;
        var sta = new Thread(() =>
        {
            try
            {
                styles = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (var theme in new[] { "Dark", "Styles" })
                    styles.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/LimitsMeter;component/Themes/{theme}.xaml") });
                var settings = new Settings();
                var held = new Meter(false, () => 1_800_000_000, _ => throw new InvalidOperationException(), () => Task.FromResult(new Dictionary<Service, long>()));
                var spent = new Expense(null, () => new DateTime(2026, 12, 27, 15, 0, 0), () => (new(412, 21L << 20, 148L << 20, 196L << 20), new(38, 214L << 20, 0, 171L << 20)), new DateTime(2026, 12, 27, 9, 0, 0));
                for (var i = 0; i < 61; i++) spent.Asked(i == 0 ? Service.Codex : i < 5 ? Service.Antigravity : Service.Claude);
                spent.Loaded(190 << 10);
                var asking = new Asking(held, spent, () => { });
                var page = new WidgetPage { Background = (Brush)styles.Resources["Surface"], Foreground = (Brush)styles.Resources["Ink"] };
                page.Use(() => settings, value => { settings = value; return true; }, () => true, _ => null, asking);
                var rows = ((Panel)page.FindName("ServiceList")).Children.OfType<ServiceRow>().ToArray();
                Assert.Equal(3, rows.Length);

                Assert.True(Find<CheckBox>(page, "WatchBox").IsChecked); // Also after an update: the old file does not have it.
                Assert.Equal(["", "Виджет", "Программы для вопросов", "Процессор", "412 с, 1,9 % ядра", "38 с, 0,2 % ядра", "Память", "148 МБ, было до 196 МБ", "0 МБ, было до 171 МБ",
                    "Прочитано с диска", "21 МБ", "214 МБ", "Интернет", "около 0,2 МБ", "около 2,5 МБ", "Вопросов", "–", "61"], Find<Grid>(page, "CostTable").Children.OfType<TextBlock>().Select(cell => cell.Text));
                Shot("widget-on.png");
                Find<CheckBox>(page, "WatchBox").IsChecked = false;
                Assert.False(settings.Watch);
                held.Watch(false);
                Assert.StartsWith("Сейчас виджет никого не спрашивает", Find<TextBlock>(page, "WatchText").Text);
                Shot("widget-off.png");
                held.Watch(true);
                void Shot(string name) { if (Environment.GetEnvironmentVariable("PAGES_FOLDER") is { Length: > 0 } pages) Keep(page, 520, 900, Path.Combine(pages, name)); }
                Assert.Equal("Спрашивает Очанка, сам виджет никого не запускает.", WidgetPage.WatchLine(Hold.None, board: true));
                Find<ComboBox>(rows[1], "SceneBox").SelectedIndex = 1;
                Assert.Equal((Scene.Engine, Scene.Pasta), (settings.CodexScene, settings.ClaudeScene));
                Assert.Equal((Visibility.Collapsed, Visibility.Visible), (Find<Button>(rows[0], "EaterButton").Visibility, Find<Button>(rows[1], "EaterButton").Visibility));
                Find<CheckBox>(rows[2], "ShownBox").IsChecked = true;
                Find<CheckBox>(rows[0], "ShownBox").IsChecked = false;
                Find<CheckBox>(rows[1], "ShownBox").IsChecked = false;
                Assert.Equal([Service.Antigravity], settings.Shown());
                Assert.False(Find<CheckBox>(rows[2], "ShownBox").IsEnabled); // The last one.
                Find<CheckBox>(rows[1], "ShownBox").IsChecked = true;
                Assert.True(Find<CheckBox>(rows[2], "ShownBox").IsEnabled);
                Find<ComboBox>(page, "CostumeBox").SelectedIndex = 1;
                Assert.Equal(Core.Pasta.Costume.Santa, settings.Costume);
                Find<ComboBox>(page, "CostumeBox").SelectedIndex = 0;
                Assert.Null(settings.Costume);

                var window = new EaterWindow(Service.Claude, () => settings, value => { settings = value; return true; });
                var choices = Find<Panel>(window, "Eaters").Children.OfType<RadioButton>().ToArray();
                Assert.True(choices[0].IsChecked);
                choices[3].IsChecked = true;
                Assert.Equal(("cat", ""), (settings.ClaudeEater, settings.CodexEater));

                // A new account gets its row and its sign-in; the one that comes to the card takes the mark from the other.
                var accounts = new AccountsPage { Background = page.Background, Foreground = page.Foreground };
                var signedIn = false;
                accounts.Use(() => settings, value => { settings = value; return true; },
                    account => new Connection(account.Service, () => Task.FromResult(account.Main || signedIn ? new Reading(84, null, 62, null, State: ReadingState.Ok, Account: "home@example.com") : new Reading(State: ReadingState.SignIn)),
                        _ => Task.FromResult(false), _ => { signedIn = true; return Task.CompletedTask; }), _ => true);
                accounts.Begin();
                var codex = (StackPanel)((Border)Find<Panel>(accounts, "List").Children[0]).Child;
                codex.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                codex = (StackPanel)((Border)Find<Panel>(accounts, "List").Children[0]).Child;
                var both = codex.Children.OfType<AccountRow>().ToArray();
                Assert.Equal(2, both.Length);
                Assert.Equal((Visibility.Collapsed, Visibility.Visible), (Find<Button>(both[0], "RemoveButton").Visibility, Find<Button>(both[1], "RemoveButton").Visibility));
                Assert.Equal("Войти", Find<Button>(both[1], "MainButton").Content);
                Find<ComboBox>(both[1], "RechargeBox").SelectedIndex = 1;
                Find<CheckBox>(both[1], "CardBox").IsChecked = true;
                Find<CheckBox>(both[1], "CardBox").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Equal((false, true, Recharge.Always), (settings.AccountsOf(Service.Codex)[0].OnCard, settings.AccountsOf(Service.Codex)[1].OnCard, settings.AccountsOf(Service.Codex)[1].Recharge));
                Assert.False(Find<CheckBox>(both[0], "CardBox").IsChecked);
                // Whose sign-in it is can be read, and the same one twice is noticed.
                both[0].Check();
                Assert.Equal(("home@example.com", Visibility.Collapsed), (Find<TextBlock>(both[0], "EmailText").Text, Find<TextBlock>(both[1], "EmailText").Visibility));
                Assert.Equal(Visibility.Collapsed, Find<TextBlock>(both[1], "TwinText").Visibility);
                Find<Button>(both[1], "MainButton").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Equal("home@example.com", Find<TextBlock>(both[1], "EmailText").Text);
                Assert.Equal((Visibility.Collapsed, Visibility.Visible), (Find<TextBlock>(both[0], "TwinText").Visibility, Find<TextBlock>(both[1], "TwinText").Visibility));

                // Somebody else is signed in under a name: it is told, and one button agrees.
                settings = settings.With(settings.AccountsOf(Service.Codex)[0] with { Name = "Ира", Email = "ira@example.com" });
                accounts.Draw();
                Assert.Equal(("Всё верно", Visibility.Visible), (Find<Button>(both[0], "MainButton").Content, Find<FrameworkElement>(both[0], "Buttons").Visibility));
                Assert.DoesNotContain("62", Find<TextBlock>(both[0], "StateText").Text);
                Find<Button>(both[0], "MainButton").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Equal("home@example.com", settings.AccountsOf(Service.Codex)[0].Email);
                Assert.Contains("62", Find<TextBlock>(both[0], "StateText").Text);

                if (Environment.GetEnvironmentVariable("PAGES_FOLDER") is not { Length: > 0 } folder) return;
                Keep(page, 520, 900, Path.Combine(folder, "page.png"));
                Keep(accounts, 520, 900, Path.Combine(folder, "accounts.png"));
                var content = (FrameworkElement)window.Content;
                window.Content = null;
                Keep(new Border { Child = content, Background = window.Background, Resources = window.Resources }, 604, 480, Path.Combine(folder, "eaters.png"));
            }
            catch (Exception caught) { error = caught; }
            finally
            {
                styles?.Resources.MergedDictionaries.Clear(); // Other tests open their windows on other threads.
                System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);

        static T Find<T>(FrameworkElement where, string name) => (T)where.FindName(name);

        static void Keep(FrameworkElement what, int width, int height, string file)
        {
            what.Measure(new Size(width, height));
            what.Arrange(new Rect(0, 0, width, height));
            what.UpdateLayout();
            var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            picture.Render(what);
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
            using var stream = File.Create(file);
            encoder.Save(stream);
        }
    }
}
