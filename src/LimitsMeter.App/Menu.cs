using System.Runtime.InteropServices;

namespace LimitsMeter.App;

/// <param name="Text">Null is a line between groups.</param>
/// <param name="Off">Seen but cannot be chosen.</param>
/// <param name="Inside">Opens these to the side instead of acting.</param>
internal sealed record MenuItem(string? Text, Action? Act = null, bool Checked = false, bool Main = false, bool Off = false, IReadOnlyList<MenuItem>? Inside = null);

/// <summary>A menu of Windows itself: keyboard, screen reader and high contrast work in it as everywhere.</summary>
internal static class Menu
{
    private static bool open;

    public static void Show(IntPtr window, int x, int y, IReadOnlyList<MenuItem> items)
    {
        if (open) return;
        const uint check = 0x08, gray = 0x01, popup = 0x10, separator = 0x800, returnCommand = 0x100, rightButton = 0x02;
        var all = new List<MenuItem>(); // The number of a line is its place here, from 1.
        var menu = Fill(items);
        var chosen = 0;
        open = true;
        try
        {
            SetForegroundWindow(window); // Or a click elsewhere would not close the menu.
            chosen = TrackPopupMenuEx(menu, returnCommand | rightButton, x, y, window, IntPtr.Zero);
        }
        finally
        {
            open = false;
            DestroyMenu(menu); // With everything inside.
        }
        if (chosen > 0) all[chosen - 1].Act?.Invoke();

        IntPtr Fill(IReadOnlyList<MenuItem> lines)
        {
            var list = CreatePopupMenu();
            foreach (var line in lines)
            {
                all.Add(line);
                var id = (uint)all.Count;
                if (line.Inside is { } inside) AppendMenu(list, popup, (nuint)Fill(inside), line.Text);
                else AppendMenu(list, line.Text == null ? separator : (line.Checked ? check : 0) | (line.Off ? gray : 0), id, line.Text);
                if (line.Main) SetMenuDefaultItem(list, id, 0);
            }
            return list;
        }
    }

    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, uint flags, nuint id, string? text);
    [DllImport("user32.dll")] private static extern bool SetMenuDefaultItem(IntPtr menu, uint item, uint byPosition);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr window, IntPtr area);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
}
