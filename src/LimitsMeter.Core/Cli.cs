using System.Diagnostics;
using System.Text;
using LimitsMeter.Core.Costs;

namespace LimitsMeter.Core;

/// <summary>Finds the programs of the services and talks to them without a window.</summary>
public sealed class Cli(string dataFolder, SignIns? signIns = null)
{
    private readonly SignIns signIns = signIns ?? SignIns.Usual;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Conversation, bool> talks = new();
    private volatile bool leaving;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static string? Find(Service service)
    {
        var name = service == Service.Antigravity ? "agy" : service.ToString().ToLowerInvariant();
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var folder in folders.Where(Path.IsPathFullyQualified))
            foreach (var extension in new[] { ".exe", ".cmd", ".bat" })
                if (File.Exists(Path.Combine(folder, name + extension))) return Path.Combine(folder, name + extension);
        // A program installed a minute ago may not be in our PATH yet.
        var local = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
        string[] usual =
        [
            Path.Combine(local, "Programs", "OpenAI", "Codex", "bin", name + ".exe"),
            Path.Combine(local, "agy", "bin", name + ".exe"),
            Path.Combine(local, "Microsoft", "WinGet", "Links", name + ".exe"),
            Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? "", ".local", "bin", name + ".exe"),
            Path.Combine(Environment.GetEnvironmentVariable("APPDATA") ?? "", "npm", name + ".cmd"),
        ];
        return usual.FirstOrDefault(File.Exists);
    }

    /// <summary>Opens the sign-in of the program itself in a console window and waits until it is closed.</summary>
    public static async Task SignIn(Service service, Home? home = null, CancellationToken stop = default)
    {
        if (Find(service) is not { } path) return;
        var command = service == Service.Claude ? "auth login" : "login";
        // The widget has no console, so this one gets a window of its own.
        var start = new ProcessStartInfo(SystemFile("cmd.exe"), $"/d /s /c \"\"{path}\" {command}\"")
            { UseShellExecute = false, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
        Prepare(start, home, SignIns.Usual);
        using var process = Process.Start(start);
        if (process != null) await Finish(process, stop);
    }

    private static void Prepare(ProcessStartInfo start, Home? home, SignIns signIns)
    {
        if (home != null) home.Apply(start.Environment);
        else if (signIns.ClaudeOwn) start.Environment.Remove("CLAUDE_CONFIG_DIR");
    }

    /// <summary>Runs the official installer of the program without a window. True when the program is there afterwards.</summary>
    public static async Task<bool> Install(Service service, CancellationToken stop)
    {
        var address = service switch
        {
            Service.Claude => "https://claude.ai/install.ps1",
            Service.Codex => "https://chatgpt.com/codex/install.ps1",
            _ => "https://antigravity.google/cli/install.ps1",
        };
        var start = new ProcessStartInfo(SystemFile(@"WindowsPowerShell\v1.0\powershell.exe"))
        {
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command",
            $"$ErrorActionPreference='Stop'; [Net.ServicePointManager]::SecurityProtocol='Tls12'; Invoke-RestMethod {address} | Invoke-Expression" })
            start.ArgumentList.Add(argument);
        start.Environment.Remove("PSModulePath"); // That of PowerShell 7 hides the built-in commands.
        start.Environment["CODEX_NON_INTERACTIVE"] = "1";
        using var process = Process.Start(start) ?? throw new InvalidOperationException("PowerShell did not start");
        process.StandardInput.Close();
        process.BeginOutputReadLine(); // Read and dropped, or a full pipe would stop it.
        process.BeginErrorReadLine();
        await Finish(process, stop);
        return process.ExitCode == 0 && Find(service) != null;
    }

    private static async Task Finish(Process process, CancellationToken stop)
    {
        try { await process.WaitForExitAsync(stop); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } // Only what has been started here.
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            throw;
        }
    }

    public Conversation Start(string path, string arguments, Home? home = null)
    {
        var script = Path.GetExtension(path).ToLowerInvariant() is ".cmd" or ".bat";
        Directory.CreateDirectory(dataFolder);
        var start = new ProcessStartInfo(script ? SystemFile("cmd.exe") : path, script ? $"/d /s /c \"\"{path}\" {arguments}\"" : arguments)
        {
            WorkingDirectory = dataFolder, // No project of the user, so no project settings either.
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = Utf8, StandardOutputEncoding = Utf8, StandardErrorEncoding = Utf8, // No byte order mark: it breaks JSON.
        };
        Prepare(start, home, signIns);
        // More than nine tenths of the traffic of one question to claude is its own statistics. The numbers stay fresh, docs/cost.md.
        (start.Environment["DISABLE_TELEMETRY"], start.Environment["DISABLE_ERROR_REPORTING"]) = ("1", "1");
        if (leaving) throw new InvalidOperationException("The widget leaves");
        var process = Process.Start(start) ?? throw new InvalidOperationException("The program did not start");
        Job.Take(process);
        return new Conversation(process, talks);
    }

    /// <summary>The widget leaves. A program whose input is closed ends by itself; one that does not is stopped.</summary>
    public void Leave()
    {
        leaving = true;
        var left = talks.Keys.ToArray();
        foreach (var talk in left) talk.Close();
        var end = Environment.TickCount64 + 2000;
        foreach (var talk in left) talk.End((int)Math.Max(0, end - Environment.TickCount64));
    }

    /// <summary>Runs to the end and returns everything printed.</summary>
    public async Task<string> Run(string path, string arguments, Home? home, CancellationToken stop) => (await RunBoth(path, arguments, home, stop)).Output;

    /// <summary>The same with the beginning of what was printed as errors.</summary>
    public async Task<(string Output, string Errors)> RunBoth(string path, string arguments, Home? home, CancellationToken stop)
    {
        await using var talk = Start(path, arguments, home);
        talk.Process.StandardInput.Close();
        var output = await talk.Process.StandardOutput.ReadToEndAsync(stop);
        await talk.Process.WaitForExitAsync(stop); // The errors are complete only now.
        return (output, talk.Errors);
    }

    private static string SystemFile(string name) => Path.Combine(Environment.SystemDirectory, name);

    /// <summary>A running program; leaving it ends only the process tree started here.</summary>
    public sealed class Conversation : IAsyncDisposable
    {
        private const int ErrorsKept = 4000;
        private readonly StringBuilder errors = new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<Conversation, bool> all;

        public Process Process { get; }
        public string Errors { get { lock (errors) return errors.ToString(); } }

        internal Conversation(Process process, System.Collections.Concurrent.ConcurrentDictionary<Conversation, bool> all)
        {
            (Process, this.all) = (process, all);
            all[this] = true;
            process.ErrorDataReceived += (_, line) => // Always read to the end, or a full pipe would stop the program.
            {
                lock (errors)
                    if (line.Data != null && errors.Length < ErrorsKept) errors.AppendLine(line.Data);
            };
            process.BeginErrorReadLine();
        }

        public async Task Say(string line)
        {
            await Process.StandardInput.WriteAsync(line + "\n");
            await Process.StandardInput.FlushAsync();
        }

        internal void Close()
        {
            try { Process.StandardInput.Close(); }
            catch (Exception error) when (error is IOException or InvalidOperationException) { } // It has already gone.
        }

        internal void End(int wait)
        {
            try { if (!Process.WaitForExit(wait)) Process.Kill(entireProcessTree: true); }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
        }

        public async ValueTask DisposeAsync()
        {
            Close();
            try
            {
                using var limit = new CancellationTokenSource(2000);
                await Process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                try { Process.Kill(entireProcessTree: true); }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
            }
            all.TryRemove(this, out _);
            Process.Dispose();
        }
    }
}
