using System.Text.RegularExpressions;

namespace AppSupport;

/// <summary>The log of an installer, made short and without the person: it goes into the journal and from there into a report.</summary>
/// <param name="Broken">Something has failed in it, whatever its exit code says.</param>
internal sealed partial record SetupStory(string Text, bool Broken)
{
    private const int First = 40, Last = 400, Most = 5_000_000;

    /// <param name="root">Where the program is installed: people choose such folders themselves.</param>
    internal static SetupStory? Read(string file, string root)
    {
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length > Most) return null;
            using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return Of(reader.ReadToEnd().Split(Environment.NewLine), root, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.UserName, Environment.MachineName);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static SetupStory Of(IEnumerable<string> log, string root, string home, string person, string computer)
    {
        // Thousands of lines say that a file is in its place.
        var lines = log.Where(line => !Dull().IsMatch(line)).ToList();
        if (lines.Count > First + Last) lines = [.. lines.Take(First), "…", .. lines.TakeLast(Last)];
        var text = string.Join("\n", lines);
        text = Without(text, root, "{app}");
        text = Without(text, home, "{home}");
        text = Home().Replace(text, "$1{user}");
        foreach (var name in new[] { person, computer }.Where(name => name.Length > 1)) text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", "{user}", RegexOptions.IgnoreCase);
        return new(text, Wrong().IsMatch(text));
    }

    private static string Without(string text, string path, string name) => path.Length < 4 ? text : text.Replace(Path.TrimEndingDirectorySeparator(path), name, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"-- File entry --|Dest file(name| exists)|Time stamp of |Version of |Installing the file\.|Successfully installed the file\.|Existing file |Dest file is protected|Same (version|time stamp)|Creating directory: ")]
    private static partial Regex Dull();

    [GeneratedRegex(@"([A-Za-z]:\\Users\\)[^\\\""\r\n]+", RegexOptions.IgnoreCase)]
    private static partial Regex Home();

    [GeneratedRegex(@"Exception message:|Runtime error|Fatal exception|Installation process failed|Got EAbort")]
    private static partial Regex Wrong();
}
