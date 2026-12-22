using LimitsMeter.Core;
using LimitsMeter.Core.Pasta;

namespace LimitsMeter.App.Pasta;

/// <summary>Everything written on a card and the levels in its vessels.</summary>
internal sealed record Card(Service Service, string Name, string Color, Portion Data, double? Week, double? Short, string Note, NoteKind Kind)
{
    public const double Width = 480, Height = 300, Header = 50, Table = 292, Footer = 32;
    /// <summary>The card with a bowl on each side of the eater. Lift: a line more above the numbers, for the names of the groups.</summary>
    public const double Wide = Width + Table, Lift = 32, Tall = Height + Lift;

    public static Card For(Service service, string name, string color, Portion data, Director director, CardText text)
    {
        var state = Rules.StateOf(data);
        var (note, kind) = state switch
        {
            State.NoData => (text.Note.Length > 0 ? text.Note : "Ожидание данных", text.Kind),
            State.WeekOver => (data.WeekLeft == null ? "Неделя исчерпана" : $"Неделя исчерпана до {text.WeeklyReset}", NoteKind.Alarm),
            State.ShortOver => (data.ShortLeft == null ? "Соус кончился" : $"Соус через {Rules.Wait(data.ShortLeft)}", NoteKind.Alarm),
            _ when text.Note.Length > 0 => (text.Note, text.Kind), // The forecast is the same as in the other views.
            _ => Excess(),
        };
        return new(service, name, color, data, director.Week, director.Short, note, kind);

        (string, NoteKind) Excess()
        {
            var week = Rules.BalanceOf(data.Week, Rules.Even(data.WeekLeft, Rules.WeekMinutes));
            var hours = Rules.BalanceOf(data.Short, Rules.Even(data.ShortLeft, Rules.ShortMinutes));
            var worst = new[] { ("Неделя", week), ("5 часов", hours) }.Where(item => item.Item2 is { Fits: false }).OrderBy(item => item.Item2!.Value.Difference).FirstOrDefault();
            return worst.Item2 is { } lack ? ($"{worst.Item1}: {(lack with { Rests = data.Pace is not >= .005 }).Text}", NoteKind.Caution)
                : week == null && hours == null ? ("", NoteKind.None) : ("Расход в пределах графика", NoteKind.None);
        }
    }
}
