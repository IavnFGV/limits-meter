using LimitsMeter.App;

namespace LimitsMeter.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("limits-settings-").FullName;
    private string File => Path.Combine(folder, "settings.json");
    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public void Every_set_of_monitors_has_its_own_place()
    {
        var settings = new Settings { Topmost = true }.With("one", new(10, 20)).With("two", new(-500, 0)).With("one", new(30, 40));
        Assert.True(settings.Save(File));
        var read = Settings.Load(File);
        Assert.True(read.Topmost);
        Assert.Equal((new Place(30, 40), new Place(-500, 0)), (read.Places["one"], read.Places["two"]));
        for (var i = 0; i < 30; i++) read = read.With($"set {i}", new(i, i));
        Assert.Equal(10, read.Places.Count);
    }

    [Fact]
    public void A_spoiled_file_does_not_spoil_the_widget()
    {
        System.IO.File.WriteAllText(File, """{"CodexColor":"red","Size":100000,"ClaudeName":" ","Places":null}""");
        var read = Settings.Load(File);
        Assert.Equal((new Settings().CodexColor, 400, "Claude", 0), (read.CodexColor, read.Size, read.ClaudeName, read.Places.Count));
        System.IO.File.WriteAllText(File, "{ broken");
        Assert.Equal(100, Settings.Load(File).Size);
        Assert.True(System.IO.File.Exists(File + ".broken"));
    }
}
