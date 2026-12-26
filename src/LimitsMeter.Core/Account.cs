namespace LimitsMeter.Core;

/// <summary>When to tell that a quota has come back.</summary>
public enum Recharge { Spent, Always, Off }

/// <summary>One sign-in to a service. The main one is that of the program itself; every other has a folder of its own.</summary>
/// <param name="Id">Empty for the main one, otherwise also the name of the folder.</param>
/// <param name="Name">Given by the user; may be empty only for the main one.</param>
/// <param name="OnCard">This one is shown by the card with the animation: exactly one of each service.</param>
/// <param name="Quick">Has a row in the quick view.</param>
/// <param name="Email">Whom the name was given to; null until the service has told.</param>
public sealed record Account(Service Service, string Id = "", string Name = "", bool OnCard = false, bool Quick = true, Recharge Recharge = Recharge.Spent, string? Email = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Main => Id == "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => Name != "" ? Name : "основной";

    public static Account New(Service service, string name) => new(service, Guid.NewGuid().ToString("N")[..8], name);

    /// <summary>The name promises whose numbers these are. Without a name whoever is signed in is the right one.</summary>
    public bool Stranger(string? email) => Name != "" && Email != null && email != null && !string.Equals(Email, email, StringComparison.OrdinalIgnoreCase);

    /// <summary>Numbers of somebody else are never shown under this name.</summary>
    public Reading Check(Reading answer) => answer.State != ReadingState.Ok || Name == "" || Email == null ? answer
        : answer.Account == null ? new Reading() // Not known whose they are: as if there was no answer.
        : Stranger(answer.Account) ? new Reading(State: ReadingState.Stranger, Observed: answer.Observed, Account: answer.Account) : answer;

    /// <summary>It becomes a part of a path, so nothing else is let through.</summary>
    public static bool ValidId(string? id) => id == "" || id is { Length: 8 } && id.All(char.IsAsciiHexDigitLower);

    /// <summary>Null: the program uses its usual place.</summary>
    public Home? HomeIn(string dataFolder) => Main ? null : new(Service, Path.Combine(dataFolder, "accounts", Id));
}

/// <summary>A folder where a program keeps another sign-in, apart from the usual one.</summary>
public sealed record Home(Service Service, string Folder)
{
    /// <summary>Keys in the environment would win over the sign-in in the folder and show the limits of somebody else.</summary>
    private static readonly string[] Foreign = ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "CLAUDE_CODE_OAUTH_TOKEN", "OPENAI_API_KEY", "CODEX_API_KEY", "CODEX_ACCESS_TOKEN"];

    internal void Apply(IDictionary<string, string?> environment)
    {
        Directory.CreateDirectory(Folder);
        foreach (var name in Foreign) environment.Remove(name);
        switch (Service)
        {
            case Service.Codex: environment["CODEX_HOME"] = Folder; break;
            case Service.Claude: environment["CLAUDE_CONFIG_DIR"] = Folder; break;
            default:
                // It has no setting for the folder, and by default the sign-in goes to the store of Windows, one for all.
                environment["USERPROFILE"] = environment["HOME"] = Folder;
                environment["AGY_CLI_FORCE_FILE_TOKEN_STORAGE"] = "true";
                break;
        }
    }

    /// <summary>Forgets the sign-in. False when a file is still in use.</summary>
    public bool Delete()
    {
        try
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }
}
