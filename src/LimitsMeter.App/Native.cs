using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace LimitsMeter.App;

/// <summary>Windows functions that WPF does not offer. All coordinates are pixels of the screen.</summary>
internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Box
    {
        public int Left, Top, Right, Bottom;
        public readonly override string ToString() => $"{Left},{Top},{Right},{Bottom}";
    }

    [StructLayout(LayoutKind.Sequential)] public struct Dot { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Box Screen, Work;
        public uint Flags;
    }

    /// <summary>Round corners of Windows 11 without its thin border; older Windows ignores it.</summary>
    public static void RoundCorners(IntPtr window)
    {
        const int cornerPreference = 33, borderColor = 34;
        var (round, none) = (2, unchecked((int)0xFFFFFFFE));
        _ = DwmSetWindowAttribute(window, cornerPreference, ref round, sizeof(int));
        _ = DwmSetWindowAttribute(window, borderColor, ref none, sizeof(int));
    }

    public static void DarkTitle(IntPtr window)
    {
        var on = 1;
        _ = DwmSetWindowAttribute(window, 20, ref on, sizeof(int));
    }

    /// <summary>Theme the native caption without replacing its buttons, system menu or resize behavior.</summary>
    public static void TintedTitle(IntPtr window, Color background, Color foreground)
    {
        if (window == IntPtr.Zero || SystemParameters.HighContrast) return;
        DarkTitle(window); // Also gives a dark caption on older builds without explicit caption colors.
        RoundCorners(window);
        const int captionColor = 35, textColor = 36;
        var fill = ColorRef(background);
        var ink = ColorRef(foreground);
        _ = DwmSetWindowAttribute(window, captionColor, ref fill, sizeof(int));
        _ = DwmSetWindowAttribute(window, textColor, ref ink, sizeof(int));

        static int ColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);
    }

    /// <summary>Takes the window off the taskbar and Alt+Tab. An owner would do the same, but would hide it from the installer.</summary>
    public static void KeepOffTaskbar(IntPtr window)
    {
        const int extendedStyle = -20;
        const long appWindow = 0x40000, toolWindow = 0x80;
        SetWindowLongPtr(window, extendedStyle, (IntPtr)(GetWindowLongPtr(window, extendedStyle).ToInt64() & ~appWindow | toolWindow));
    }

    public static void Move(IntPtr window, int left, int top, int width, int height) =>
        SetWindowPos(window, IntPtr.Zero, left, top, width, height, 0x0004 | 0x0010); // Same order, no focus.

    public static Place PlaceOf(IntPtr window) => GetWindowRect(window, out var box) ? new(box.Left, box.Top) : new(0, 0);

    /// <summary>Names the set of connected monitors by their places and sizes.</summary>
    public static string Monitors()
    {
        var all = new List<string>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr _, IntPtr _, ref Box box, IntPtr _) => { all.Add(box.ToString()); return true; }, IntPtr.Zero);
        return string.Join(" | ", all.Order(StringComparer.Ordinal));
    }

    /// <summary>Sizes and scales, without places: "2560x1440 150%, 1920x1080 100%".</summary>
    public static string Screens()
    {
        var all = new List<string>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr _, ref Box box, IntPtr _) =>
        {
            var dots = GetDpiForMonitor(monitor, 0, out var across, out _) == 0 ? across : 96;
            all.Add($"{box.Right - box.Left}x{box.Bottom - box.Top} {dots * 100 / 96}%");
            return true;
        }, IntPtr.Zero);
        return string.Join(", ", all.Order(StringComparer.Ordinal));
    }

    /// <summary>Is this point in the right half of its screen?</summary>
    public static bool OnRight(int x, int y)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(MonitorFromPoint(new Dot { X = x, Y = y }, 2), ref info) && x > (info.Work.Left + info.Work.Right) / 2;
    }

    /// <summary>Only these parts of the window exist, for the eyes and for the mouse, each with round corners. Empty: all of it.</summary>
    public static void Shape(IntPtr window, IReadOnlyList<(int Left, int Top, int Right, int Bottom)> parts, int radius)
    {
        // With its own round corners Windows 11 draws a shadow around the whole rectangle, also where the window is cut away.
        const int cornerPreference = 33;
        var corners = parts.Count == 0 ? 2 : 1; // Round, or left alone.
        _ = DwmSetWindowAttribute(window, cornerPreference, ref corners, sizeof(int));
        var all = IntPtr.Zero;
        foreach (var (left, top, right, bottom) in parts)
        {
            var part = CreateRoundRectRgn(left, top, right + 1, bottom + 1, 2 * radius, 2 * radius); // It leaves out the last row and column.
            if (all == IntPtr.Zero) { all = part; continue; }
            _ = CombineRgn(all, all, part, 2); // Together.
            DeleteObject(part);
        }
        if (SetWindowRgn(window, all, true) == 0 && all != IntPtr.Zero) DeleteObject(all); // Else it belongs to Windows now.
    }

    /// <summary>How much of the screen under this place is free of the taskbar.</summary>
    public static (double Width, double Height)? Room(Place? place, int width, int height)
    {
        var wanted = new Box { Left = place?.Left ?? 0, Top = place?.Top ?? 0 };
        (wanted.Right, wanted.Bottom) = (wanted.Left + width, wanted.Top + height);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(place == null ? MonitorFromPoint(default, 1) : MonitorFromRect(ref wanted, 2), ref info)) return null;
        var (across, down) = (info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top);
        return across > 0 && down > 0 ? (across, down) : null;
    }

    /// <summary>The same place, or the nearest one where the whole window can be seen.</summary>
    public static Place Fit(Place? place, int width, int height)
    {
        const int edge = 24;
        var wanted = new Box { Left = place?.Left ?? 0, Top = place?.Top ?? 0 };
        (wanted.Right, wanted.Bottom) = (wanted.Left + width, wanted.Top + height);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(place == null ? MonitorFromPoint(default, 1) : MonitorFromRect(ref wanted, 2), ref info)) return place ?? new(0, 0);
        var work = info.Work;
        if (place == null) return new(work.Right - width - edge, work.Top + edge);
        return new(Math.Max(work.Left, Math.Min(wanted.Left, work.Right - width)), Math.Max(work.Top, Math.Min(wanted.Top, work.Bottom - height)));
    }

    public static Place NearClock(int width, int height)
    {
        var bar = FindWindow("Shell_TrayWnd", null);
        if (bar == IntPtr.Zero || !GetWindowRect(bar, out var area)) return Fit(null, width, height);
        var monitor = MonitorFromRect(ref area, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) return Fit(null, width, height);
        var (work, screen) = (info.Work, info.Screen);
        var notify = FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (notify == IntPtr.Zero || !GetWindowRect(notify, out var clock)) clock = area;
        const int gap = 8;
        var vertical = area.Right - area.Left < area.Bottom - area.Top;
        var left = vertical ? (area.Left <= screen.Left + gap ? work.Left + gap : work.Right - width - gap) : clock.Right - width - gap;
        var top = vertical ? clock.Bottom - height - gap
            : area.Top <= screen.Top + gap ? Math.Max(work.Top, area.Bottom) + gap : Math.Min(work.Bottom, area.Top) - height - gap;
        return new(Math.Clamp(left, work.Left, Math.Max(work.Left, work.Right - width)),
            Math.Clamp(top, work.Top, Math.Max(work.Top, work.Bottom - height)));
    }

    /// <summary>Nothing of the window can be seen: other windows are over it or it is on another desktop.</summary>
    public static bool Covered(IntPtr window)
    {
        const int cloaked = 14;
        if (DwmGetWindowAttribute(window, cloaked, out var away, sizeof(int)) == 0 && away != 0) return true;
        if (!GetWindowRect(window, out var box)) return false;
        for (var row = 0; row < 5; row++)
            for (var column = 0; column < 5; column++)
            {
                var dot = new Dot { X = box.Left + 4 + (box.Right - box.Left - 9) * column / 4, Y = box.Top + 4 + (box.Bottom - box.Top - 9) * row / 4 };
                if (MonitorFromPoint(dot, 0) != IntPtr.Zero && GetAncestor(WindowFromPoint(dot), 2) == window) return false;
            }
        return true;
    }

    public static Dot Cursor() => GetCursorPos(out var dot) ? dot : default;

    private delegate bool MonitorFound(IntPtr monitor, IntPtr canvas, ref Box box, IntPtr data);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int kind, out uint across, out uint down);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int across, int down);
    [DllImport("gdi32.dll")] private static extern int CombineRgn(IntPtr to, IntPtr one, IntPtr two, int mode);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Box box);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr canvas, IntPtr clip, MonitorFound found, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref Box box, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Dot dot, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Dot dot);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint kind);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Dot dot);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string kind, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string kind, string? title);
}
