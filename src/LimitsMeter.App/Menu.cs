using System.Runtime.InteropServices;

namespace LimitsMeter.App;

/// <param name="Text">Null is a line between groups.</param>
/// <param name="Off">Seen but cannot be chosen.</param>
internal sealed record MenuItem(string? Text, Action? Act = null, bool Checked = false, bool Main = false, bool Off = false);

/// <summary>A menu of Windows itself: keyboard, screen reader and high contrast work in it as everywhere.</summary>
internal static class Menu
{
    private static bool open;

    public static void Show(IntPtr window, int x, int y, IReadOnlyList<MenuItem> items)
    {
        if (open) return;
        const uint check = 0x08, gray = 0x01, separator = 0x800, returnCommand = 0x100, rightButton = 0x02;
        var menu = CreatePopupMenu();
        var chosen = 0;
        open = true;
        try
        {
            for (var i = 0; i < items.Count; i++)
            {
                AppendMenu(menu, items[i].Text == null ? separator : (items[i].Checked ? check : 0) | (items[i].Off ? gray : 0), (nuint)(i + 1), items[i].Text);
                if (items[i].Main) SetMenuDefaultItem(menu, (uint)(i + 1), 0);
            }
            SetForegroundWindow(window); // Or a click elsewhere would not close the menu.
            chosen = TrackPopupMenuEx(menu, returnCommand | rightButton, x, y, window, IntPtr.Zero);
        }
        finally
        {
            open = false;
            DestroyMenu(menu);
        }
        if (chosen > 0) items[chosen - 1].Act?.Invoke();
    }

    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, uint flags, nuint id, string? text);
    [DllImport("user32.dll")] private static extern bool SetMenuDefaultItem(IntPtr menu, uint item, uint byPosition);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr window, IntPtr area);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
}
