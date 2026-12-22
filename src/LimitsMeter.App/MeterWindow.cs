using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using LimitsMeter.App.Pasta;
using LimitsMeter.Core;
using LimitsMeter.Core.Pasta;
using Microsoft.Win32;

namespace LimitsMeter.App;

/// <summary>The widget on the desktop. It is opaque: a transparent window would be copied through memory in every frame.</summary>
internal sealed class MeterWindow : Window
{
    private const double EngineWidth = 290, EngineHeight = 191, FooterHeight = 17, Gap = 3;
    private const int DisplayChanged = 0x7E, SettingChanged = 0x1A, ScaleChanged = 0x2E0, RightUp = 0x205;
    private readonly Meter meter;
    private readonly Action<Place, string> moved;
    private readonly Func<IReadOnlyList<MenuItem>> menu;
    private readonly Action connect;
    private readonly Action<Service>? choose;
    private readonly bool peek;
    private readonly Stage stage = new();
    private readonly DispatcherTimer frames, seconds;
    private readonly Stopwatch clock = new();
    private Settings settings;
    private Dictionary<Service, CardView> cards = [];
    private Dictionary<Service, PastaView> scenes = [];
    private Sprites? sprites;
    private Dictionary<(Service Service, bool Other), PaceView> paces = [];
    private FooterView? footer;
    private GroupView? group;
    private SimpleView? simple;
    private IntPtr handle;
    private bool covered, locked;
    private readonly DispatcherTimer rest = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly ToolTip hint = new() { Placement = PlacementMode.Mouse, MaxWidth = 330 };
    private (Service Service, bool? Weekly, bool? Other)? pointed; // Neither: the eater.

    public MeterWindow(Meter meter, Settings settings, Action<Place, string> moved, Func<IReadOnlyList<MenuItem>> menu, Action connect, Action<Service>? choose = null, bool peek = false)
    {
        (this.meter, this.settings, this.moved, this.menu, this.connect) = (meter, settings, moved, menu, connect);
        (this.choose, this.peek) = (choose, peek);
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
            Clear();
        };
        Plan();
    }

    private bool Simple => peek || settings.SimpleView;
    /// <summary>The chosen size, or less when the whole widget would not fit on the screen: Windows would cut off its end.</summary>
    private double Zoom => peek ? 1 : Math.Min(settings.Size / 100.0, most);
    private double most = double.MaxValue;
    private Service[] Shown => settings.Shown();
    private bool HasPasta => Shown.Any(service => settings.Of(service).Scene == Scene.Pasta);
    /// <summary>The scene with pasta is wider; engines beside it grow to the same width.</summary>
    private double Grown => HasPasta ? PastaView.Width / EngineWidth : 1;
    private double HeightOf(Service service) => (IsPasta(service) ? (IsDouble(service) ? PastaView.Tall : PastaView.Height) + Gap : EngineHeight * Grown) + PaceHeight(service) * Grown;
    private double PaceHeight(Service service) => PaceView.HeightFor(settings.PanelSize, PlanOf(service), service == Service.Antigravity && !IsDouble(service));
    private bool IsPasta(Service service) => settings.Of(service).Scene == Scene.Pasta;
    /// <summary>Two groups of limits on one card. It is wider than the others and stands out like a shelf.</summary>
    private bool IsDouble(Service service) => service == Service.Antigravity && IsPasta(service);
    private PaceView.Plan PlanOf(Service service) => !IsPasta(service) ? PaceView.Plan.Untimed : IsDouble(service) ? PaceView.Plan.Narrow : PaceView.Plan.Timed;
    private double WidthOf(Service service) => IsDouble(service) ? PastaView.Wide : EngineWidth * Grown;
    private double Widest => Shown.Max(WidthOf);
    /// <summary>At the right edge of the screen the cards keep to the right, and the shelf looks inwards.</summary>
    private double LeftOf(Service service) => right ? Widest - WidthOf(service) : 0;
    private bool right;
    private double TopOf(int row) => Shown.Take(row).Sum(HeightOf);
    private double FooterTop => TopOf(Shown.Length) - Grown;
    private (double Width, double Height) Natural => Simple ? (SimpleView.Width, SimpleView.Height(settings)) : (Widest, FooterTop + FooterHeight * Grown);
    private (int Width, int Height) Pixels => ((int)Math.Round(Natural.Width * Zoom), (int)Math.Round(Natural.Height * Zoom));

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
        var other = LimitModel.Services.Any(service => Plain(old.Of(service)) != Plain(value.Of(service)));
        var resized = other || old.Size != value.Size || old.PanelSize != value.PanelSize || old.SimpleView != value.SimpleView;
        if (!peek && resized) Put();
        if (resized) Build();
        Plan();
        Draw();
    }

    /// <summary>What needs new pictures when it changes.</summary>
    private static (string, bool, Scene) Plain(Look look) => (look.Color, look.Shown, look.Scene);

    /// <summary>The place remembered for these monitors, or the nearest visible one.</summary>
    private void Put()
    {
        if (handle == IntPtr.Zero) return;
        if (!peek && Native.Room(settings.Places.GetValueOrDefault(Native.Monitors()), Pixels.Width, Pixels.Height) is var (roomWidth, roomHeight))
            most = Math.Min(roomWidth / Natural.Width, roomHeight / Natural.Height);
        var (width, height) = Pixels;
        var place = peek ? Native.NearClock(width, height) : Native.Fit(settings.Places.GetValueOrDefault(Native.Monitors()), width, height);
        Native.Move(handle, place.Left, place.Top, width, height);
        right = Native.OnRight(place.Left + width / 2, place.Top + height / 2);
        Native.Shape(handle, Simple || Shown.All(service => WidthOf(service) == Widest) ? []
            : [.. Shown.Select((service, i) => Cut(LeftOf(service), TopOf(i), WidthOf(service), i + 1 < Shown.Length ? TopOf(i + 1) : FooterTop)), Cut(0, FooterTop, Widest, Natural.Height)]);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        stage.Root.Transform = new ScaleTransform(Zoom / dpi, Zoom / dpi); // Sizes are in pixels, the same on every monitor.

        (int, int, int, int) Cut(double left, double top, double wide, double end) =>
            ((int)Math.Round(left * Zoom), (int)Math.Round(top * Zoom), (int)Math.Round((left + wide) * Zoom), (int)Math.Round(end * Zoom));
    }

    /// <summary>The screen is another one: the pictures are made anew only when their size changes.</summary>
    private void Refit()
    {
        var before = (Zoom, right);
        Put();
        if ((Zoom, right) == before) return;
        Build();
        Draw();
    }

    /// <summary>All pictures are made here, once for these colors and this size.</summary>
    private void Build()
    {
        frames.Stop();
        Point(null);
        Clear();
        if (Simple)
        {
            simple = new SimpleView(Zoom);
            stage.Root.Children.Add(simple);
            Draw();
            return;
        }
        for (var i = 0; i < Shown.Length; i++)
        {
            var (service, look) = (Shown[i], settings.Of(Shown[i]));
            ContainerVisual card = look.Scene == Scene.Pasta
                ? scenes[service] = new PastaView(service, IsDouble(service), Zoom, sprites ??= new Sprites(Math.Ceiling(Zoom * PastaView.Width / Card.Width * 1.5 * 2) / 2))
                : cards[service] = new CardView(new CardArt(Settings.ColorOf(look.Color)!.Value, Zoom * Grown), Logos.Of(service), Zoom * Grown) { Transform = new ScaleTransform(Grown, Grown) };
            card.Offset = new Vector(Math.Round(LeftOf(service) * Zoom) / Zoom, Math.Round(TopOf(i) * Zoom) / Zoom); // On a whole pixel, or a ready picture would be blurred.
            stage.Root.Children.Add(card);
            foreach (var other in IsDouble(service) ? new[] { false, true } : [false])
            {
                var pace = paces[(service, other)] = new PaceView(Settings.ColorOf(look.Color)!.Value, settings.PanelSize, PlanOf(service), service == Service.Antigravity && !IsDouble(service),
                    WidthOf(service) / Grown / (IsDouble(service) ? 2 : 1), Zoom * Grown)
                {
                    Offset = new Vector(LeftOf(service) + (other ? WidthOf(service) / 2 : 0), TopOf(i + 1) - (PaceHeight(service) + 1) * Grown), Transform = new ScaleTransform(Grown, Grown),
                };
                stage.Root.Children.Add(pace);
            }
            if (service != Service.Antigravity || look.Scene != Scene.Engine) continue;
            group = new GroupView(Zoom * Grown) { Offset = card.Offset, Transform = new ScaleTransform(Grown, Grown) };
            stage.Root.Children.Add(group);
        }
        footer = new FooterView(Widest / Grown, Zoom * Grown) { Offset = new Vector(0, FooterTop), Transform = new ScaleTransform(Grown, Grown) };
        stage.Root.Children.Add(footer);
        Draw();
    }

    private void Clear()
    {
        stage.Root.Children.Clear();
        (simple, footer, group, cards, paces) = (null, null, null, [], []);
        foreach (var scene in scenes.Values) scene.Dispose();
        scenes = [];
        sprites?.Dispose();
        sprites = null;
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
        if (cards.Count + scenes.Count == 0) return;
        foreach (var (service, card) in cards) card.Write(meter.TextOf(service, settings.Of(service).Name));
        var costume = settings.Costume is { } chosen ? Script.Costumes.First(item => item.Id == chosen) : Rules.CostumeOf(DateTime.Today);
        foreach (var (service, scene) in scenes)
        {
            var look = settings.Of(service);
            var own = scene.Double ? Part(false) : new PastaView.Part(Portion.Of(meter.Model[service], meter.Now, meter.ShareOf(service)), meter.TextOf(service, look.Name));
            scene.Write(own, scene.Double ? Part(true) : null, look.Name, look.Color, costume, settings.EaterOf(service), (settings.EaterOf(Service.Claude), settings.EaterOf(Service.Codex)));

            PastaView.Part Part(bool other) => meter.PartOf(other, look.Name) is var (data, text) ? new(data, text) : default;
        }
        foreach (var ((service, other), pace) in paces)
            if (IsDouble(service)) pace.Write(meter.PartOf(other, "").Data, null);
            else pace.Write(Portion.Of(meter.Model[service], meter.Now, meter.ShareOf(service)), Beside(service));
        group?.Write(meter.GroupOf(Service.Antigravity));
        footer!.Write(meter.Footer);
        if (frames.IsEnabled && Alive) { Pace(); return; }
        frames.Stop();
        foreach (var service in cards.Keys) Picture(service);
        foreach (var scene in scenes.Values)
            if (meter.Paused) scene.Settle();
            else scene.Step(0);
        if (!Alive || covered || locked) return;
        Pace();
        clock.Restart();
        frames.Start();
    }

    /// <summary>The group of limits that is not on the card.</summary>
    private (string Name, double? Week, double? Short)? Beside(Service service)
    {
        if (service != Service.Antigravity) return null;
        var other = !meter.Model.Turned;
        var row = meter.Model.GroupOf(other).Now;
        return (other ? LimitModel.OtherGroup : LimitModel.OwnGroup, row.Weekly, row.Short);
    }

    private bool Alive => cards.Keys.Any(meter.Alive) || !meter.Paused && scenes.Values.Any(scene => scene.Period != null);

    /// <summary>Use shorter frames while the engine moves so its spokes remain easy to follow. The film needs only 12 a second.</summary>
    private void Pace()
    {
        var wanted = cards.Keys.Where(meter.Alive).Select(service => meter.MachineOf(service).Moving ? .03 : .1)
            .Concat(meter.Paused ? [] : scenes.Values.Select(scene => scene.Period ?? 1)).DefaultIfEmpty(1).Min();
        if (Math.Abs(frames.Interval.TotalSeconds - wanted) > .001) frames.Interval = TimeSpan.FromSeconds(wanted);
    }

    private void Frame()
    {
        var alive = cards.Keys.Where(meter.Alive).ToArray();
        var passed = clock.Elapsed.TotalSeconds;
        meter.Frame(Math.Min(.2, passed));
        clock.Restart();
        foreach (var service in alive) Picture(service);
        if (!meter.Paused) foreach (var scene in scenes.Values) scene.Step(passed);
        if (Alive) Pace();
        else frames.Stop();
    }

    private void Picture(Service service)
    {
        var (card, machine, limits) = (cards[service], meter.MachineOf(service), meter.Model[service]);
        card.Turn(machine);
        card.Flow(machine, limits, meter.ShareOf(service), meter.Now);
    }

    private (Service, bool? Weekly, bool? Other)? VesselAt(Point place)
    {
        if (Simple) return null;
        var dot = stage.Root.Transform.Inverse!.Transform(place);
        foreach (var (service, card) in cards)
        {
            var inside = card.Transform.Inverse!.Transform(dot - card.Offset);
            if (CardArt.TankGlass.Contains(inside)) return (service, true, null);
            if (CardArt.BoilerGlass.Contains(inside)) return (service, false, null);
        }
        foreach (var (service, scene) in scenes)
        {
            var (x, y) = ((dot.X - scene.Offset.X) * Card.Width / PastaView.Width, (dot.Y - scene.Offset.Y) * Card.Width / PastaView.Width);
            if (x < 0 || x >= (scene.Double ? Card.Wide : Card.Width) || y < 0 || y >= (scene.Double ? Card.Tall : Card.Height)) continue;
            if (x >= Card.Table && x < Card.Width) return (service, null, null);
            var high = y - (scene.Double ? Card.Lift : 0) < (Card.Height - Card.Footer) / 2;
            var hangs = service == Service.Antigravity && !(scene.Double && x > Card.Table); // There the bowl is above the bottle.
            return (service, high == hangs, scene.Double ? x > Card.Table : null);
        }
        foreach (var ((service, other), pace) in paces)
            if (pace.WeeklyAt(pace.Transform.Inverse!.Transform(dot - pace.Offset)) is { } weekly) return (service, weekly, IsDouble(service) ? other : null);
        return null;
    }

    /// <summary>The pointer is over another vessel or over none.</summary>
    private void Point((Service, bool?, bool?)? vessel)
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
        if (pointed is not var (service, weekly, other) || (weekly is { } week ? meter.HintOf(service, week, settings.Of(service).Scene == Scene.Engine, other) : "Нажмите, чтобы выбрать, кто ест.") is not { } text) return;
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
            else if (!Simple && scenes.ContainsKey(ServiceAt(line))) choose?.Invoke(ServiceAt(line));
            return;
        }
        var (width, height) = Pixels;
        var place = Native.Fit(Native.PlaceOf(handle), width, height);
        Native.Move(handle, place.Left, place.Top, width, height);
        moved(place, Native.Monitors());
        Refit(); // It may be another screen now.
    }

    private Service ServiceAt(double line)
    {
        if (Simple)
        {
            var rows = SimpleView.Order(settings);
            return rows[Math.Clamp((int)(line / SimpleView.Row), 0, rows.Length - 1)].Service;
        }
        return Shown[Enumerable.Range(0, Shown.Length).Last(row => row == 0 || line >= TopOf(row))];
    }

    private IntPtr Receive(IntPtr window, int message, IntPtr word, IntPtr data, ref bool handled)
    {
        switch (message)
        {
            case DisplayChanged:
            case SettingChanged when (int)word == 0x2F: // The work area: the taskbar has moved.
            case ScaleChanged:
                Dispatcher.BeginInvoke(Refit, DispatcherPriority.Background); // After WPF has had its own say.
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

    /// <summary>Under every card: how fast the service spends its limits and whether they will last. It has a line of its own, so that the card has more room for the rest.</summary>
    private sealed class PaceView(Color color, int size, PaceView.Plan plan, bool grouped, double wide, double dpi) : DrawingVisual
    {
        /// <summary>Untimed: the steam engine has the time until the reset on its clocks. Narrow: half of a wide card, the limits always one under the other.</summary>
        public enum Plan { Untimed, Timed, Narrow }

        private const double Edges = 9;

        /// <summary>The size of the letters is chosen apart from that of the widget. Large ones do not fit side by side: then there are two rows for each limit.</summary>
        /// <param name="grouped">The last line tells about the other group of limits.</param>
        public static double HeightFor(int size, Plan plan, bool grouped) => Math.Round((RowsFor(size, plan) + (grouped ? MoreFor(size) : 0)) * FontFor(size) * 1.1 + Edges - 1);
        private static double FontFor(int size) => 15 * size / 100.0;
        private static int RowsFor(int size, Plan plan) => plan == Plan.Narrow ? Large(size) ? 6 : 4 : Large(size) ? 4 : plan == Plan.Timed ? 3 : 2;
        private static double MoreFor(int size) => Large(size) ? 2.2 : 1.2;
        private static bool Large(int size) => size > 110;

        private static readonly FontFamily Family = new("Segoe UI");
        private static readonly Typeface Plain = new(Family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            Strong = new(Family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        private static readonly Brush Face = Palette.Solid(250, 243, 224);
        private static readonly Pen Hand = new(Palette.Solid(60, 40, 28), 1.3);
        private static readonly Brush Dim = Palette.Solid(190, 202, 206), Good = Palette.Solid(185, 220, 166), Amber = Palette.Solid(255, 196, 92);
        private readonly Brush ink = Palette.Solid(Palette.Mix(color, Colors.White, .55)), plate = Palette.Solid(Palette.Mix(color, Palette.Rgb(9, 12, 15), .84));
        private readonly Pen edge = new(Palette.Solid(color), 1.2);
        private (Balance? Short, Balance? Week, string ShortPace, string WeekPace, string ShortWait, string WeekWait, (string, double?, double?)? Other)? drawn;
        private double Own => (HeightFor(size, plan, false) - Edges + 1) / RowsFor(size, plan); // One line.

        /// <summary>Which limit is under the pointer.</summary>
        public bool? WeeklyAt(Point place)
        {
            var end = HeightFor(size, plan, false) - 4;
            if (place.X < 1 || place.X > wide - 1 || place.Y < 0 || place.Y > end) return null;
            return plan == Plan.Timed && !Large(size) ? place.X > 145 : place.Y > end / 2;
        }

        public void Write(Portion data, (string Name, double? Week, double? Short)? other)
        {
            var pace = data.Pace is >= .005 ? data.Pace : null;
            var next = (Left(data.Short, data.ShortLeft, Rules.ShortMinutes, data.ShortEnds, pace == null), Left(data.Week, data.WeekLeft, Rules.WeekMinutes, data.WeekEnds, pace == null), Speed(data.Short, pace), Speed(data.Week, pace * data.Share), Rules.Wait(data.ShortLeft), Rules.Wait(data.WeekLeft), other);
            if (next == drawn) return;
            drawn = next;
            using var canvas = RenderOpen();
            canvas.DrawRoundedRectangle(plate, edge, new Rect(1, .6, wide - 2, HeightFor(size, plan, grouped) - 3.2), 7, 7);
            const double from = 10, gap = 9;
            var to = wide - 10;
            var font = FontFor(size);
            (string Name, Balance? Balance, string Speed, string Wait)[] rows = [("5 ч", next.Item1, next.Item3, next.Item5), ("неделя", next.Item2, next.Item4, next.Item6)];
            var step = Own;
            var line = .6 + (Edges - 3.2) / 2 + step / 2;
            if (other is { } beside) { Beside(beside); font = FontFor(size); line = .6 + (Edges - 3.2) / 2 + step / 2; }
            if (plan != Plan.Untimed) { Timed(); return; }
            if (size > 165) rows[1].Name = "нед."; // By the size and not by the words, so that all the cards look the same.
            font *= Math.Min(1, (to - from) / Whole()); // Rare long words become smaller.
            var second = from + rows.Max(row => Words(row.Name, false, Dim).Width) + gap;
            foreach (var row in rows)
            {
                Put(Words(row.Name, false, Dim), from);
                Put(Words(row.Balance?.Text ?? "", true, row.Balance?.Fits == true ? Good : Amber), second);
                if (Large(size)) line += step;
                var speed = Words(row.Speed, true, row.Speed.StartsWith('-') ? ink : Dim);
                Put(speed, Large(size) ? second : to - speed.Width);
                line += step;
            }

            // Dim and in the end: these limits are not being spent now.
            void Beside((string Name, double? Week, double? Short) item)
            {
                var top = HeightFor(size, plan, false) - 3;
                canvas.DrawLine(edge, new Point(from, top), new Point(to, top));
                var low = item.Week <= 10 || item.Short <= 10;
                var numbers = $"5 ч {CardText.Percent(item.Short)} · нед. {CardText.Percent(item.Week)}";
                var widest = Large(size) ? Math.Max(Words(item.Name, false, Dim).Width, Words(numbers, true, Dim).Width) : Words(item.Name, false, Dim).Width + gap + Words(numbers, true, Dim).Width;
                font *= Math.Min(1, (to - from) / widest);
                line = top + step * .6;
                Put(Words(item.Name, false, Dim), from);
                if (Large(size)) line += step;
                var words = Words(numbers, true, low ? Amber : Brushes.White);
                Put(words, Large(size) ? from : to - words.Width);
            }

            // Small: the limits side by side. Large: one under the other.
            void Timed()
            {
                var beside = plan == Plan.Timed && !Large(size);
                var apart = plan == Plan.Narrow && Large(size); // The speed has a line of its own.
                var room = beside ? 132.0 : to - from;
                var need = rows.Max(row => Math.Max(Head(row).Sum(part => part.Width) + font * 1.5,
                    beside ? 0 : Words(row.Balance?.Text ?? "", true, Dim).Width + (apart ? 0 : gap + Words(row.Speed, true, Dim).Width)));
                font *= Math.Min(1, room / need);
                if (beside) canvas.DrawLine(edge, new Point(145, 6), new Point(145, HeightFor(size, plan, false) - 8));
                var first = line;
                for (var i = 0; i < 2; i++)
                {
                    var row = rows[i];
                    var (balance, speed) = (Words(row.Balance?.Text ?? "", true, row.Balance?.Fits == true ? Good : Amber), Words(row.Speed, true, row.Speed.StartsWith('-') ? ink : Dim));
                    var head = Head(row);
                    if (beside)
                    {
                        line = first;
                        var middle = i == 0 ? 73 : 217;
                        Top(head, middle - (head[0].Width + head[1].Width + font * 1.5) / 2);
                        line += step;
                        Put(balance, middle - balance.Width / 2);
                        line += step;
                        Put(speed, middle - speed.Width / 2);
                        continue;
                    }
                    Top(head, from);
                    line += step;
                    Put(balance, from);
                    if (apart) line += step;
                    Put(speed, apart ? from : to - speed.Width);
                    line += step;
                }
            }

            FormattedText[] Head((string Name, Balance? Balance, string Speed, string Wait) row) => [Words(row.Name, false, Dim), Words(row.Wait, true, Brushes.White)];

            // A clock instead of the word "reset", as on the steam engine.
            void Top(FormattedText[] head, double x)
            {
                Put(head[0], x);
                var (dial, middle) = (font * .4, new Point(x + head[0].Width + font * .8, line + font * .04));
                canvas.DrawEllipse(Face, null, middle, dial, dial);
                canvas.DrawLine(Hand, middle, new Point(middle.X, middle.Y - dial * .7));
                canvas.DrawLine(Hand, middle, new Point(middle.X + dial * .55, middle.Y + dial * .2));
                Put(head[1], x + head[0].Width + font * 1.5);
            }

            void Put(FormattedText words, double x) => canvas.DrawText(words, new Point(x, line - words.Height / 2));

            FormattedText Words(string text, bool loud, Brush brush) =>
                new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, loud ? Strong : Plain, font, brush, dpi);

            double Whole()
            {
                var (balance, speed) = (rows.Max(row => Words(row.Balance?.Text ?? "", true, Dim).Width), rows.Max(row => Words(row.Speed, true, Dim).Width));
                return rows.Max(row => Words(row.Name, false, Dim).Width) + gap + (Large(size) ? Math.Max(balance, speed) : balance + gap + speed);
            }

            static Balance? Left(double? told, double? left, double whole, bool ends, bool rests) =>
                told > 0 && Rules.BalanceOf(told, Rules.Even(left, whole)) is { } balance ? balance with { Ends = ends, Rests = rests } : null;
            static string Speed(double? told, double? value) => told == null ? "--"
                : value is { } spent ? "-" + spent.ToString(spent < .1 ? "0.00" : "0.0", CultureInfo.InvariantCulture) + "%/мин" : "расхода нет";
        }
    }

    /// <summary>On the steam engine: whose limits of the two groups are in the tanks.</summary>
    private sealed class GroupView(double dpi) : DrawingVisual
    {
        private static readonly Typeface Strong = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        private static readonly Brush Plate = Palette.Solid(243, 230, 200), Ink = Palette.Solid(42, 28, 18), Shade = Palette.Solid(5, 8, 10, 140);
        private string? drawn;

        public void Write(string? name)
        {
            if (name == drawn) return;
            drawn = name;
            using var canvas = RenderOpen();
            if (name == null) return;
            var words = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Strong, 13, Ink, dpi);
            var place = new Rect(213 - words.Width / 2 - 8, 68, words.Width + 16, 19);
            canvas.DrawRoundedRectangle(Shade, null, Rect.Offset(place, 1, 1.4), 4, 4);
            canvas.DrawRoundedRectangle(Plate, null, place, 4, 4);
            canvas.DrawText(words, new Point(place.X + 8, place.Y + (place.Height - words.Height) / 2));
        }
    }

    private sealed class FooterView(double wide, double dpi) : DrawingVisual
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
            canvas.DrawRoundedRectangle(Plate, Edge, new Rect(1, 0, wide - 2, 16), 8, 8);
            var line = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 12, Ink, dpi);
            canvas.DrawText(line, new Point(wide / 2 - line.Width / 2, 7.5 - line.Height / 2));
        }
    }
}
