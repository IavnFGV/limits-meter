using System.IO.Compression;
using System.Text.Json;
using System.Windows.Threading;
using AppSupport;
using LimitsMeter.Core;

namespace LimitsMeter.Tests;

public sealed class CrashTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("app-crash-").FullName;
    private AppInfo App => new("sample", "owner/sample", "Sample", folder, new BuildVersion(0, 2, 0, 5), null);

    public void Dispose() => Directory.Delete(folder, true);

    private static string Net(string exe, int record = 7) => $"""
        <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='.NET Runtime'/><EventID Qualifiers='0'>1026</EventID><TimeCreated SystemTime='2026-12-26T06:37:33.7173881Z'/><EventRecordID>{record}</EventRecordID><Computer>secret-name</Computer></System><EventData><Data>Application: {exe}
        CoreCLR Version: 8.0.3426.52217
        Description: The process was terminated due to an unhandled exception.
        Exception Info: System.InvalidOperationException: secret text about C:\Users\somebody
           at System.Windows.Threading.Dispatcher.&lt;VerifyAccess&gt;g__ThrowVerifyAccess|7_0()
           at Sample.Card.Write(CardText value) in C:\Users\somebody\Card.cs:line 5
        </Data></EventData></Event>
        """;

    private static string Fault(string exe, string code) => $"""
        <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='Application Error'/><EventID>1000</EventID><TimeCreated SystemTime='2026-12-26T05:00:00Z'/><EventRecordID>5</EventRecordID></System><EventData><Data Name='AppName'>{exe}</Data><Data Name='ModuleName'>skia.dll</Data><Data Name='ExceptionCode'>{code}</Data><Data Name='FaultingOffset'>0c</Data><Data Name='AppPath'>C:\Users\somebody\{exe}</Data></EventData></Event>
        """;

    [Fact]
    public void Windows_tells_kinds_and_places_but_no_texts_and_nothing_about_others()
    {
        var found = Crash.Parse(Net("Sample.exe") + Net("Other.exe") + Fault("Sample.exe", "e0434352") + Fault("Sample.exe", "c0000005") + Fault("Other.exe", "c0000005"), "Sample.exe");
        Assert.Equal([("Windows 0xc0000005", "skia.dll+0c"), ("InvalidOperationException", "Sample.Card.Write")], found.Select(item => (item.Error!.Type!, item.Error.Message!)));
        Assert.Contains("   at Sample.Card.Write(CardText value)\n", found[1].Error!.Traceback);
        Assert.Equal(new DateTimeOffset(2026, 12, 26, 6, 37, 33, TimeSpan.Zero), found[1].TimeUtc, TimeSpan.FromSeconds(1));
        var all = JsonSerializer.Serialize(found);
        Assert.DoesNotContain("secret", all);
        Assert.DoesNotContain("somebody", all);
        Assert.Empty(Crash.Parse("", "Sample.exe"));
    }

    [Fact]
    public void Own_error_keeps_the_cause_and_not_its_text()
    {
        Exception? caught = null;
        try
        {
            try { Fail(); }
            catch (Exception inner) { throw new InvalidOperationException("outer secret", inner); }
        }
        catch (Exception error) { caught = error; }
        var told = Crash.Describe(caught!);
        Assert.Equal(("FormatException", "LimitsMeter.Tests.CrashTests.Fail"), (told.Type, told.Message));
        Assert.Contains("System.InvalidOperationException (0x80131509)", told.Traceback);
        Assert.DoesNotContain("secret", told.Traceback);
        Assert.DoesNotContain(".cs", told.Traceback);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void Fail() => throw new FormatException("secret");

    [Fact]
    public void Report_has_what_windows_knows_and_one_failure_is_told_once()
    {
        var journal = new Journal(App);
        var windows = Crash.Parse(Net("Sample.exe") + Fault("Sample.exe", "c0000005"), "Sample.exe");
        journal.Add(new JournalEvent("own", "failed", Crash.Operation, new EventError("InvalidOperationException", null, null)) { TimeUtc = windows[1].TimeUtc.AddSeconds(-1) });
        var feedback = new Feedback(App, journal, null) { Failures = exe => exe == "Sample.exe" ? windows : [] };
        using var zip = new ZipArchive(new MemoryStream(feedback.Build(true, "Не открывается", null)));
        var lines = new StreamReader(zip.GetEntry("report-hub/events.jsonl")!.Open()).ReadToEnd().Trim().Split('\n');
        Assert.Equal(["own", windows[0].Id], lines.Select(line => JsonDocument.Parse(line).RootElement.GetProperty("id").GetString()));
    }

    [Fact]
    public void Windows_itself_can_be_asked() => Assert.Empty(Crash.FromWindows("no-such-program-at-all.exe"));

    /// <summary>With another account on the card the question is asked while the widget is still being built.</summary>
    [Fact]
    public async Task Answer_to_an_early_question_comes_back_to_the_thread_of_the_window()
    {
        var threads = new TaskCompletionSource<(int Window, int Answer)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sta = new Thread(() =>
        {
            LimitsMeter.App.App.AnswerHere();
            var window = Environment.CurrentManagedThreadId;
            var meter = new Meter(false, () => 1_800_000_000, services => Task.Run(async () => { await Task.Delay(100); return services.ToDictionary(service => service, _ => new Reading(50, null, 40, null)); }),
                () => Task.FromResult(new Dictionary<Service, long>()), null, _ => Task.Run(async () => { await Task.Delay(100); return new Reading(90, null, 80, null); }));
            meter.Use([new(Service.Codex), new(Service.Codex, "00000001", "работа", OnCard: true)]);
            meter.Changed += () =>
            {
                if (!meter.Busy) threads.TrySetResult((window, Environment.CurrentManagedThreadId));
                if (!meter.Busy) Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
            };
            meter.RefreshNow();
            Dispatcher.Run();
        }) { IsBackground = true };
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        var (own, answer) = await threads.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(own, answer);
    }
}
