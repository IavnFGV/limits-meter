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
                var page = new WidgetPage { Background = (Brush)styles.Resources["Surface"], Foreground = (Brush)styles.Resources["Ink"] };
                page.Use(() => settings, value => { settings = value; return true; }, () => true, _ => null);
                var rows = ((Panel)page.FindName("ServiceList")).Children.OfType<ServiceRow>().ToArray();
                Assert.Equal(3, rows.Length);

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

                var window = new EaterWindow(Service.Claude, false, () => settings, value => { settings = value; return true; });
                var choices = Find<Panel>(window, "Eaters").Children.OfType<RadioButton>().ToArray();
                Assert.True(choices[0].IsChecked);
                choices[3].IsChecked = true;
                Assert.Equal(("cat", ""), (settings.ClaudeEater, settings.CodexEater));

                if (Environment.GetEnvironmentVariable("PAGES_FOLDER") is not { Length: > 0 } folder) return;
                Keep(page, 520, 900, Path.Combine(folder, "page.png"));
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
