namespace LimitsMeter.Core.Pasta;

public enum State { NoData, WeekOver, ShortOver, Stale, Idle, LowWeek, LowShort, Eats }
public enum Happening { RefillShort, RefillWeek, Unmask }
public enum Pose { Eats, Bars, Gone, Waits, Frozen, Idle, Cheers, Unmasks }
public enum Tool { Fork, Hands, Foot, Ladle, Chopsticks, Wrench, Pitchfork, Plunger, Racket, Rake, Bottle, CandyCane, Broom }
public enum Camera { Wide, Middle, Face, Mouth, Tilted, Mirrored }
public enum Costume { None, Santa, Halloween, Chef, Space, Birthday }
/// <summary>Mistakes of an early video model. Mouth: it runs away to the eye right before the bite.</summary>
public enum Glitch { Mouth, Finger, Eyes, Through, Melt, Slices }

/// <summary>One shot is one whole bite: he takes some food on the left and eats it on the right.</summary>
public sealed record Shot(Tool Tool, Camera Camera);
/// <param name="From">Percent of the 5-hour quota per minute this tempo begins with.</param>
/// <param name="Seconds">Length of one shot.</param>
public sealed record Tempo(double From, double Seconds, int Glitches);
/// <param name="Days">Month and day, both included; null when it is only chosen by hand.</param>
public sealed record CostumeInfo(Costume Id, string Name, ((int Month, int Day) First, (int Month, int Day) Last)? Days = null, Tool? Tool = null);
public sealed record EaterInfo(string Id, string Name);

/// <summary>What follows what in the scene. The only place to change the order; the drawing knows nothing about it.</summary>
public static class Script
{
    /// <summary>Slow and calm; about an even use (0.33% per minute); the quota will not last until its reset.</summary>
    public static readonly Tempo[] Tempos = [new(0, 2.8, 0), new(.25, 1.7, 1), new(.7, 1, 2)];

    /// <summary>Each phrase begins with something normal and gets worse. Phrases go round in this order.</summary>
    public static readonly Shot[][] Eats =
    [
        // A decent person: the fork, the fork a little beside, no fork at all, and then the wrong limb.
        [new(Tool.Fork, Camera.Wide), new(Tool.Fork, Camera.Mouth), new(Tool.Hands, Camera.Middle), new(Tool.Foot, Camera.Middle)],
        // The same movement, but the tool grows until it does not fit into the picture. Back to the fork, in the wrong hand.
        [new(Tool.Chopsticks, Camera.Face), new(Tool.Ladle, Camera.Middle), new(Tool.Pitchfork, Camera.Wide), new(Tool.Fork, Camera.Mirrored)],
        // Sport: large simple shapes, clear even within a second.
        [new(Tool.Racket, Camera.Tilted), new(Tool.Plunger, Camera.Face), new(Tool.Hands, Camera.Mouth)],
    ];
    /// <summary>It is the pasta that runs out: hunts for the last strand, rakes up the rest, drinks the sauce alone.</summary>
    public static readonly Shot[][] LowWeek = [[new(Tool.Chopsticks, Camera.Middle), new(Tool.Rake, Camera.Middle), new(Tool.Ladle, Camera.Face)]];
    /// <summary>It is the sauce that runs out: the bottle names the reason, then he saves, then chews it almost dry.</summary>
    public static readonly Shot[][] LowShort = [[new(Tool.Bottle, Camera.Middle), new(Tool.Plunger, Camera.Middle), new(Tool.Fork, Camera.Face)]];
    /// <summary>Played once when the sauce is over: an empty bottle, a wrench against dry pasta, no use. Then he waits.</summary>
    public static readonly Shot[][] Dry = [[new(Tool.Bottle, Camera.Middle), new(Tool.Wrench, Camera.Face), new(Tool.Fork, Camera.Middle)]];

    /// <summary>The first that fits the day wins.</summary>
    public static readonly CostumeInfo[] Costumes =
    [
        new(Costume.Santa, "Санта", ((12, 20), (1, 7)), Tool.CandyCane),
        new(Costume.Chef, "День пасты", ((10, 25), (10, 25))),
        new(Costume.Halloween, "Хеллоуин", ((10, 26), (11, 1)), Tool.Broom),
        new(Costume.Space, "День космонавтики", ((4, 12), (4, 12))),
        new(Costume.Birthday, "День рождения"),
        new(Costume.None, "Обычный"),
    ];

    /// <summary>All of them are made up. The first three are the usual ones of Claude, Codex and Antigravity.</summary>
    public static readonly EaterInfo[] Eaters =
    [
        new("shaggy", "Лохматик"), new("monitor", "Монитор"), new("bat", "Летучая мышь"), new("cat", "Кот"), new("frog", "Лягушка"),
        new("panda", "Панда"), new("pig", "Хрюша"), new("chicken", "Курица"), new("alien", "Пришелец"), new("robot", "Ведробот"),
        new("skull", "Скелет"), new("pumpkin", "Тыква"), new("cactus", "Кактус"), new("octopus", "Осьминог"), new("granny", "Бабуля"),
    ];
}
