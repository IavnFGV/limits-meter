using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using AppSupport;
using LimitsMeter.Core;
using LimitsMeter.Core.Pasta;
using Microsoft.Win32;

namespace LimitsMeter.App;

/// <summary>
/// What a report has to tell so that a failure can be repeated: how the widget was started, what was chosen, whom it asked, where it runs and why it ended.
/// docs/bench.md says how to use it. Every field is named here: a file of the user is never written as it is.
/// </summary>
internal sealed class RunLog(Journal journal, Func<string>? screens = null)
{
    private static readonly string[] Dragged = ["size", "boiler_share"]; // A slider gives a new value with every pixel.
    private readonly Stopwatch watch = Stopwatch.StartNew();
    private readonly Func<string> screens = screens ?? Native.Screens;
    private readonly object gate = new();
    private Dictionary<string, object> state = [];
    private Dictionary<string, object>? waiting;
    private string? reason, seen;
    private bool ready, gone;

    /// <summary>All lines of one start have the same number. Those of the demo are marked.</summary>
    public static Dictionary<string, object> Marks(bool demo)
    {
        var marks = new Dictionary<string, object> { ["run"] = Guid.NewGuid().ToString("N")[..8] };
        if (demo) marks["demo"] = true;
        return marks;
    }

    public void Start(string mode, string by) => Line("start", new() { ["mode"] = mode, ["by"] = by });

    /// <summary>The widget or its icon is there.</summary>
    public void Ready()
    {
        if (ready) return;
        ready = true;
        Line("ready", new() { ["ms"] = watch.ElapsedMilliseconds });
    }

    /// <summary>Why it is going to end. The first reason counts; without any it is the user.</summary>
    public void Leave(string why) => reason ??= why;

    /// <summary>No such line after a start: it has failed, hung or was stopped.</summary>
    public void Exit()
    {
        if (gone) return;
        gone = true;
        Flush();
        Line("exit", new() { ["reason"] = reason ?? "person", ["ms"] = watch.ElapsedMilliseconds });
    }

    /// <param name="file">How the file with the settings was read.</param>
    public void State(Settings settings, SettingsFile file)
    {
        var next = Describe(settings, file);
        lock (gate)
        {
            var changed = next.Where(item => !state.TryGetValue(item.Key, out var old) || !old.Equals(item.Value)).Select(item => item.Key).ToArray();
            if (changed.Length == 0) { waiting = null; return; }
            if (state.Count > 0 && changed.All(Dragged.Contains))
            {
                if (waiting == null) _ = Task.Delay(1500).ContinueWith(_ => Flush(), TaskScheduler.Default);
                waiting = next;
                return;
            }
            (state, waiting) = (next, null);
            Line("state", next);
        }
    }

    private void Flush()
    {
        lock (gate)
        {
            if (waiting == null) return;
            (state, waiting) = (waiting, null);
            Line("state", state);
        }
    }

    /// <summary>What the user has typed is only counted.</summary>
    internal static Dictionary<string, object> Describe(Settings settings, SettingsFile file)
    {
        var accounts = settings.AllAccounts();
        return new()
        {
            ["view"] = (settings.SimpleView ? "simple" : "animated") + (settings.PaperHistory ? ", paper history" : ""), ["visible"] = settings.WidgetVisible, ["paused"] = settings.Paused, ["topmost"] = settings.Topmost,
            ["notifications"] = settings.Notifications, ["watch"] = settings.Watch, ["peek_key"] = settings.PeekKey != "",
            ["size"] = $"{settings.Size}/{settings.PanelSize}", ["boiler_share"] = settings.BoilerShare,
            ["codex"] = Look(Service.Codex), ["claude"] = Look(Service.Claude), ["antigravity"] = Look(Service.Antigravity),
            ["costume"] = settings.Costume?.ToString() ?? "calendar",
            ["accounts"] = Each(service => $"{settings.AccountsOf(service).Length}"), ["account_on_card"] = Each(service => settings.CardOf(service).Main ? "main" : "added"),
            ["account_marks"] = $"quick {accounts.Count(account => account.Quick)}, named {accounts.Count(account => account.Name != "")}, known {accounts.Count(account => account.Email != null)}, silent {accounts.Count(account => account.Recharge == Recharge.Off)}",
            ["claude_folders"] = settings.ClaudeFolders.Count, ["file"] = file.ToString(),
        };

        string Look(Service service)
        {
            var look = settings.Of(service);
            return (look.Scene == Scene.Pasta ? $"pasta {Rules.EaterOf(look.Eater, service)}" : "engine") + (look.Shown ? "" : ", off");
        }

        static string Each(Func<Service, string> tell) => string.Join(", ", LimitModel.Services.Select(service => $"{Name(service)} {tell(service)}"));
    }

    /// <summary>Which programs are there; their versions come a little later, in lines of their own.</summary>
    public void Place(string folder)
    {
        var place = new Dictionary<string, object>
        {
            ["windows"] = Environment.OSVersion.Version.ToString(), ["language"] = CultureInfo.CurrentUICulture.Name, ["screens"] = seen = screens(),
            ["theme"] = Light() ? "light" : "dark", ["contrast"] = SystemParameters.HighContrast, ["animation"] = SystemParameters.ClientAreaAnimation, ["disk"] = Room(folder),
        };
        foreach (var service in LimitModel.Services) place[Name(service)] = Cli.Find(service) is { } path ? Path.GetExtension(path).TrimStart('.').ToLowerInvariant() : "missing";
        Line("place", place);

        static bool Light()
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not 0;
        }

        static string Room(string folder)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace < 1L << 30 ? "low" : "enough"; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return "unknown"; }
        }
    }

    /// <summary>After such a change the widget works in another way: it sleeps, is not seen or stands elsewhere.</summary>
    public void Session(string change) => Line("session", new() { ["change"] = change });

    public void ScreensChanged()
    {
        if (screens() is var now && now == seen) return;
        seen = now;
        Line("session", new() { ["change"] = "screens", ["screens"] = now });
    }

    public void Tell(Call call)
    {
        var fields = new Dictionary<string, object>();
        if (call.Ms is { } ms) fields["ms"] = ms;
        if (call.Result != null) fields["result"] = call.Result;
        if (call.Added) fields["account"] = "added";
        if (call.Ms == null) fields["what"] = call.Name;
        Line(call.Ms == null ? "begin" : call.Name, fields, call.Good ? null : new EventError(call.Error ?? call.Result, null, null));
    }

    private void Line(string operation, Dictionary<string, object> fields, EventError? error = null) =>
        journal.Add(new JournalEvent(Guid.NewGuid().ToString(), error == null ? "succeeded" : "failed", operation, error,
            Attributes: fields.ToDictionary(item => item.Key, item => JsonSerializer.SerializeToElement(item.Value))));

    internal static string Name(Service service) => service.ToString().ToLowerInvariant();

    /// <summary>Windows does not tell who starts a program from its list, so the first minutes after the sign-in are taken for it.</summary>
    public static bool WithWindows()
    {
        if (!Autostart.On) return false;
        var explorers = Process.GetProcessesByName("explorer");
        try { return explorers.Any(item => DateTime.Now - item.StartTime < TimeSpan.FromMinutes(3)); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
        finally { foreach (var item in explorers) item.Dispose(); }
    }
}
