using LimitsMeter.App;
using LimitsMeter.Core;

namespace LimitsMeter.Tests;

public sealed class AccountTests
{
    private long now = 1_800_000_000;
    private readonly Dictionary<string, Reading> answers = [];
    private readonly List<string> asked = [], told = [];
    private static readonly Account Main = new(Service.Codex, Name: "дом"), Work = new(Service.Codex, "00000001", "работа");

    private Meter Create()
    {
        var meter = new Meter(false, () => now,
            services => { asked.Add(string.Join("+", services)); return Task.FromResult(services.ToDictionary(service => service, _ => answers["main"])); },
            () => Task.FromResult(new Dictionary<Service, long> { [Service.Codex] = 0 }), null,
            account => { asked.Add(account.Name); return Task.FromResult(answers[account.Main ? "main" : account.Name]); });
        meter.Alert += told.Add;
        meter.Show([Service.Codex]);
        return meter;
    }

    private void Answer(string who, double weekly, double shorter, string? account = null) =>
        answers[who] = new(weekly, now + 400000, shorter, now + 9000, State: ReadingState.Ok, Account: account ?? who);

    [Fact]
    public void Each_account_keeps_its_numbers_when_another_one_comes_to_the_card()
    {
        Answer("main", 50, 40);
        Answer("работа", 90, 80);
        var meter = Create();
        meter.Use([Main with { OnCard = true }, Work]);
        meter.Tick();
        Assert.Equal(["Codex", "работа"], asked);
        Assert.Equal((50, 90), (meter.Model[Service.Codex].Now.Weekly, meter.LimitsOf(Work)!.Shown.Now.Weekly));
        Assert.True(meter.Model[Service.Codex].Working(now));

        meter.Use([Main, Work with { OnCard = true }]);
        Assert.Equal(["Codex", "работа", "работа"], asked); // At once, and the main one is not asked with it.
        Assert.Equal((90, 50), (meter.Model[Service.Codex].Now.Weekly, meter.LimitsOf(Main)!.Shown.Now.Weekly));
        now += 60;
        meter.Tick();
        Assert.False(meter.Model[Service.Codex].Working(now)); // The files tell only about the usual sign-in.
        Assert.Contains("дом", asked.Skip(3)); // Off the card it is asked in its turn.

        // The one that is removed leaves the card to the main one.
        meter.Use([Main with { OnCard = true }]);
        Assert.Equal(50, meter.Model[Service.Codex].Now.Weekly);
        Assert.Null(meter.LimitsOf(Work));
    }

    [Fact]
    public void Numbers_of_somebody_else_are_not_shown_under_a_name()
    {
        Answer("main", 87, 17, "other@example.com");
        Answer("работа", 90, 80, "WORK@example.com");
        var meter = Create();
        var (named, work) = (Main with { OnCard = true, Email = "ira@example.com" }, Work with { Email = "work@example.com" });
        meter.Use([named, work]);
        meter.Tick();
        var row = meter.Model[Service.Codex].Now;
        Assert.Equal((ReadingState.Stranger, null, null), (row.State, row.Weekly, row.Short));
        Assert.Contains("аккаунт сменился", meter.TextOf(Service.Codex, "Codex").Note);
        Assert.Equal(90, meter.LimitsOf(work)!.Shown.Now.Weekly); // Letters of an e-mail may be of any size.

        meter.Use([named with { Email = "other@example.com" }, work]); // Confirmed: asked at once.
        Assert.Equal(87, meter.Model[Service.Codex].Now.Weekly);

        Answer("работа", 11, 12, "other@example.com");
        now += 3 * 3600;
        meter.Tick();
        Assert.Equal(ReadingState.Stranger, meter.LimitsOf(work)!.Shown.Now.State);
        Assert.Equal(ReadingState.Error, named.Check(new(5, State: ReadingState.Ok)).State); // Nobody knows whose they are.
        Assert.Equal(5, (named with { Name = "" }).Check(new(5, State: ReadingState.Ok, Account: "x")).Weekly);
    }

    [Fact]
    public void A_name_is_remembered_with_its_first_account()
    {
        var settings = new Settings().With(Main);
        Assert.Null(settings.Learn(_ => new(State: ReadingState.SignIn)));
        settings = settings.Learn(account => account.Service == Service.Codex ? new(5, State: ReadingState.Ok, Account: "a@example.com") : null)!;
        Assert.Equal("a@example.com", settings.AccountsOf(Service.Codex)[0].Email);
        Assert.Null(settings.Learn(_ => new(5, State: ReadingState.Ok, Account: "b@example.com")));
    }

    [Fact]
    public async Task An_answer_that_comes_late_does_not_get_to_another_account()
    {
        Answer("main", 50, 40);
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var meter = new Meter(false, () => now, async services => { await hold.Task; return services.ToDictionary(service => service, _ => answers["main"]); },
            () => Task.FromResult(new Dictionary<Service, long>()), null, _ => Task.FromResult(new Reading(90, null, 80, null, State: ReadingState.Ok)));
        meter.Show([Service.Codex]);
        meter.RefreshNow();
        meter.Use([Main, Work with { OnCard = true }]);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        meter.ReadingsChanged += () => { Assert.NotEqual(50, meter.Model[Service.Codex].Now.Weekly); if (meter.Model[Service.Codex].Now.Weekly == 90) done.TrySetResult(); };
        hold.SetResult();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Tells_when_a_quota_is_full_again_as_chosen_for_each_account()
    {
        Answer("main", 50, 60);
        Answer("работа", 50, 0);
        var meter = Create();
        meter.Use([Main with { OnCard = true, Recharge = Recharge.Always }, Work]);
        meter.Tick();
        Assert.Contains("Codex · работа: лимит 5 часов на исходе, осталось 0%", told);
        told.Clear();
        now += 9000 + 20; // Both are asked right after the reset.
        Answer("main", 50, 100);
        Answer("работа", 50, 100);
        meter.Tick();
        Assert.Equal(["Codex · дом: лимит 5 часов перезарядился, доступно 100%", "Codex · работа: лимит 5 часов перезарядился, доступно 100%"], told);

        // By default a quota that was not used up comes back silently, and an account that is off says nothing at all.
        told.Clear();
        meter.Use([Main with { OnCard = true }, Work with { Recharge = Recharge.Off }]);
        Next(60, 5);
        told.Clear();
        Next(100, 100);
        Assert.Empty(told);

        void Next(double main, double work)
        {
            now += 9000 + 20;
            Answer("main", 50, main);
            Answer("работа", 50, work);
            meter.Tick();
        }
    }

    [Fact]
    public void The_same_account_signed_in_twice_tells_once()
    {
        Answer("main", 50, 5, "me");
        Answer("работа", 50, 5, "me");
        var meter = Create();
        meter.Use([Main with { OnCard = true }, Work]);
        meter.Tick();
        now += 9020;
        told.Clear();
        Answer("main", 50, 100, "me");
        Answer("работа", 50, 100, "me");
        meter.Tick();
        Assert.Equal("Codex · дом: лимит 5 часов перезарядился, доступно 100%", Assert.Single(told));
    }

    [Fact]
    public void With_the_week_at_zero_full_five_hours_are_no_news()
    {
        var model = new LimitModel();
        Take(0, 0);
        Take(0, 100);
        Assert.Empty(model[Service.Codex].Recharged);
        Take(100, 100);
        Assert.Equal((true, 0, 100), Assert.Single(model[Service.Codex].Recharged));

        void Take(double weekly, double shorter) => model.Accept(new Dictionary<Service, Reading> { [Service.Codex] = new(weekly, null, shorter, null, State: ReadingState.Ok) }, now += 60);
    }

    [Fact]
    public void Settings_keep_one_account_on_each_card()
    {
        var settings = new Settings();
        Assert.Equal(("Codex", 2), (settings.TitleOf(Service.Codex), SimpleView.Order(settings).Length));
        settings = settings.With(Work).With(Work with { OnCard = true });
        Assert.Equal(("Codex · работа", 3), (settings.TitleOf(Service.Codex), SimpleView.Order(settings).Length));
        Assert.Equal("00000001", Assert.Single(settings.AccountsOf(Service.Codex), account => account.OnCard).Id);
        settings = settings.With(settings.AccountsOf(Service.Codex)[0] with { OnCard = true, Quick = false });
        Assert.Equal(("Codex", 2), (settings.TitleOf(Service.Codex), SimpleView.Order(settings).Length));
        settings = settings.With(Work with { OnCard = true }).Without(Work);
        Assert.True(Assert.Single(settings.AccountsOf(Service.Codex)).OnCard);
    }

    [Fact]
    public void A_file_edited_by_hand_cannot_lead_out_of_the_folder()
    {
        var file = System.IO.Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllText(file, """{"Accounts":[null,{"Service":"Codex","Id":"..\\..","Name":"x"},{"Service":"Codex","Id":"0000000a","Name":" ","OnCard":true},{"Service":"Codex","Id":"0000000b","Name":"b","OnCard":true},{"Service":"Codex","Id":"0000000b","Name":"c"}]}""");
            var accounts = Settings.Load(file).AccountsOf(Service.Codex);
            Assert.Equal(["", "0000000a", "0000000b"], accounts.Select(account => account.Id));
            Assert.Equal(["", "Аккаунт", "b"], accounts.Select(account => account.Name));
            Assert.Equal([false, true, false], accounts.Select(account => account.OnCard));
            Assert.True(Settings.Load(file).Save(file));
            Assert.Equal(accounts, Settings.Load(file).AccountsOf(Service.Codex));
        }
        finally { System.IO.File.Delete(file); }
    }
}
