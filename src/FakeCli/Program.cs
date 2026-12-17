// Stands in for codex and claude in the tests. FAKE_MODE: good, login or spends.
var mode = Environment.GetEnvironmentVariable("FAKE_MODE");
if (args[0] == "app-server")
{
    while (Console.ReadLine() is { } line)
    {
        if (line.StartsWith("{\"id\":1,")) Console.WriteLine("""{"id":1,"result":{}}""");
        if (!line.StartsWith("{\"id\":2,")) continue;
        Console.WriteLine("""{"method":"note"}""");
        Console.WriteLine(mode == "login" ? """{"id":2,"error":{"code":-32600,"message":"codex account authentication required"}}"""
            : """{"id":2,"result":{"rateLimits":{"primary":{"usedPercent":100,"windowDurationMins":300,"resetsAt":1797534079},"secondary":{"usedPercent":45,"windowDurationMins":10080,"resetsAt":1798059660}}}}""");
    }
    return 0;
}
if (args[0] == "auth")
{
    Console.WriteLine(mode == "login" ? """{"loggedIn":false}""" : """{"loggedIn":true}""");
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
