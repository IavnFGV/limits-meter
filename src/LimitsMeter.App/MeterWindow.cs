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
    private const double FullWidth = 290, Second = 191, FooterHeight = 17;
    private const int DisplayChanged = 0x7E, SettingChanged = 0x1A, ScaleChanged = 0x2E0, RightUp = 0x205;
    private readonly Meter meter;
    private readonly Action<Place, string> moved;
    private readonly Func<IReadOnlyList<MenuItem>> menu;
    private readonly Action connect;
    private readonly bool peek;
    private readonly Stage stage = new();
    private readonly DispatcherTimer frames, seconds;
    private readonly Stopwatch clock = new();
    private Settings settings;
    private Dictionary<Service, CardView> cards = [];
    private FooterView? footer;
    private SimpleView? simple;
    private IntPtr handle;
    private bool covered, locked;
    private readonly DispatcherTimer rest = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly ToolTip hint = new() { Placement = PlacementMode.Mouse, MaxWidth = 330 };
    private (Service Service, bool Weekly)? pointed;

    public MeterWindow(Meter meter, Settings settings, Action<Place, string> moved, Func<IReadOnlyList<MenuItem>> menu, Action connect, bool peek = false)
    {
        (this.meter, this.settings, this.moved, this.menu, this.connect) = (meter, settings, moved, menu, connect);
        this.peek = peek;
        Title = "Limits Meter";
        (WindowStyle, ResizeMode, ShowActivated) = (WindowStyle.None, ResizeMode.NoResize, false);
        Background = Palette.Solid(7, 11, 16);
        Topmost = peek || settings.Topmost;
        Content = stage;
        frames = new DispatcherTimer(DispatcherPriority.Render);
        frames.Tick += (_, _) => Frame();
        seconds = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
        seconds.Tick += (_, _) => Beat();
        meter.Changed += Changed;
        meter.ReadingsChanged += DrawSimple;
        if (!peek) SystemEvents.SessionSwitch += Switched;
        IsVisibleChanged += (_, _) => { Plan(); if (IsVisible) Draw(); else { frames.Stop(); Point(null); } };
        if (!peek) MouseLeftButtonDown += Press;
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
            meter.Changed -= Changed;
            meter.ReadingsChanged -= DrawSimple;
            if (!peek) SystemEvents.SessionSwitch -= Switched; // It is static and would hold the window.
            frames.Stop();
            seconds.Stop();
            Point(null);
        };
        Plan();
    }

    private bool Simple => peek || settings.SimpleView;
    private double Zoom => peek ? 1 : settings.Size / 100.0;
    private Service[] Shown => settings.Shown();
    private double FooterTop => Shown.Length * Second - 1;
    private (int Width, int Height) Pixels => ((int)Math.Round((Simple ? SimpleView.Width : FullWidth) * Zoom),
        (int)Math.Round((Simple ? SimpleView.Height(Shown.Length) : FooterTop + FooterHeight) * Zoom));

    public void ShowPeek()
    {
        if (!IsVisible) Show();
        Put();
        Draw();
    }

    public void Use(Settings value)
    {
        var old = settings;
        settings = value;
        Topmost = peek || value.Topmost;
        var other = !old.Shown().SequenceEqual(value.Shown());
        if (!peek && (other || old.Size != value.Size || old.SimpleView != value.SimpleView)) Put();
        if (other || (old.Size, old.SimpleView, old.CodexColor, old.ClaudeColor) != (value.Size, value.SimpleView, value.CodexColor, value.ClaudeColor)) Build();
        Plan();
        Draw();
    }

    /// <summary>The place remembered for these monitors, or the nearest visible one.</summary>
    private void Put()
    {
        if (handle == IntPtr.Zero) return;
        var (width, height) = Pixels;
        var place = peek ? Native.NearClock(width, height) : Native.Fit(settings.Places.GetValueOrDefault(Native.Monitors()), width, height);
        Native.Move(handle, place.Left, place.Top, width, height);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        stage.Root.Transform = new ScaleTransform(Zoom / dpi, Zoom / dpi); // Sizes are in pixels, the same on every monitor.
    }

    /// <summary>All pictures are made here, once for these colors and this size.</summary>
    private void Build()
    {
        frames.Stop();
        Point(null);
        stage.Root.Children.Clear();
        simple = null;
        cards = [];
        footer = null;
        if (Simple)
        {
            simple = new SimpleView(Zoom);
            stage.Root.Children.Add(simple);
            Draw();
            return;
        }
        cards = Shown.Select((service, i) => (service, new CardView(new CardArt(
            Settings.ColorOf(service == Service.Codex ? settings.CodexColor : settings.ClaudeColor)!.Value, Zoom), Logos.Of(service), Zoom)
            { Offset = new Vector(0, i * Second) })).ToDictionary(item => item.service, item => item.Item2);
        footer = new FooterView(Zoom) { Offset = new Vector(0, FooterTop) };
        foreach (var card in cards.Values) stage.Root.Children.Add(card);
        stage.Root.Children.Add(footer);
        Draw();
    }

    private void Beat()
    {
        seconds.Stop();
        meter.Tick();
        if (!Simple && IsVisible)
        {
            covered = Native.Covered(handle);
            if (!covered && !locked) Draw();
            else frames.Stop();
        }
        Plan();
    }

    private void Changed()
    {
        if (!Simple) Draw();
        Plan();
    }

    private void DrawSimple()
    {
        if (Simple) Draw();
    }

    private void Plan()
    {
        if (peek) return;
        seconds.Stop();
        var next = !Simple && IsVisible ? TimeSpan.FromSeconds(covered ? .25 : 1) : meter.UntilNextTick;
        if (next is { } delay) { seconds.Interval = delay; seconds.Start(); }
    }

    private void Switched(object sender, SessionSwitchEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect) locked = true;
        else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect) locked = false;
        Beat();
    });

    private void Draw()
    {
        if (!IsVisible) return;
        if (Simple)
        {
            simple?.Write(meter, settings);
            return;
        }
        if (cards.Count == 0) return;
        foreach (var service in cards.Keys)
            cards[service].Write(meter.TextOf(service, service == Service.Codex ? settings.CodexName : settings.ClaudeName));
        footer!.Write(meter.Footer);
        var alive = cards.Keys.Any(meter.Alive);
        if (frames.IsEnabled && alive) Pace();
        else
        {
            frames.Stop();
            foreach (var service in cards.Keys) Picture(service);
            if (!alive || covered || locked) return;
            Pace();
            clock.Restart();
            frames.Start();
        }
    }

    /// <summary>Use shorter frames while the engine moves so its spokes remain easy to follow.</summary>
    private void Pace()
    {
        var wanted = TimeSpan.FromMilliseconds(meter.Moving ? 30 : 100);
        if (frames.Interval != wanted) frames.Interval = wanted;
    }

    private void Frame()
    {
        var alive = cards.Keys.Where(meter.Alive).ToArray();
        meter.Frame(Math.Min(.2, clock.Elapsed.TotalSeconds));
        clock.Restart();
        foreach (var service in alive) Picture(service);
        if (cards.Keys.Any(meter.Alive)) Pace();
        else frames.Stop();
    }

    private void Picture(Service service)
    {
        var (card, machine, limits) = (cards[service], meter.MachineOf(service), meter.Model[service]);
        card.Turn(machine);
        card.Flow(machine, limits, meter.ShareOf(service), meter.Now);
    }

    private (Service, bool)? VesselAt(Point place)
    {
        if (Simple) return null;
        var dot = stage.Root.Transform.Inverse!.Transform(place);
        foreach (var (service, card) in cards)
        {
            var inside = dot - card.Offset;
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
        var low = !Simple && line >= FooterTop;
        var before = Native.Cursor();
        if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove(); // Returns when the button is released.
        var after = Native.Cursor();
        if (Math.Abs(after.X - before.X) < 4 && Math.Abs(after.Y - before.Y) < 4)
        {
            if (low) meter.RefreshNow();
            else if (App.Unconnected(meter.Model[ServiceAt(line)].Now.State)) connect();
            return;
        }
        var (width, height) = Pixels;
        var place = Native.Fit(Native.PlaceOf(handle), width, height);
        Native.Move(handle, place.Left, place.Top, width, height);
        moved(place, Native.Monitors());
    }

    private Service ServiceAt(double line)
    {
        var rows = Simple ? SimpleView.Order(settings) : Shown;
        return rows[Math.Clamp((int)(line / (Simple ? SimpleView.Row : Second)), 0, rows.Length - 1)];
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
            canvas.DrawRoundedRectangle(Plate, Edge, new Rect(1, 0, 288, 16), 8, 8);
            var line = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 12, Ink, dpi);
            canvas.DrawText(line, new Point(145 - line.Width / 2, 7.5 - line.Height / 2));
        }
    }
}
