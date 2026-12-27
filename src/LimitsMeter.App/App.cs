using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using AppSupport;
using LimitsMeter.Core;
using LimitsMeter.Core.Costs;
using Microsoft.Win32;

namespace LimitsMeter.App;

/// <summary>Starts the widget and holds everything together.</summary>
internal sealed class App : Application
{
    private const string InstallId = "{B4C5A0D7-52A4-4B7E-8B5D-1B7D0F1C6E92}";
    private readonly string folder, settingsFile;
    private readonly Journal journal;
    private readonly RunLog log;
    private readonly Calls calls;
    private readonly SettingsFile settingsState;
    private readonly Feedback feedback;
    private readonly Updates updates;
    private readonly Meter meter;
    private readonly Usage usage;
    private readonly Expense expense;
    private readonly History? history;
    private readonly Costs? costs;
    private readonly DispatcherTimer costsCheck = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
    private readonly IReadOnlyList<Connection> connections;
    private readonly Dictionary<(Service, string), Connection> otherConnections = [];
    private readonly MeterWindow window;
    private readonly TrayIcon tray;
    private readonly ReadingState[] states = [.. LimitModel.Services.Select(_ => ReadingState.Ok)];
    private readonly Queue<DateTime> faults = [];
    private Settings settings;
    private SettingsWindow? settingsWindow;
    private HistoryWindow? historyWindow;
    private EaterWindow? eaterWindow;
    private MeterWindow? peekWindow;
    private readonly DispatcherTimer peekTimeout = new() { Interval = TimeSpan.FromSeconds(5) };

    [STAThread]
    private static int Main(string[] arguments)
    {
        // For the check of the installer: asks every service once, without a window.
        if (arguments is ["--check", var file]) return Check(file);
        // --demo 3 starts with the third sample.
        var demo = arguments.Contains("--demo");
        var sample = demo && int.TryParse(arguments.ElementAtOrDefault(Array.IndexOf(arguments, "--demo") + 1), out var number) ? number : 1;
        var info = Info(demo);
        // The demo writes there too: a report from it must tell what has happened to the real widget.
        var journal = new Journal(info with { DataFolder = DataFolder(demo: false) }) { Marks = RunLog.Marks(demo) };
        // --rescue: the widget has just failed, perhaps at its start. Only the update and the message to the developer are offered.
        var rescue = arguments.Contains(Crash.Argument);
        Crash.Watch(journal, demo || rescue ? null : Crash.Restart);
        var (log, updated) = (new RunLog(journal), arguments.Contains("--updated"));
        log.Start(rescue ? "rescue" : demo ? "demo" : updated ? "updated" : "usual", rescue ? "program" : updated ? "update" : RunLog.WithWindows() ? "windows" : "person");
        AnswerHere();
        var here = LockName(OwnFolder);
        if (rescue) return Rescue(hung: false);
        var only = demo ? here + ".Demo" : here;
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, only + ".Show", out var first);
        if (!first)
        {
            if (Comes(show, only + ".Shown")) // The one that already runs has come forward.
            {
                log.Leave("already_running");
                log.Exit();
                return 0;
            }
            if (EventWaitHandle.TryOpenExisting(only + ".Shown", out var there))
            {
                there.Dispose();
                journal.Add(new JournalEvent(Guid.NewGuid().ToString(), "failed", "second_start", new EventError("NotResponding", null, null)));
                return Rescue(hung: true);
            }
            // It was just leaving: this one takes its place.
        }
        using var shown = new EventWaitHandle(false, EventResetMode.AutoReset, only + ".Shown");
        // The installer asks exactly this process to leave, also when the widget is hidden.
        using var leave = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\LimitsMeter.Exit.{Environment.ProcessId}");
        var app = new App(demo ? sample : 0, updated, info, journal, log);
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => app.Dispatcher.BeginInvoke(() => { app.ShowWidget(); shown.Set(); }), null, -1, executeOnlyOnce: false);
        ThreadPool.RegisterWaitForSingleObject(leave, (_, _) => app.Dispatcher.BeginInvoke(() => app.Leave("installer")), null, -1, executeOnlyOnce: true);
        return app.Run();

        int Rescue(bool hung)
        {
            var code = RescueWindow.Run(UpdatesOf(info, journal, demo) with { Calls = new(log.Tell) }, FeedbackOf(info, journal), log, here, hung);
            log.Exit();
            return code;
        }
    }

    /// <summary>For repeating a failure: another folder is another widget, which runs beside the usual one. See docs/bench.md.</summary>
    private static string? OwnFolder => Environment.GetEnvironmentVariable("LIMITS_METER_DATA") is { Length: > 0 } folder ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) : null;

    internal static string LockName(string? folder) => @"Local\LimitsMeter" + (folder == null ? ""
        : "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folder.ToUpperInvariant())))[..16]);

    private void Leave(string why)
    {
        log.Leave(why);
        Shutdown();
    }

    /// <summary>Asks the widget that already runs to come forward. False when its window does not answer.</summary>
    private static bool Comes(EventWaitHandle show, string answer)
    {
        // Builds up to 0022 do not answer at all, so nothing can be said about them.
        if (!EventWaitHandle.TryOpenExisting(answer, out var shown)) { show.Set(); return true; }
        using (shown)
        {
            shown.Reset(); // A late answer to somebody before.
            show.Set();
            return shown.WaitOne(TimeSpan.FromSeconds(15)); // Perhaps it is still starting.
        }
    }

    private static string DataFolder(bool demo)
    {
        var usual = OwnFolder ?? Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Path.GetTempPath(), "LimitsMeter");
        return demo ? Path.Combine(usual, "demo") : usual;
    }

    /// <summary>
    /// From the very beginning answers come back to this thread. The message loop would arrange it only later,
    /// and what is asked while the widget is being built would be drawn from another thread and end the program.
    /// </summary>
    internal static void AnswerHere() => SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

    private static AppInfo Info(bool demo) =>
        AppInfo.From(Assembly.GetExecutingAssembly(), "limits-meter", "IavnFGV/limits-meter", "LimitsMeter", DataFolder(demo), InstallId);

    private static Feedback FeedbackOf(AppInfo info, Journal journal) => new(info, journal, Path.Combine(AppContext.BaseDirectory, "report-hub.json"));

    private static Updates UpdatesOf(AppInfo info, Journal journal, bool demo)
    {
        var root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!;
        return new(info, new UpdateChecker(info), new UpdateDownload(info, journal), new UpdateInstall(info, journal, root, demo));
    }

    /// <summary>The look of all windows.</summary>
    internal static void Dress(Application app)
    {
        foreach (var theme in new[] { "Dark", "Styles" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/LimitsMeter;component/Themes/{theme}.xaml") });
    }

    private static int Check(string file)
    {
        var answers = new Usage(DataFolder(demo: false)).ReadAll(LimitModel.Services).GetAwaiter().GetResult();
        File.WriteAllLines(file, answers.Select(item => $"{item.Key}={item.Value.State}"));
        return 0;
    }

    /// <param name="sample">Number of the first demo sample, 0 for real data.</param>
    private App(int sample, bool updated, AppInfo info, Journal journal, RunLog log)
    {
        var demo = sample > 0;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        (this.journal, this.log, calls) = (journal, log, new Calls(log.Tell));
        folder = info.DataFolder;
        settingsFile = Path.Combine(folder, "settings.json");
        settings = Settings.Load(settingsFile, out settingsState);
        var offer = settings.OfferPasta();
        if (offer != null) (settings = offer).Save(settingsFile);
        log.State(settings, settingsState);
        Dress(this);
        feedback = FeedbackOf(info, journal);
        updates = UpdatesOf(info, journal, demo) with { Still = () => settings.Paused, Calls = calls };
        DispatcherUnhandledException += Failed;

        expense = new Expense(demo ? null : Path.Combine(folder, "expense.json"));
        usage = new Usage(folder, calls: calls, board: demo ? null : new Board(Board.UsualPath), expense: expense);
        var watcher = new Watcher(folder, SignIns.Usual, usage, () => settings.ClaudeFolders);
        history = demo ? null : new History(Path.Combine(folder, "history.csv"), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        if (!demo)
        {
            var spending = new Spending(Path.Combine(folder, "spending.csv"));
            costs = new Costs(spending, new Prices(Path.Combine(folder, "prices.json")),
                () => CostFolders(spending), ReadPage, () => DateTimeOffset.UtcNow.ToUnixTimeSeconds(), calls);
            foreach (var service in new[] { Service.Codex, Service.Claude }) costs.Recall(SignIns.Usual.Main(service), history!.AllSamples(service), SecondAccount(service));
            // Not at once: the start of Windows is busy enough. Then it asks often, but works once a day.
            costsCheck.Tick += async (_, _) => { costsCheck.Interval = TimeSpan.FromMinutes(30); if (meter!.Held == Hold.None) await costs.Refresh(looking: false); };
            costsCheck.Start();
        }
        meter = new Meter(demo, () => DateTimeOffset.UtcNow.ToUnixTimeSeconds(), services => Task.Run(() => usage.ReadAll(services)), () => Task.Run(Activity.Ages),
            history, account => Task.Run(() => usage.Read(account.Service, home: account.HomeIn(folder))), accounts => Task.Run(() => watcher.Look(accounts)), account => usage.StampOf(account.Service, account.HomeIn(folder)), () => Task.Run(Network.Metered)) { UsualShare = settings.BoilerShare / 100.0, SpentToday = expense.TrafficToday };
        for (var i = 1; i < Math.Min(sample, Meter.SampleCount); i++) meter.RefreshNow();
        meter.Use(settings.AllAccounts());
        if (!demo) meter.Restore(new LimitsFile(Path.Combine(folder, "limits.json"), meter).Load(settings.AllAccounts()));
        meter.Watch(settings.Watch);
        meter.Show(settings.Shown());
        meter.Pause(settings.Paused);
        connections = [.. LimitModel.Services.Select(service => Connect(service, usage))];
        tray = new TrayIcon(ToggleWidget, Items, Peek);
        peekTimeout.Tick += (_, _) => StopPeek();
        meter.Alert += text => { if (settings.Notifications) tray.Tell("Limits Meter", text); };
        meter.Changed += Told;
        meter.Changed += NoteLogins;
        if (!demo)
        {
            var limitsFile = new LimitsFile(Path.Combine(folder, "limits.json"), meter);
            meter.Changed += () => limitsFile.Save(); // A failure is no trouble of the widget: it is tried again at the next change.
        }
        window = new MeterWindow(meter, settings, (place, monitors) => Change(settings.With(monitors, place)), Items, Repair, Choose);
        window.Closed += (_, _) => Shutdown();
        Exit += (_, _) => { usage.Dispose(); expense.Close(); peekTimeout.Stop(); costsCheck.Stop(); tray.Dispose(); SystemEvents.PowerModeChanged -= Slept; SystemEvents.SessionSwitch -= Locked; SystemEvents.DisplaySettingsChanged -= ScreensChanged; log.Exit(); };
        SessionEnding += (_, _) => Leave("windows");
        SystemEvents.PowerModeChanged += Slept;
        SystemEvents.SessionSwitch += Locked;
        SystemEvents.DisplaySettingsChanged += ScreensChanged;
        Startup += (_, _) =>
        {
            window.ContentRendered += (_, _) => log.Ready();
            if (settings.WidgetVisible) window.Show();
            else log.Ready();
            _ = Task.Run(async () => { log.Place(folder); if (!demo && settings.Watch) foreach (var service in settings.Shown()) await usage.VersionOf(service); });
            if (!tray.SetPeekKey(settings.PeekKey) && !demo) KeyBusy(settings.PeekKey);
            // One notification: the second one would take the place of the first.
            var news = new List<string>();
            if (updates.Installer.TakeResult(updated) is var (version, problem))
            {
                if (problem == null) news.Add($"Установлена версия {UpdatePage.Title(version)}.");
                else UpdateFailed(problem); // A window, not a notification: there the report can be sent.
            }
            if (offer != null) news.Add(PastaNews(settings.Shown()[0]));
            if (news.Count > 0) tray.Tell("Limits Meter", string.Join("\n", news));
        };
    }

    internal static string PastaNews(Service service) =>
        $"Новый вид: лимиты показывает едок макарон. Хотите вернуть паровую машину? Правая кнопка на виджете → {service} → «Паровая машина», так для каждого сервиса.";

    private void ShowWidget()
    {
        if (!settings.WidgetVisible) Change(settings with { WidgetVisible = true });
        window.Show();
        window.Activate();
    }

    private void ToggleWidget()
    {
        if (!window.IsVisible) { ShowWidget(); return; }
        window.Hide();
        Change(settings with { WidgetVisible = false });
    }

    /// <summary>Who eats for this service.</summary>
    private void Choose(Service service)
    {
        StopPeek();
        eaterWindow?.Close();
        eaterWindow = new EaterWindow(service, () => settings, Change);
        eaterWindow.Closed += (window, _) => { if (window == eaterWindow) eaterWindow = null; };
        eaterWindow.Show();
        eaterWindow.Activate();
    }

    private void Repair(Account account) => Open(account.Main && meter.LimitsOf(account)?.Shown.Now.State != ReadingState.Stranger ? Section.Connect : Section.Accounts);

    private IReadOnlyList<MenuItem> ItemsOf(Service service)
    {
        var look = settings.Of(service);
        var accounts = settings.AccountsOf(service);
        return
        [
            new("Показывать", () => Change(settings.With(service, look with { Shown = !look.Shown })), Checked: look.Shown, Off: look.Shown && settings.Shown().Length == 1),
            new(null),
            new("Паровая машина", () => Dress(Scene.Engine), Checked: look.Scene == Scene.Engine),
            new("Макароны", () => Dress(Scene.Pasta), Checked: look.Scene == Scene.Pasta),
            new("Кто ест…", () => Choose(service)),
            new(null),
            .. accounts.Length == 1 ? Array.Empty<MenuItem>() : [
                .. accounts.Select(account => new MenuItem($"На карточке: {account.Label}", () => Change(settings.With(account with { OnCard = true })), Checked: account.OnCard)),
                new(null),
                .. accounts.Select(account => new MenuItem($"В быстром просмотре: {account.Label}", () => Change(settings.With(account with { Quick = !account.Quick })), Checked: account.Quick)),
                new(null)],
            new("Аккаунты…", () => Open(Section.Accounts)),
        ];

        // A choice of a view means that it is to be seen.
        void Dress(Scene scene) => Change(settings.With(service, look with { Scene = scene, Shown = true }) with { SimpleView = false });
    }

    private void Pin(bool simple)
    {
        StopPeek();
        if (!settings.WidgetVisible || settings.SimpleView != simple)
            Change(settings with { SimpleView = simple, WidgetVisible = true });
        ShowWidget();
    }

    private void Peek()
    {
        peekWindow ??= new MeterWindow(meter, settings, (_, _) => { }, Items, Repair, peek: true);
        peekWindow.ShowPeek();
        peekTimeout.Stop();
        peekTimeout.Start();
    }

    private void StopPeek()
    {
        peekTimeout.Stop();
        peekWindow?.Hide();
    }

    private void OpenHistory()
    {
        StopPeek();
        if (historyWindow == null)
        {
            historyWindow = new HistoryWindow(history, meter, settings.PaperHistory, paper => Change(settings with { PaperHistory = paper }),
                stop => Task.Run(() => usage.ReadAccounts(stop), stop), costs);
            historyWindow.Closed += (_, _) => historyWindow = null;
        }
        historyWindow.Show();
        if (historyWindow.WindowState == WindowState.Minimized) historyWindow.WindowState = WindowState.Normal;
        historyWindow.Activate();
    }

    private IReadOnlyList<MenuItem> Items() =>
    [
        new(window.IsVisible ? "Скрыть виджет" : "Показать виджет", ToggleWidget, Main: !window.IsVisible),
        new("Быстрый просмотр", Peek),
        new("Закрепить простой вид", () => Pin(true), Checked: window.IsVisible && settings.SimpleView),
        new("Закрепить вид с анимацией", () => Pin(false), Checked: window.IsVisible && !settings.SimpleView),
        new("История замеров…", OpenHistory),
        new(null),
        new(meter.Demo ? "Следующий пример" : "Спросить сейчас", AskNow),
        new("Следить за остатками", () => Change(settings with { Watch = !settings.Watch }), Checked: settings.Watch),
        new(null),
        .. LimitModel.Services.Select(service => new MenuItem(service.ToString(), Inside: ItemsOf(service))),
        new(null),
        new("Анимация", () => Change(settings with { Paused = !settings.Paused }), Checked: !settings.Paused),
        new("Поверх других окон", () => Change(settings with { Topmost = !settings.Topmost }), Checked: settings.Topmost),
        new(null),
        new("Подключить сервисы…", () => Open(Section.Connect)),
        new("Аккаунты…", () => Open(Section.Accounts)),
        new(null),
        new("Настройки…", () => Open(Section.Widget)),
        new("Версия и обновления…", () => Open(Section.Update)),
        new("Написать разработчику…", () => Open(Section.Feedback)),
        new(null),
        new("Выйти", Shutdown),
    ];

    private void AskNow()
    {
        meter.RefreshNow();
        meter.RefreshOthers();
    }

    private async Task<string?> ReadPage(Uri address)
    {
        var page = await Costs.ReadPage(address);
        expense.Loaded(page?.Length ?? 0);
        return page;
    }

    /// <summary>For the settings: whether the limits are followed now, and what it costs.</summary>
    private Asking Asking() => new(meter, expense, AskNow);

    private Connection Connect(Service service, Usage usage)
    {
        var connection = meter.Demo ? Rehearsal(service)
            : new Connection(service, () => Task.Run(() => usage.ReadNamed(service)), stop => Install(service, stop), stop => { Forget(service, ""); return SignIn(service, null, stop); });
        connection.Changed += () =>
        {
            // The widget learns at once what has been connected here.
            if (!meter.Demo && connection.Step == ConnectStep.Ready && meter.Model[service].Now.State != ReadingState.Ok) meter.RefreshNow();
        };
        return connection;
    }

    private Task<bool> Install(Service service, CancellationToken stop) =>
        calls.Follow($"install_{RunLog.Name(service)}", () => Cli.Install(service, stop), done => (done ? "Ok" : "NotInstalled", done, null));

    private Task SignIn(Service service, Home? home, CancellationToken stop) =>
        calls.Follow($"sign_in_{RunLog.Name(service)}", async () => { await Cli.SignIn(service, home, stop); return true; }, _ => ("Closed", true, null), who: home?.Folder ?? "");

    private void Slept(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.StatusChange) log.Session(e.Mode == PowerModes.Suspend ? "sleep" : "wake");
    }

    private void Locked(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock) log.Session(e.Reason == SessionSwitchReason.SessionLock ? "lock" : "unlock");
    }

    private void ScreensChanged(object? sender, EventArgs e) => log.ScreensChanged();

    /// <summary>Whoever signs in now is the right one.</summary>
    private void Forget(Service service, string id)
    {
        if (settings.AccountsOf(service).FirstOrDefault(account => account.Id == id) is { Email: not null } known) Change(settings.With(known with { Email = null }));
    }

    /// <summary>Its sign-in goes on also when the window with the settings is closed.</summary>
    private Connection Connect(Account account)
    {
        if (account.Main) return connections.First(connection => connection.Service == account.Service);
        var key = (account.Service, account.Id);
        if (otherConnections.TryGetValue(key, out var known)) return known;
        var home = account.HomeIn(folder)!;
        var connection = meter.Demo ? Rehearsal(account.Service, ReadingState.SignIn, "work@example.com")
            : new Connection(account.Service, () => Task.Run(() => usage.Read(account.Service, home: home)), stop => Install(account.Service, stop), async stop =>
            {
                usage.Forget(home);
                Forget(account.Service, account.Id);
                await SignIn(account.Service, home, stop);
            });
        connection.Changed += () =>
        {
            if (connection.Step == ConnectStep.Ready && meter.LimitsOf(account)?.Shown.Now is not { State: ReadingState.Ok, Observed: not null }) meter.Refresh(account);
        };
        return otherConnections[key] = connection;
    }

    /// <summary>Removes it from the widget together with its sign-in on this computer. False when a file of it is still in use.</summary>
    private bool Remove(Account account)
    {
        if (otherConnections.Remove((account.Service, account.Id), out var connection)) connection.Cancel();
        Change(settings.Without(account));
        var home = account.HomeIn(folder)!;
        usage.Forget(home);
        return meter.Demo || home.Delete();
    }

    /// <summary>In the demo the same way is shown, but nothing is installed.</summary>
    private static Connection Rehearsal(Service service, ReadingState state = ReadingState.Missing, string account = "home@example.com")
    {
        return new Connection(service, async () => { await Task.Delay(700); return new Reading(84, null, 62, null, State: state, Account: state == ReadingState.Ok ? account : null); },
            async stop => { await Task.Delay(4000, stop); state = ReadingState.SignIn; return true; },
            async stop => { await Task.Delay(3000, stop); state = ReadingState.Ok; });
    }

    private void Open(Section section) => SettingsWindow().Open(section);

    private void UpdateFailed(string message) => SettingsWindow().UpdateFailed(message);

    private SettingsWindow SettingsWindow()
    {
        if (settingsWindow == null)
        {
            settingsWindow = new SettingsWindow(() => settings, Change, () => tray.ActivePeekKey == settings.PeekKey,
                meter.MeasuredShare, Asking(), connections, Connect, Remove, updates, feedback, () => Leave("update"));
            settingsWindow.Closed += (_, _) => settingsWindow = null;
        }
        return settingsWindow;
    }

    /// <summary>The choice works at once, also when it could not be saved.</summary>
    private bool Change(Settings value)
    {
        if (value.PeekKey != settings.PeekKey && !tray.SetPeekKey(value.PeekKey)) KeyBusy(value.PeekKey);
        if (value.Paused != settings.Paused) meter.Pause(value.Paused);
        settings = value;
        meter.Watch(value.Watch);
        log.State(value, settingsState);
        meter.UsualShare = value.BoilerShare / 100.0;
        meter.Use(value.AllAccounts());
        window.Use(value);
        meter.Show(value.Shown());
        peekWindow?.Use(value);
        if (settingsWindow is { IsActive: false }) settingsWindow.Redraw();
        return value.Save(settingsFile);
    }

    private void KeyBusy(string letter) => tray.Tell("Limits Meter", $"Не удалось включить Ctrl+Alt+{letter}: сочетание занято или недоступно. Быстрый просмотр есть в меню значка у часов.");

    /// <summary>Runs beside the window. Who is signed in to the folders of launchers can be learned only from the folders.</summary>
    private IEnumerable<LogFolder> CostFolders(Spending spending)
    {
        var now = settings;
        var homes = now.AllAccounts().Select(account => account.HomeIn(folder)).OfType<Home>().ToArray();
        foreach (var (signIn, email) in SignIns.Usual.ClaudeEmails(homes, now.ClaudeFolders)) spending.Saw(signIn, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), email);
        return SignIns.Usual.Folders(homes, now.ClaudeFolders);
    }

    private long SecondAccount(Service service)
    {
        var added = settings.AllAccounts().Where(account => account.Service == service).Select(account => account.HomeIn(folder)?.Folder).OfType<string>().Where(Directory.Exists).ToArray();
        return added.Length == 0 ? long.MaxValue : added.Min(home => new DateTimeOffset(Directory.GetCreationTimeUtc(home)).ToUnixTimeSeconds());
    }

    /// <summary>The program can be signed in to another account at any time, and its logs do not tell.</summary>
    private void NoteLogins()
    {
        if (costs == null || meter.Busy) return;
        if (settings.Learn(account => meter.LimitsOf(account)?.GroupOf(false).Now) is { } learned) Change(learned);
        foreach (var account in settings.AllAccounts().Where(account => account.Service != Service.Antigravity))
            if (meter.LimitsOf(account)?.GroupOf(false).Now is { State: ReadingState.Ok or ReadingState.Stranger, Account: { } email, Observed: { } at }) costs.Saw(account.HomeIn(folder)?.Folder ?? SignIns.Usual.Main(account.Service), email, at);
    }

    private void Told()
    {
        var lines = new List<string>();
        foreach (var service in meter.Shown)
        {
            var row = meter.Model[service].Now;
            lines.Add($"{service}{(meter.GroupOf(service) is { } group ? $" ({group})" : "")}: неделя {CardText.Percent(row.Weekly)}, 5 ч {CardText.Percent(row.Short)}");
            if (meter.Demo || meter.Busy || row.State == states[(int)service]) continue;
            // How the program has answered is written by Calls. That the answer was of another account is found out only by the meter.
            var stranger = row.State == ReadingState.Stranger;
            if (stranger || states[(int)service] == ReadingState.Stranger) Note(stranger ? new EventError(row.State.ToString(), null, null) : null, $"name_{RunLog.Name(service)}");
            states[(int)service] = row.State;
        }
        tray.Tip(string.Join("\n", lines));
        if (meter.Demo || settings.Introduced || !meter.Shown.All(service => Unconnected(meter.Model[service].Now.State))) return;
        Change(settings with { Introduced = true });
        Open(Section.Connect);
    }

    internal static bool Unconnected(ReadingState state) => state is ReadingState.Missing or ReadingState.SignIn or ReadingState.Old or ReadingState.Stranger;

    private void Note(EventError? error, string operation) =>
        journal.Add(new JournalEvent(Guid.NewGuid().ToString(), error == null ? "succeeded" : "failed", operation, error));

    /// <summary>One failed action should not take the widget away. A stream of failures means it is of no use any more.</summary>
    private void Failed(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Note(Crash.Describe(e.Exception), "window");
        faults.Enqueue(DateTime.UtcNow);
        while (DateTime.UtcNow - faults.Peek() > TimeSpan.FromSeconds(30)) faults.Dequeue();
        if (faults.Count >= 10 || e.Exception is OutOfMemoryException or TypeLoadException)
        {
            tray.Dispose();
            return;
        }
        e.Handled = true;
    }
}
