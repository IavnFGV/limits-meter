using System.IO;
using System.Text.Json;
using System.Windows.Media;
using LimitsMeter.Core;
using Microsoft.Win32;

namespace LimitsMeter.App;

/// <summary>Where the widget stood, in pixels of the screen.</summary>
public sealed record Place(int Left, int Top);

/// <summary>Everything the user can choose. Lives outside the folder of the program, so updates do not touch it.</summary>
public sealed record Settings
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private const int PlacesKept = 10;

    public string CodexName { get; init; } = "Codex";
    public string ClaudeName { get; init; } = "Claude";
    public string CodexColor { get; init; } = "#45BCAF";
    public string ClaudeColor { get; init; } = "#D78763";
    /// <summary>A service that is off is neither shown nor asked. At least one is always on.</summary>
    public bool CodexShown { get; init; } = true;
    public bool ClaudeShown { get; init; } = true;
    /// <summary>Percent of the natural size, 290 x 398 pixels.</summary>
    public int Size { get; init; } = 100;
    /// <summary>The way to connect Codex and Claude has been shown by itself once.</summary>
    public bool Introduced { get; init; }
    public bool Topmost { get; init; }
    public bool Paused { get; init; }
    public bool SimpleView { get; init; }
    public bool WidgetVisible { get; init; } = true;
    public bool PaperHistory { get; init; }
    /// <summary>Letter used with Ctrl+Alt; an empty string disables the shortcut.</summary>
    public string PeekKey { get; init; } = "L";
    public bool Notifications { get; init; } = true;
    /// <summary>How much of the week one full 5-hour quota takes, in percent. A first guess, until the history can tell.</summary>
    public int BoilerShare { get; init; } = 20;
    /// <summary>The place for every set of monitors that was ever connected.</summary>
    public Dictionary<string, Place> Places { get; init; } = [];

    /// <summary>Top to bottom.</summary>
    public Service[] Shown() => [.. LimitModel.Services.Where(service => service == Service.Codex ? CodexShown : ClaudeShown)];

    public Settings With(string monitors, Place place)
    {
        var places = Places.Where(item => item.Key != monitors).TakeLast(PlacesKept - 1).ToDictionary(item => item.Key, item => item.Value);
        places[monitors] = place;
        return this with { Places = places };
    }

    /// <summary>A file edited by hand must not spoil the window.</summary>
    private Settings Checked() => this with
    {
        CodexName = Name(CodexName, "Codex"), ClaudeName = Name(ClaudeName, "Claude"),
        CodexColor = ColorOf(CodexColor) == null ? new Settings().CodexColor : CodexColor,
        ClaudeColor = ColorOf(ClaudeColor) == null ? new Settings().ClaudeColor : ClaudeColor,
        Size = Math.Clamp(Size, 50, 400), BoilerShare = Math.Clamp(BoilerShare, 0, 100), Places = Places ?? [],
        CodexShown = CodexShown || !ClaudeShown,
        PeekKey = PeekKey is "" or [>= 'A' and <= 'Z'] ? PeekKey : "L",
    };

    private static string Name(string? name, string usual) => string.IsNullOrWhiteSpace(name) ? usual : name.Trim();

    public static Color? ColorOf(string? text)
    {
        if (text?.TrimStart('#') is not { Length: 6 } digits || !int.TryParse(digits, System.Globalization.NumberStyles.HexNumber, null, out var value)) return null;
        return Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    public static Settings Load(string path)
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path))?.Checked() ?? new(); }
        catch (JsonException)
        {
            try { File.Move(path, path + ".broken", overwrite: true); } // Somebody may want to repair it.
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(); }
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
