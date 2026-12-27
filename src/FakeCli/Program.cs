using System.Text.Json;

// Stands in for codex, claude and agy in the tests and in scripts/bench.ps1.
if (args is ["widget", var program, var folder])
{
    // Stands in for the widget itself, to be killed while it waits for a program.
    _ = new LimitsMeter.Core.Cli(folder).Start(program, LimitsMeter.Core.Usage.ClaudeArguments);
    Thread.Sleep(Timeout.Infinite);
}
if (args is ["--log-file", _, ..])
{
    // The real one takes this flag only before the command.
    if (Environment.GetEnvironmentVariable("FAKE_MODE") == "no-log-flag")
    {
        Console.Error.WriteLine("Error: unknown flag: --log-file");
        return 1;
    }
    args = args[2..];
}
var service = Environment.GetEnvironmentVariable("FAKE_NAME") ?? args switch
{
    ["app-server", ..] => "codex",
    ["usage", ..] or ["login", "--status"] => "agy",
    _ => "claude",
};
var mode = Of("FAKE_MODE");
if (Environment.GetEnvironmentVariable("FAKE_STARTS") is { Length: > 0 } starts) File.WriteAllText(Path.Combine(starts, $"{DateTime.UtcNow.Ticks} {service} {Environment.ProcessId} {args.FirstOrDefault()} {Environment.GetEnvironmentVariable("DISABLE_TELEMETRY")}"), "");
if (args is ["--version"])
{
    Console.WriteLine($"{service} 1.2.3 (fake)");
    return 0;
}
if (int.TryParse(Of("FAKE_DELAY"), out var delay)) Thread.Sleep(delay);
if (mode == "hang") Thread.Sleep(Timeout.Infinite); // Whoever asked has to give up.
if (mode == "error")
{
    Console.Error.WriteLine("Error: no answer");
    return 1;
}
// One service may behave in its own way: FAKE_MODE_CLAUDE is stronger than FAKE_MODE.
string? Of(string name) => Environment.GetEnvironmentVariable($"{name}_{service.ToUpperInvariant()}") ?? Environment.GetEnvironmentVariable(name);
// Another account has a folder of its own, and its name is the name of the folder.
var own = Environment.GetEnvironmentVariable("CODEX_HOME") ?? Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR")
    ?? (Environment.GetEnvironmentVariable("AGY_CLI_FORCE_FILE_TOKEN_STORAGE") == "true" ? Environment.GetEnvironmentVariable("USERPROFILE") : null);
var name = own == null ? null : Path.GetFileName(own);
if (args is ["login", "--status"])
{
    Console.WriteLine($"Signed in as {name ?? "antigravity"}@example.com (Google OAuth).");
    return 0;
}
if (args[0] == "login") return 0; // The window for the sign-in closes at once.
if (args[0] == "app-server")
{
    string? deferredAccount = null;
    while (Console.ReadLine() is { } line)
    {
        using var request = JsonDocument.Parse(line);
        var root = request.RootElement;
        if (!root.TryGetProperty("id", out var number)) continue;
        var id = number.GetInt32();
        var method = root.GetProperty("method").GetString();
        Console.WriteLine("""{"method":"note"}""");
        var body = method switch
        {
            "initialize" => """ "result":{}""",
            "account/read" when root.GetProperty("params").GetProperty("refreshToken").ValueKind == JsonValueKind.False =>
                mode switch
                {
                    "login" => """ "result":{"account":null,"requiresOpenaiAuth":true}""",
                    "unknown-account" => """ "result":{"account":{"type":"apiKey"},"requiresOpenaiAuth":true}""",
                    "bad-account" => """ "result":[]""",
                    _ => """ "result":{"account":{"type":"chatgpt","email":"NAME@example.com","planType":"plus"},"requiresOpenaiAuth":true}""".Replace("NAME", name ?? "codex"),
                },
            "account/rateLimits/read" => mode == "login" ? """ "error":{"code":-32600,"message":"codex account authentication required"}"""
                : """ "result":{"rateLimits":{"primary":{"usedPercent":100,"windowDurationMins":300,"resetsAt":1797534079},"secondary":{"usedPercent":45,"windowDurationMins":10080,"resetsAt":1798059660}}}""",
            _ => """ "error":{"code":-32601,"message":"Method not found"}""",
        };
        var reply = $"{{\"id\":{id},{body}}}";
        if (method == "account/read" && mode == "no-account-reply") continue;
        if (method == "account/read" && mode == "limits-first") deferredAccount = reply;
        else Console.WriteLine(reply);
        if (method == "account/rateLimits/read" && deferredAccount != null)
        {
            Console.WriteLine(deferredAccount);
            deferredAccount = null;
        }
    }
    return 0;
}
if (args[0] == "usage")
{
    if (mode == "login")
    {
        Console.Error.WriteLine("Error: Please sign in to view account usage. Launch the CLI without arguments to sign in.");
        return 1;
    }
    if (mode == "old")
    {
        Console.Error.WriteLine("Error: unknown flag: --output-format");
        return 1;
    }
    Console.WriteLine("""
        {"status":"SUCCESS","num_turns":TURNS,"command":{"name":"usage","data":{"groups":[
        {"name":"Gemini Models","buckets":[{"id":"gemini-weekly","window":"weekly","remaining_fraction":0.1579,"reset_time":"2026-12-25T19:13:14Z"},{"id":"gemini-5h","window":"5h","remaining_fraction":1}]},
        {"name":"Claude and GPT models","buckets":[{"id":"3p-weekly","window":"weekly","remaining_fraction":0.5,"reset_time":"2026-12-26T19:42:43Z"}]}]}}}
        """.Replace("TURNS", mode == "spends" ? "1" : "0"));
    return 0;
}
if (args[0] == "auth")
{
    Console.WriteLine(mode switch
    {
        "login" => """{"loggedIn":false}""",
        "unknown-account" => """{"loggedIn":true,"authMethod":"api_key"}""",
        "bad-account" => "not json",
        _ => """{"loggedIn":true,"authMethod":"claude.ai","email":"NAME@example.com"}""".Replace("NAME", name ?? "claude"),
    });
    return 0;
}
var calls = Environment.GetEnvironmentVariable("FAKE_CALLS") is { Length: > 0 } file ? file : null;
if (calls != null) File.AppendAllText(calls, string.Join(' ', args) + "\n");
if (args.Contains("--input-format"))
{
    if (mode == "closes") return 1;
    Console.WriteLine("""{"type":"system","subtype":"ui_invalidate"}""");
    while (Console.ReadLine() is { } line)
    {
        if (calls != null) File.AppendAllText(calls, line + "\n");
        if (mode == "mute") continue;
        using var message = JsonDocument.Parse(line);
        var id = message.RootElement.GetProperty("request_id").GetString();
        var asked = message.RootElement.GetProperty("request").GetProperty("subtype").GetString();
        if (mode == "spends") Console.WriteLine("""{"type":"result","num_turns":1,"total_cost_usd":0.1,"result":"What is usage?"}""");
        else if (asked == "initialize") Reply(mode switch
        {
            "login" => """{"account":{"tokenSource":"none"}}""",
            "unknown-account" => """{"account":{"tokenSource":"api_key"}}""",
            "bad-account" => """{"account":"not an object"}""",
            _ => """{"commands":[],"account":{"email":"NAME@example.com"}}""".Replace("NAME", name ?? "claude"),
        });
        else if (asked != "get_usage" || mode == "no-question")
            Console.WriteLine("""{"type":"control_response","response":{"subtype":"error","request_id":"ID","error":"Unsupported control request subtype"}}""".Replace("ID", id));
        else if (mode is "login" or "no-limits") Reply("""{"session":{"total_cost_usd":0},"rate_limits_available":false,"rate_limits":null,"behaviors":null}""");
        else Reply("""{"session":{"total_cost_usd":0},"rate_limits_available":true,"rate_limits":{"five_hour":{"utilization":10,"resets_at":null,"utilization_precise":9.3},"seven_day":{"utilization":20,"resets_at":null,"utilization_precise":19.4},"seven_day_opus":null},"behaviors":BEHAVIORS}"""
            .Replace("BEHAVIORS", mode == "heavy" ? "{}" : "null"));

        void Reply(string body) =>
            Console.WriteLine("""{"type":"control_response","response":{"subtype":"success","request_id":"ID","response":BODY}}""".Replace("ID", id).Replace("BODY", body));
    }
    return 0;
}
Console.WriteLine(mode switch
{
    "login" => """{"is_error":true,"num_turns":0,"total_cost_usd":0,"result":"Not logged in"}""",
    "spends" => """{"num_turns":1,"total_cost_usd":0.1,"result":"What is usage?"}""",
    _ => """{"num_turns":0,"total_cost_usd":0,"result":"Current session: 10% used\nCurrent week (all models): 20% used"}""",
});
return 0;
