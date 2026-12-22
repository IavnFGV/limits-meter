using System.Windows.Interop;
using System.Windows.Media;
using LimitsMeter.App;
using LimitsMeter.App.Pasta;
using LimitsMeter.Core;

namespace LimitsMeter.Tests;

[Collection("windows")] // One after another: windows share the styles of the application.
public sealed class MeterWindowTests
{
    [Fact]
    public void A_service_is_switched_off_and_on_while_the_widget_runs()
    {
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var settings = new Settings();
                var meter = new Meter(true, () => 1_800_000_000, _ => throw new InvalidOperationException(), () => throw new InvalidOperationException());
                var window = new MeterWindow(meter, settings, (_, _) => { }, () => [], () => { });
                new WindowInteropHelper(window).EnsureHandle(); // Built but never shown on the desktop.
                try
                {
                    Check(settings, cards: 2, 480);
                    Check(settings with { CodexShown = false }, cards: 1, 248);
                    Check(settings with { ClaudeShown = false }, cards: 1, 248);
                    Check(settings with { ClaudeShown = false, SimpleView = true }, cards: 0, 62);
                    Check(settings with { SimpleView = true }, cards: 0, 123);
                    Check(settings with { AntigravityShown = true, SimpleView = true }, cards: 0, 246); // Two of the four rows are of Antigravity.
                    Check(settings, cards: 2, 480);
                    Check(settings with { AntigravityShown = true }, cards: 3, 732);
                    Check(settings with { PanelSize = 200 }, cards: 2, 678);
                    Check(settings with { PanelSize = 200, SimpleView = true }, cards: 0, 123);
                    // The pasta is 360 wide, and an engine beside it grows to the same width.
                    Check(settings with { ClaudeScene = Scene.Pasta }, cards: 1, 608, scenes: 1);
                    Check(settings with { ClaudeScene = Scene.Pasta, ClaudeEater = "cat", Costume = Core.Pasta.Costume.Santa }, cards: 1, 608, scenes: 1);
                    Check(settings with { CodexScene = Scene.Pasta, ClaudeScene = Scene.Pasta, AntigravityScene = Scene.Pasta, AntigravityShown = true }, cards: 0, 964, scenes: 3);
                    // Higher than any screen: it becomes smaller and is not cut off.
                    Check(settings with { Size = 400, CodexScene = Scene.Pasta, ClaudeScene = Scene.Pasta, AntigravityScene = Scene.Pasta, AntigravityShown = true }, cards: 0, 3856, scenes: 3);
                    Check(settings with { ClaudeScene = Scene.Pasta, SimpleView = true }, cards: 0, 123);
                    Check(settings, cards: 2, 480);
                }
                finally { window.Close(); }

                void Check(Settings value, int cards, int height, int scenes = 0)
                {
                    window.Use(value);
                    meter.Show(value.Shown());
                    meter.RefreshNow();
                    var root = (ContainerVisual)VisualTreeHelper.GetChild((Visual)window.Content, 0);
                    Assert.Equal(cards, root.Children.OfType<CardView>().Count());
                    Assert.Equal(scenes, root.Children.OfType<PastaView>().Count());
                    var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle)!;
                    var scale = source.CompositionTarget.TransformToDevice.M22;
                    var room = Math.Round(scale * System.Windows.SystemParameters.WorkArea.Height); // The build server has a small screen.
                    Assert.Equal(Math.Min(height, room), Math.Round(scale * window.Height));
                    var width = Math.Round(scale * window.Width);
                    if (height == 3856) Assert.Equal(Math.Round(2316 * room / height), width, 2.0); // Of the same shape.
                }
            }
            catch (Exception caught) { error = caught; }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
    }
}
