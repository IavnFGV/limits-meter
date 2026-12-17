using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using LimitsMeter.Core;
using Microsoft.Win32;

namespace LimitsMeter.App;

/// <summary>The widget on the desktop. It is opaque: a transparent window would be copied through memory in every frame.</summary>
internal sealed class MeterWindow : Window
{
    private const double FullWidth = 290, FullHeight = 398, Second = 191, FooterTop = 381;
    private const int DisplayChanged = 0x7E, SettingChanged = 0x1A, ScaleChanged = 0x2E0, RightUp = 0x205;
    private readonly Meter meter;
    private readonly Action<Place, string> moved;
    private readonly Func<IReadOnlyList<MenuItem>> menu;
    private readonly Action connect;
    private readonly Stage stage = new();
    private readonly DispatcherTimer frames, seconds;
    private readonly Stopwatch clock = new();
    private Settings settings;
    private CardView[] cards = [];
    private FooterView? footer;
    private IntPtr handle;
    private bool covered, locked;
    private readonly DispatcherTimer rest = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly ToolTip hint = new() { Placement = PlacementMode.Mouse, MaxWidth = 330 };
    private (Service Service, bool Weekly)? pointed;

    public MeterWindow(Meter meter, Settings settings, Action<Place, string> moved, Func<IReadOnlyList<MenuItem>> menu, Action connect)
    {
        (this.meter, this.settings, this.moved, this.menu, this.connect) = (meter, settings, moved, menu, connect);
        Title = "Limits Meter";
        (WindowStyle, ResizeMode, ShowActivated) = (WindowStyle.None, ResizeMode.NoResize, false);
        Background = Palette.Solid(7, 11, 16);
        Topmost = settings.Topmost;
        Content = stage;
        frames = new DispatcherTimer(DispatcherPriority.Render);
        frames.Tick += (_, _) => Frame();
        seconds = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
        seconds.Tick += (_, _) => Beat();
        meter.Changed += Draw;
        SystemEvents.SessionSwitch += Switched;
        IsVisibleChanged += (_, _) => Beat();
        MouseLeftButtonDown += Press;
        MouseMove += (_, e) => Point(VesselAt(e.GetPosition(stage)));
        MouseLeave += (_, _) => Point(null);
        rest.Tick += (_, _) => Explain();
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle)!.AddHook(Receive);
            Native.KeepOffTaskbar(handle);
            Native.RoundCorners(handle);
            Put();
            Build();
        };
        Closed += (_, _) =>
        {
            meter.Changed -= Draw;
            SystemEvents.SessionSwitch -= Switched; // It is static and would hold the window.
            frames.Stop();
            seconds.Stop();
            Point(null);
        };
        seconds.Start();
    }

    private double Zoom => settings.Size / 100.0;
    private (int Width, int Height) Pixels => ((int)Math.Round(FullWidth * Zoom), (int)Math.Round(FullHeight * Zoom));

    public void Use(Settings value)
    {
        var old = settings;
        settings = value;
        Topmost = value.Topmost;
        if (old.Size != value.Size) Put();
        if ((old.Size, old.CodexColor, old.ClaudeColor) != (value.Size, value.CodexColor, value.ClaudeColor)) Build();
        Draw();
    }

    /// <summary>The place remembered for these monitors, or the nearest visible one.</summary>
    private void Put()
    {
        var (width, height) = Pixels;
        var place = Native.Fit(settings.Places.GetValueOrDefault(Native.Monitors()), width, height);
        Native.Move(handle, place.Left, place.Top, width, height);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        stage.Root.Transform = new ScaleTransform(Zoom / dpi, Zoom / dpi); // Sizes are in pixels, the same on every monitor.
    }

    /// <summary>All pictures are made here, once for these colors and this size.</summary>
    private void Build()
    {
        stage.Root.Children.Clear();
        var accents = new[] { settings.CodexColor, settings.ClaudeColor }.Select(text => Settings.ColorOf(text)!.Value);
        cards = [.. accents.Select((accent, i) => new CardView(new CardArt(accent, Zoom), Logos.Of((Service)i), Zoom) { Offset = new Vector(0, i * Second) })];
        footer = new FooterView(Zoom);
        foreach (var card in cards) stage.Root.Children.Add(card);
        stage.Root.Children.Add(footer);
        Draw();
    }

    private void Beat()
    {
        meter.Tick();
        covered = IsVisible && Native.Covered(handle);
        seconds.Interval = TimeSpan.FromSeconds(covered ? .25 : 1); // To go on at once when it is seen again.
        if (IsVisible && !covered && !locked) Draw();
        else frames.Stop();
    }

    private void Switched(object sender, SessionSwitchEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect) locked = true;
        else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect) locked = false;
        Beat();
    });

    private void Draw()
    {
        if (cards.Length == 0 || !IsVisible) return;
        foreach (var service in LimitModel.Services)
            cards[(int)service].Write(meter.TextOf(service, service == Service.Codex ? settings.CodexName : settings.ClaudeName));
        footer!.Write(meter.Footer);
        var alive = LimitModel.Services.Any(meter.Alive);
        if (frames.IsEnabled && alive) Pace();
        else
        {
            frames.Stop();
            foreach (var service in LimitModel.Services) Picture(service);
            if (!alive || covered || locked) return;
            Pace();
            clock.Restart();
            frames.Start();
        }
    }

    /// <summary>The fastest turn needs 20 frames a second. Water that only sways needs half of that.</summary>
    private void Pace()
    {
        var wanted = TimeSpan.FromMilliseconds(meter.Moving ? 50 : 100);
        if (frames.Interval != wanted) frames.Interval = wanted;
    }

    private void Frame()
    {
        var alive = LimitModel.Services.Where(meter.Alive).ToArray();
        meter.Frame(Math.Min(.2, clock.Elapsed.TotalSeconds));
        clock.Restart();
        foreach (var service in alive) Picture(service);
        if (LimitModel.Services.Any(meter.Alive)) Pace();
        else frames.Stop();
    }

    private void Picture(Service service)
    {
        var (card, machine, limits) = (cards[(int)service], meter.MachineOf(service), meter.Model[service]);
        card.Turn(machine);
        card.Flow(machine, limits, meter.ShareOf(service), meter.Now);
    }

    private (Service, bool)? VesselAt(Point place)
    {
        var dot = stage.Root.Transform.Inverse!.Transform(place);
        foreach (var service in LimitModel.Services)
        {
            var inside = dot - new Vector(0, (int)service * Second);
            if (CardArt.TankGlass.Contains(inside)) return (service, true);
            if (CardArt.BoilerGlass.Contains(inside)) return (service, false);
        }
        return null;
    }

    /// <summary>The pointer is over another vessel or over none.</summary>
    private void Point((Service, bool)? vessel)
    {
        if (vessel == pointed) return;
        pointed = vessel;
        hint.IsOpen = false;
        rest.Stop();
        if (vessel != null) rest.Start();
    }

    private void Explain()
    {
        rest.Stop();
        if (pointed is not var (service, weekly) || meter.HintOf(service, weekly) is not { } text) return;
        hint.Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        hint.IsOpen = true;
    }

    private void Press(object sender, MouseButtonEventArgs e)
    {
        (pointed, hint.IsOpen) = (null, false);
        rest.Stop();
        var line = stage.Root.Transform.Inverse!.Transform(e.GetPosition(stage)).Y;
        var low = line >= FooterTop;
        var before = Native.Cursor();
        if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove(); // Returns when the button is released.
        var after = Native.Cursor();
        if (Math.Abs(after.X - before.X) < 4 && Math.Abs(after.Y - before.Y) < 4)
        {
            if (low) meter.RefreshNow();
            else if (App.Unconnected(meter.Model[line < Second ? Service.Codex : Service.Claude].Now.State)) connect();
            return;
        }
        var (width, height) = Pixels;
        var place = Native.Fit(Native.PlaceOf(handle), width, height);
        Native.Move(handle, place.Left, place.Top, width, height);
        moved(place, Native.Monitors());
    }

    private IntPtr Receive(IntPtr window, int message, IntPtr word, IntPtr data, ref bool handled)
    {
        switch (message)
        {
            case DisplayChanged:
            case SettingChanged when (int)word == 0x2F: // The work area: the taskbar has moved.
            case ScaleChanged:
                Dispatcher.BeginInvoke(Put, DispatcherPriority.Background); // After WPF has had its own say.
                break;
            case RightUp:
                handled = true;
                var dot = Native.Cursor();
                Menu.Show(handle, dot.X, dot.Y, menu());
                break;
        }
        return IntPtr.Zero;
    }

    /// <summary>Holds ready pictures; WPF has nothing to lay out here.</summary>
    private sealed class Stage : FrameworkElement
    {
        public readonly ContainerVisual Root = new();
        public Stage() => AddVisualChild(Root);
        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => Root;
        protected override HitTestResult HitTestCore(PointHitTestParameters point) => new PointHitTestResult(this, point.HitPoint);
    }

    private sealed class FooterView(double dpi) : DrawingVisual
    {
        private static readonly Typeface Face = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Brush Plate = Palette.Solid(13, 20, 27, 235), Ink = Palette.Solid(178, 194, 200);
        private static readonly Pen Edge = new(Palette.Solid(48, 62, 70), 1);
        private string? text;

        public void Write(string value)
        {
            if (value == text) return;
            text = value;
            using var canvas = RenderOpen();
            canvas.DrawRoundedRectangle(Plate, Edge, new Rect(1, 381, 288, 16), 8, 8);
            var line = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 12, Ink, dpi);
            canvas.DrawText(line, new Point(145 - line.Width / 2, 388.5 - line.Height / 2));
        }
    }
}
