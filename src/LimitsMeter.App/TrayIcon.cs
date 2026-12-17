using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LimitsMeter.App;

/// <summary>The icon near the clock. Windows shows our notifications in its name.</summary>
internal sealed class TrayIcon : IDisposable
{
    private const uint Add = 0, Modify = 1, Delete = 2, SetVersion = 4;
    private const int Callback = 0x8001, ContextMenu = 0x7B, Selected = 0x400, KeySelected = 0x401, Hotkey = 0x0312, PeekId = 1;
    private static readonly Uri Picture = new("pack://application:,,,/LimitsMeter;component/app.ico");
    private readonly Action click, peek;
    private readonly Func<IReadOnlyList<MenuItem>> menu;
    private readonly HwndSource source;
    private readonly HwndSourceHook receive; // The source itself holds it weakly.
    private readonly uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private readonly DispatcherTimer retry = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly IntPtr icon;
    private string tip = "Limits Meter";
    private long clicked;
    private bool present, disposed;
    private string registered = "";
    public string ActivePeekKey => registered;

    public TrayIcon(Action click, Func<IReadOnlyList<MenuItem>> menu, Action peek)
    {
        (this.click, this.menu, this.peek) = (click, menu, peek);
        // A hidden window of its own, not a message-only one: those are not told that Explorer has restarted.
        source = new HwndSource(new HwndSourceParameters("LimitsMeterTray") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80 });
        source.AddHook(receive = Receive);
        icon = MakeIcon();
        retry.Tick += (_, _) => Put(); // Explorer may be slow right after the sign-in to Windows.
        Put();
    }

    public bool SetPeekKey(string key)
    {
        if (key == registered) return true;
        if (registered != "") UnregisterHotKey(source.Handle, PeekId);
        if (key == "" || Register(key)) { registered = key; return true; }
        registered = "";
        return false;

        bool Register(string letter) => RegisterHotKey(source.Handle, PeekId, 0x4003, letter[0]); // No repeat, Ctrl+Alt.
    }

    public void Tip(string text)
    {
        if (text.Length > 127) text = text[..127];
        if (text == tip || disposed) return;
        tip = text;
        if (present) Send(Modify);
    }

    /// <summary>A notification of Windows.</summary>
    public void Tell(string title, string text) => Send(Modify, title, text);

    private void Put()
    {
        present = Send(Add) || Send(Modify); // The answer may have been lost while the icon is there.
        if (present) Send(SetVersion);
        retry.IsEnabled = !present;
    }

    private bool Send(uint message, string title = "", string text = "")
    {
        var data = new NotifyIconData
        {
            Size = Marshal.SizeOf<NotifyIconData>(), Window = source.Handle, Id = 1,
            Flags = 0x01 | 0x02 | 0x04 | 0x80 | (text == "" ? 0u : 0x10u), // Message, icon, tip, show the tip, notification.
            Message = Callback, Icon = icon, Tip = tip, Info = text, InfoTitle = title, InfoFlags = 2, Version = 4,
        };
        return Shell_NotifyIcon(message, ref data);
    }

    private IntPtr Receive(IntPtr window, int message, IntPtr word, IntPtr data, ref bool handled)
    {
        if (message == Hotkey && word == (IntPtr)PeekId)
        {
            handled = true;
            peek();
        }
        else if (message == taskbarCreated) Put();
        else if (message == Callback)
        {
            handled = true;
            switch ((int)data & 0xFFFF)
            {
                case Selected or KeySelected:
                    var now = Environment.TickCount64;
                    if (now - clicked > GetDoubleClickTime()) click(); // A double click is one wish, not two.
                    clicked = now;
                    break;
                case ContextMenu:
                    Menu.Show(source.Handle, (short)((long)word & 0xFFFF), (short)((long)word >> 16 & 0xFFFF), menu());
                    break;
            }
        }
        return IntPtr.Zero;
    }

    private static IntPtr MakeIcon()
    {
        var size = Math.Max(16, GetSystemMetricsForDpi(49, GetDpiForSystem())); // Width of a small icon.
        var frames = BitmapDecoder.Create(Picture, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
        var frame = frames.Where(item => item.PixelWidth >= size).MinBy(item => item.PixelWidth) ?? frames.MaxBy(item => item.PixelWidth)!;
        using var stream = new MemoryStream();
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(frame) } }.Save(stream);
        return CreateIconFromResourceEx(stream.ToArray(), (uint)stream.Length, true, 0x00030000, size, size, 0);
    }

    /// <summary>Windows itself leaves the icon of a dead program until the mouse passes over it.</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Send(Delete);
        retry.Stop();
        if (registered != "") UnregisterHotKey(source.Handle, PeekId);
        DestroyIcon(icon);
        source.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int Size;
        public IntPtr Window;
        public uint Id, Flags, Message;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern IntPtr CreateIconFromResourceEx(byte[] bits, uint size, bool icon, uint version, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);
}
