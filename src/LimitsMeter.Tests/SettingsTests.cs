using LimitsMeter.App;
using LimitsMeter.Core;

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
        System.IO.File.WriteAllText(File, """{"CodexColor":"red","Size":100000,"PanelSize":7,"ClaudeName":" ","Places":null}""");
        var read = Settings.Load(File);
        Assert.Equal((new Settings().CodexColor, 400, 50, "Claude", 0), (read.CodexColor, read.Size, read.PanelSize, read.ClaudeName, read.Places.Count));
        System.IO.File.WriteAllText(File, "{ broken");
        Assert.Equal(100, Settings.Load(File).Size);
        Assert.True(System.IO.File.Exists(File + ".broken"));
    }

    [Fact]
    public void View_and_history_preferences_survive_restart()
    {
        var defaults = Settings.Load(File);
        Assert.Equal((false, true, false, "L"), (defaults.SimpleView, defaults.WidgetVisible, defaults.PaperHistory, defaults.PeekKey));
        var chosen = defaults with { SimpleView = true, WidgetVisible = false, PaperHistory = true, PeekKey = "K" };
        Assert.True(chosen.Save(File));
        var restored = Settings.Load(File);
        Assert.Equal((true, false, true, "K"), (restored.SimpleView, restored.WidgetVisible, restored.PaperHistory, restored.PeekKey));
        Assert.True((chosen with { PeekKey = "" }).Save(File));
        Assert.Empty(Settings.Load(File).PeekKey);
    }

    [Fact]
    public void At_least_one_service_stays_on()
    {
        Assert.Equal([Service.Codex, Service.Claude], Settings.Load(File).Shown());
        Assert.True(new Settings { CodexShown = false }.Save(File));
        Assert.Equal([Service.Claude], Settings.Load(File).Shown());
        System.IO.File.WriteAllText(File, """{"CodexShown":false,"ClaudeShown":false}""");
        Assert.Equal([Service.Codex], Settings.Load(File).Shown());
    }

    [Fact]
    public void Every_service_keeps_its_own_view_and_eater()
    {
        System.IO.File.WriteAllText(File, """{"CodexName":"mine","SimpleView":false}"""); // Written before there was a choice.
        var old = Settings.Load(File);
        Assert.Equal((Scene.Engine, "mine", false), (old.CodexScene, old.CodexName, old.AntigravityShown));
        var chosen = old.With(Service.Claude, old.Of(Service.Claude) with { Scene = Scene.Pasta, Eater = "cat" })
            .With(Service.Antigravity, old.Of(Service.Antigravity) with { Shown = true, Name = "Анти" }) with { Costume = Core.Pasta.Costume.Santa };
        Assert.True(chosen.Save(File));
        Assert.Contains("\"Pasta\"", System.IO.File.ReadAllText(File));
        var read = Settings.Load(File);
        Assert.Equal((Scene.Engine, Scene.Pasta, "cat"), (read.CodexScene, read.ClaudeScene, read.ClaudeEater));
        var groups = chosen.WithEater(Service.Antigravity, true, "pig") with { AntigravityGroup = Group.Others };
        Assert.True(groups.Save(File));
        groups = Settings.Load(File);
        Assert.Equal(("pig", "bat", true), (groups.EaterOf(Service.Antigravity, true), groups.EaterOf(Service.Antigravity, false), groups.Pinned));
        Assert.Equal((3, "Анти", Core.Pasta.Costume.Santa), (read.Shown().Length, read.AntigravityName, read.Costume));
    }

    [Fact]
    public void The_pasta_is_put_on_by_itself_only_once()
    {
        System.IO.File.WriteAllText(File, """{"CodexName":"mine","ClaudeEater":"cat"}"""); // Of the build before.
        var offer = Settings.Load(File).OfferPasta()!;
        Assert.Equal((Scene.Pasta, Scene.Pasta, Scene.Pasta, "mine", "cat", false),
            (offer.CodexScene, offer.ClaudeScene, offer.AntigravityScene, offer.CodexName, offer.ClaudeEater, offer.AntigravityShown));
        Assert.True((offer with { CodexScene = Scene.Engine }).Save(File)); // The user goes back.
        Assert.Null(Settings.Load(File).OfferPasta());
        Assert.Equal(Scene.Engine, Settings.Load(File).CodexScene);
        Assert.Null(new Settings { SimpleView = true }.OfferPasta());
        Assert.Null(new Settings { WidgetVisible = false }.OfferPasta());
        Assert.True(LimitModel.Services.All(service => App.App.PastaNews(service).Length < 200)); // Windows cuts a notification at 255, the version stands before it.
    }

    [Theory]
    [InlineData("F12")]
    [InlineData("ю")]
    [InlineData(null)]
    public void Invalid_shortcut_in_settings_uses_default(string? key)
    {
        System.IO.File.WriteAllText(File, System.Text.Json.JsonSerializer.Serialize(new { PeekKey = key }));
        Assert.Equal("L", Settings.Load(File).PeekKey);
    }
}
