namespace LimitsMeter.Core.Costs;

/// <summary>Who was signed in to which folder and since when. One folder may have seen several accounts, one after another.</summary>
internal sealed class Logins
{
    private readonly Dictionary<ulong, List<(long From, string Email)>> folders = [];

    public IEnumerable<(ulong SignIn, long From, string Email)> All => folders.SelectMany(folder => folder.Value.Select(login => (folder.Key, login.From, login.Email)));
    public bool Knows(ulong folder) => folders.ContainsKey(folder);

    /// <summary>False when it is no news.</summary>
    public bool Saw(ulong folder, long at, string email)
    {
        if (!folders.TryGetValue(folder, out var list)) folders[folder] = list = [];
        if (list.Count > 0 && (at < list[^1].From || Same(list[^1].Email, email))) return false;
        list.Add((at, email));
        return true;
    }

    /// <summary>Null before the first known day.</summary>
    public string? On(ulong folder, long at) =>
        folders.TryGetValue(folder, out var list) && list.FindLastIndex(login => login.From <= at) is >= 0 and var index ? list[index].Email : null;

    /// <summary>The same, but a folder that has only ever had one account is taken to have been its own before too.</summary>
    public string? Likely(ulong folder, long at) => On(folder, at)
        ?? (folders.TryGetValue(folder, out var list) && list.All(login => Same(login.Email, list[0].Email)) ? list[0].Email : null);

    public static bool Same(string? one, string? other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
}
