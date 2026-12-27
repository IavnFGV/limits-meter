using System.IO;
using System.Text.Json;
using System.Windows.Media;
using LimitsMeter.Core;
using LimitsMeter.Core.Pasta;
using Microsoft.Win32;

namespace LimitsMeter.App;

/// <summary>How one service looks on the desktop.</summary>
public enum Scene { Engine, Pasta }

/// <summary>What is chosen for one service.</summary>
/// <param name="Eater">Who eats in the pasta scene; empty is the usual one of the service.</param>
public sealed record Look(string Name, string Color, bool Shown, Scene Scene, string Eater);

/// <summary>Whether the file with the settings could be used. In all other cases they are the usual ones.</summary>
public enum SettingsFile { Read, None, Broken, Locked }

/// <summary>Where the widget stood, in pixels of the screen.</summary>
public sealed record Place(int Left, int Top);

/// <summary>Everything the user can choose. Lives outside the folder of the program, so updates do not touch it.</summary>
public sealed record Settings
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private const int PlacesKept = 10;

    public string CodexName { get; init; } = "Codex";
    public string ClaudeName { get; init; } = "Claude";
    public string AntigravityName { get; init; } = "Antigravity";
    public string CodexColor { get; init; } = "#45BCAF";
    public string ClaudeColor { get; init; } = "#D78763";
    public string AntigravityColor { get; init; } = "#7F9BE8";
    /// <summary>A service that is off is neither shown nor asked. At least one is always on.</summary>
    public bool CodexShown { get; init; } = true;
    public bool ClaudeShown { get; init; } = true;
    /// <summary>Off at first: an update must not add to the widget by itself.</summary>
    public bool AntigravityShown { get; init; }
    public Scene CodexScene { get; init; }
    public Scene ClaudeScene { get; init; }
    public Scene AntigravityScene { get; init; }
    public string CodexEater { get; init; } = "";
    public string ClaudeEater { get; init; } = "";
    public string AntigravityEater { get; init; } = "";
    /// <summary>What the eaters wear; null is by the calendar.</summary>
    public Costume? Costume { get; init; }
    /// <summary>Percent of the natural size, 290 x 480 pixels.</summary>
    public int Size { get; init; } = 100;
    /// <summary>Percent of the usual letters in the lines under every card. They grow together with the widget too.</summary>
    public int PanelSize { get; init; } = 100;
    /// <summary>The way to connect the services has been shown by itself once.</summary>
    public bool Introduced { get; init; }
    /// <summary>The pasta has been put on every card by itself once. After that the choice of the user stays.</summary>
    public bool PastaOffered { get; init; }
    public bool Topmost { get; init; }
    public bool Paused { get; init; }
    public bool SimpleView { get; init; }
    public bool WidgetVisible { get; init; } = true;
    public bool PaperHistory { get; init; }
    /// <summary>Letter used with Ctrl+Alt; an empty string disables the shortcut.</summary>
    public string PeekKey { get; init; } = "L";
    public bool Notifications { get; init; } = true;
    /// <summary>Off: the widget starts nothing and uses no network for the limits until the person asks.</summary>
    public bool Watch { get; init; } = true;
    /// <summary>How much of the week one full 5-hour quota takes, in percent. A first guess, until the history can tell.</summary>
    public int BoilerShare { get; init; } = 20;
    /// <summary>Sign-ins besides the usual ones, and what is chosen for the usual ones. Without a record everything is as before.</summary>
    public List<Account> Accounts { get; init; } = [];
    /// <summary>More folders with sign-ins of Claude (CLAUDE_CONFIG_DIR), for the costs of every account. Only by hand: README tells when.</summary>
    public List<string> ClaudeFolders { get; init; } = [];
    /// <summary>The place for every set of monitors that was ever connected.</summary>
    public Dictionary<string, Place> Places { get; init; } = [];

    /// <summary>Top to bottom.</summary>
    public Service[] Shown() => [.. LimitModel.Services.Where(service => Of(service).Shown)];

    public Look Of(Service service) => service switch
    {
        Service.Codex => new(CodexName, CodexColor, CodexShown, CodexScene, CodexEater),
        Service.Claude => new(ClaudeName, ClaudeColor, ClaudeShown, ClaudeScene, ClaudeEater),
        _ => new(AntigravityName, AntigravityColor, AntigravityShown, AntigravityScene, AntigravityEater),
    };

    /// <summary>The main one is always there and is the first.</summary>
    public Account[] AccountsOf(Service service)
    {
        var known = Accounts.Where(account => account.Service == service).ToArray();
        var main = known.FirstOrDefault(account => account.Main) ?? new Account(service);
        var others = known.Where(account => !account.Main).ToArray();
        return [main with { OnCard = !others.Any(account => account.OnCard) }, .. others];
    }

    public Account[] AllAccounts() => [.. LimitModel.Services.SelectMany(AccountsOf)];

    public Account CardOf(Service service) => AccountsOf(service).First(account => account.OnCard);

    /// <summary>What the card is called. While there is one account, nobody has to be told which.</summary>
    public string TitleOf(Service service) =>
        AccountsOf(service) is { Length: > 1 } several && several.First(account => account.OnCard).Name is { Length: > 0 } name ? $"{Of(service).Name} · {name}" : Of(service).Name;

    /// <summary>A row of the quick view has a sign and a color of the service already.</summary>
    public string RowOf(Account account) => AccountsOf(account.Service).Length > 1 && account.Name != "" ? account.Name : Of(account.Service).Name;

    /// <summary>Adds it or takes the place of the old record. One that comes to the card takes the other one away from it.</summary>
    public Settings With(Account account) => this with
    {
        Accounts = [.. AllAccounts().Select(item => item.Service != account.Service ? item : item.Id == account.Id ? account : item with { OnCard = item.OnCard && !account.OnCard }),
            .. AllAccounts().Any(item => (item.Service, item.Id) == (account.Service, account.Id)) ? Array.Empty<Account>() : [account]],
    };

    public Settings Without(Account account) => this with { Accounts = [.. Accounts.Where(item => (item.Service, item.Id) != (account.Service, account.Id))] };

    /// <summary>Remembers whom every name belongs to, from the first answer after it was given. Null when there is nothing new.</summary>
    public Settings? Learn(Func<Account, Reading?> now)
    {
        var result = this;
        foreach (var account in AllAccounts())
            if (account is { Name: not "", Email: null } && now(account) is { State: ReadingState.Ok, Account: { } email }) result = result.With(account with { Email = email });
        return result == this ? null : result;
    }

    public string EaterOf(Service service) => Core.Pasta.Rules.EaterOf(Of(service).Eater, service);


    public Settings With(Service service, Look look) => service switch
    {
        Service.Codex => this with { CodexName = look.Name, CodexColor = look.Color, CodexShown = look.Shown, CodexScene = look.Scene, CodexEater = look.Eater },
        Service.Claude => this with { ClaudeName = look.Name, ClaudeColor = look.Color, ClaudeShown = look.Shown, ClaudeScene = look.Scene, ClaudeEater = look.Eater },
        _ => this with { AntigravityName = look.Name, AntigravityColor = look.Color, AntigravityShown = look.Shown, AntigravityScene = look.Scene, AntigravityEater = look.Eater },
    };

    /// <summary>The new view, one time. Null when it has been so already or when the simple view is pinned: there it would not be seen.</summary>
    public Settings? OfferPasta() => PastaOffered || SimpleView || !WidgetVisible ? null
        : this with { PastaOffered = true, CodexScene = Scene.Pasta, ClaudeScene = Scene.Pasta, AntigravityScene = Scene.Pasta };

    public Settings With(string monitors, Place place)
    {
        var places = Places.Where(item => item.Key != monitors).TakeLast(PlacesKept - 1).ToDictionary(item => item.Key, item => item.Value);
        places[monitors] = place;
        return this with { Places = places };
    }

    /// <summary>A file edited by hand must not spoil the window.</summary>
    private Settings Checked()
    {
        var (result, usual) = (this, new Settings());
        foreach (var service in LimitModel.Services)
        {
            var (look, first) = (Of(service), usual.Of(service));
            result = result.With(service, look with
            {
                Name = Name(look.Name, first.Name), Color = ColorOf(look.Color) == null ? first.Color : look.Color,
                Scene = Enum.IsDefined(look.Scene) ? look.Scene : Scene.Engine, Eater = look.Eater ?? "",
            });
        }
        return result.CheckedRest();
    }

    private Settings CheckedRest() => this with
    {
        Costume = Costume is { } costume && Enum.IsDefined(costume) ? costume : null,
        Size = Math.Clamp(Size, 50, 400), PanelSize = Math.Clamp(PanelSize, 50, 200), BoilerShare = Math.Clamp(BoilerShare, 0, 100), Places = Places ?? [],
        Accounts = CheckedAccounts(), ClaudeFolders = [.. (ClaudeFolders ?? []).Where(folder => !string.IsNullOrWhiteSpace(folder))],
        CodexShown = CodexShown || !(ClaudeShown || AntigravityShown),
        PeekKey = PeekKey is "" or [>= 'A' and <= 'Z'] ? PeekKey : "L",
    };

    private List<Account> CheckedAccounts()
    {
        var result = new List<Account>();
        foreach (var account in Accounts ?? [])
        {
            if (account == null || !Enum.IsDefined(account.Service) || !Account.ValidId(account.Id)
                || result.Any(item => (item.Service, item.Id) == (account.Service, account.Id))) continue;
            result.Add(account with
            {
                Name = Name(account.Name, account.Main ? "" : "Аккаунт"), Recharge = Enum.IsDefined(account.Recharge) ? account.Recharge : Recharge.Spent,
                OnCard = account.OnCard && !account.Main && !result.Any(item => item.Service == account.Service && item.OnCard), // The main one needs no mark.
            });
        }
        return result;
    }

    private static string Name(string? name, string usual) => string.IsNullOrWhiteSpace(name) ? usual : name.Trim();

    public static Color? ColorOf(string? text)
    {
        if (text?.TrimStart('#') is not { Length: 6 } digits || !int.TryParse(digits, System.Globalization.NumberStyles.HexNumber, null, out var value)) return null;
        return Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    public static Settings Load(string path) => Load(path, out _);

    public static Settings Load(string path, out SettingsFile file)
    {
        file = SettingsFile.Read;
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json)?.Checked() ?? new(); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            file = SettingsFile.None;
            return new();
        }
        catch (JsonException)
        {
            file = SettingsFile.Broken;
            try { File.Move(path, path + ".broken", overwrite: true); } // Somebody may want to repair it.
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            file = SettingsFile.Locked;
            return new();
        }
    }

    /// <summary>The old file stays whole until the new one is ready. False when nothing has been saved.</summary>
    public bool Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(Checked(), Json));
            File.Move(path + ".new", path, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }
}

/// <summary>The list of programs that Windows starts for this user. The installer writes the same value.</summary>
internal static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Value = "LimitsMeter";
    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool On
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return string.Equals(key?.GetValue(Value) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (value) key.SetValue(Value, Command);
            else key.DeleteValue(Value, throwOnMissingValue: false);
        }
    }
}
