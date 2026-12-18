using System.Text.Json;

// Stands in for codex and claude in the tests.
var mode = Environment.GetEnvironmentVariable("FAKE_MODE");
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
                    _ => """ "result":{"account":{"type":"chatgpt","email":"codex@example.com","planType":"plus"},"requiresOpenaiAuth":true}""",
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
if (args[0] == "auth")
{
    Console.WriteLine(mode switch
    {
        "login" => """{"loggedIn":false}""",
        "unknown-account" => """{"loggedIn":true,"authMethod":"api_key"}""",
        "bad-account" => "not json",
        _ => """{"loggedIn":true,"authMethod":"claude.ai","email":"claude@example.com"}""",
    });
    return 0;
}
File.AppendAllText(Environment.GetEnvironmentVariable("FAKE_CALLS")!, string.Join(' ', args) + "\n");
Console.WriteLine(mode switch
{
    "login" => """{"is_error":true,"num_turns":0,"total_cost_usd":0,"result":"Not logged in"}""",
    "spends" => """{"num_turns":1,"total_cost_usd":0.1,"result":"What is usage?"}""",
    _ => """{"num_turns":0,"total_cost_usd":0,"result":"Current session: 10% used\nCurrent week (all models): 20% used"}""",
});
return 0;
