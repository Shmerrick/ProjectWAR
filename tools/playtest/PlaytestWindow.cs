using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

public static class PlaytestWindow
{
    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct Mouse { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Explicit)]
    struct Payload {
        [FieldOffset(0)] public Mouse Mouse;
        [FieldOffset(0)] public Keyboard Keyboard;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Input { public uint Type; public Payload Data; }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Point point);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, uint attribute, out int value, int size);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] events, int size);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint key, uint mode);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScanEx(char character, IntPtr layout);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, ref Rect rect, uint winIni);

    static IntPtr Target(Process game)
    {
        game.Refresh();
        if (game.HasExited) throw new InvalidOperationException("WAR exited.");
        IntPtr window = GetForegroundWindow();
        uint pid;
        GetWindowThreadProcessId(window, out pid);
        if (pid != game.Id || window != game.MainWindowHandle || window == IntPtr.Zero)
            throw new InvalidOperationException("WAR must be the foreground window.",
                new InvalidOperationException("Foreground window belongs to PID " + pid + (pid == game.Id ? " (WAR, but not its main window)" : "") + "."));
        return window;
    }

    static Size ClientSize(IntPtr window)
    {
        Rect rect;
        if (!GetClientRect(window, out rect) || rect.Right <= 0 || rect.Bottom <= 0)
            throw new InvalidOperationException("WAR has no visible client area.");
        return new Size(rect.Right, rect.Bottom);
    }

    public static Size Capture(Process game, string path)
    {
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            var window = Target(game);
            var size = ClientSize(window);
            using (var frame = new Bitmap(size.Width, size.Height))
            using (var graphics = Graphics.FromImage(frame)) {
                var dc = graphics.GetHdc();
                try {
                    if (!PrintWindow(window, dc, 3)) throw new InvalidOperationException("WAR window capture failed.");
                } finally { graphics.ReleaseHdc(dc); }
                Target(game);
                if (!HasVisiblePixels(frame)) {
                    var region = UncoveredClient(game);
                    graphics.CopyFromScreen(region.Location, Point.Empty, region.Size);
                    if (UncoveredClient(game) != region) throw new InvalidOperationException("WAR moved during capture.");
                }
                frame.Save(path, ImageFormat.Png);
                if (!HasVisiblePixels(frame)) return Size.Empty;
            }
            return size;
        } finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }

    static bool HasVisiblePixels(Bitmap frame)
    {
        // The game can paint a one-pixel window border while its render target is black.
        for (int y = 8; y < frame.Height - 8; y += 13)
            for (int x = 8; x < frame.Width - 8; x += 13)
                if ((frame.GetPixel(x, y).ToArgb() & 0xffffff) != 0) return true;
        return false;
    }

    static Rectangle UncoveredClient(Process game)
    {
        var window = Target(game);
        var origin = Point.Empty;
        if (!ClientToScreen(window, ref origin)) throw new InvalidOperationException("WAR screen position unavailable.");
        var region = new Rectangle(origin, ClientSize(window));
        var other = GetWindow(window, 3); // Previous window in top-level Z order.
        for (int i = 0; other != IntPtr.Zero && i < 1024; i++, other = GetWindow(other, 3)) {
            if (!IsWindowVisible(other)) continue;
            int cloaked;
            if (DwmGetWindowAttribute(other, 14, out cloaked, sizeof(int)) == 0 && cloaked != 0) continue;
            Rect rect;
            if (!GetWindowRect(other, out rect) || region.IntersectsWith(Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom)))
                throw new InvalidOperationException("Another window covers WAR. Cannot capture the game surface.");
        }
        if (other != IntPtr.Zero) throw new InvalidOperationException("Unable to verify WAR screen visibility.");
        return region;
    }

    /// <summary>
    /// Puts the game window in the primary work area's top-left corner. Always-on-top shell windows
    /// (an auto-hidden taskbar keeps a strip at the screen edge) would otherwise overlap a window
    /// the client placed near an edge, and every capture would refuse to run.
    /// </summary>
    public static void MoveToWorkAreaOrigin(Process game)
    {
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            var window = Target(game);
            var area = new Rect();
            if (!SystemParametersInfo(0x30, 0, ref area, 0)) throw new InvalidOperationException("Screen work area unavailable.");
            // SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE
            if (!SetWindowPos(window, IntPtr.Zero, area.Left, area.Top, 0, 0, 0x0001 | 0x0004 | 0x0010))
                throw new InvalidOperationException("Unable to move the WAR window.");
        } finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }

    public static Bitmap CaptureVisible(Process game)
    {
        // OCR word centers must use the same physical screen pixels as mouse input.
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            var region = UncoveredClient(game);
            var image = new Bitmap(region.Width, region.Height);
            try {
                using (var graphics = Graphics.FromImage(image))
                    graphics.CopyFromScreen(region.Location, Point.Empty, region.Size);
                if (UncoveredClient(game) != region) throw new InvalidOperationException("WAR moved during capture.");
                return image;
            } catch { image.Dispose(); throw; }
        } finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }

    static void Send(Input input)
    {
        if (SendInput(1, new[] {input}, Marshal.SizeOf(typeof(Input))) != 1)
            throw new InvalidOperationException("Windows rejected playtest input.");
    }

    public static void HoldKey(Process game, int key, int milliseconds)
    {
        Target(game);
        var input = new Input { Type = 1 };
        input.Data.Keyboard.Scan = (ushort)MapVirtualKey((uint)key, 0);
        if (input.Data.Keyboard.Scan == 0 || milliseconds < 30 || milliseconds > 2000)
            throw new ArgumentOutOfRangeException("key or duration");
        input.Data.Keyboard.Flags = 8;
        Send(input);
        try {
            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < milliseconds) {
                Target(game);
                Thread.Sleep(20);
            }
        } finally {
            input.Data.Keyboard.Flags |= 2;
            Send(input);
        }
    }

    public static void Click(Process game, int x, int y, Size frameSize, bool right)
    {
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            var window = Target(game);
            if (ClientSize(window) != frameSize || x < 0 || y < 0 || x >= frameSize.Width || y >= frameSize.Height)
                throw new ArgumentOutOfRangeException("Click outside the captured frame or window resized.");
            var point = new Point(x, y);
            if (!ClientToScreen(window, ref point) || WindowFromPoint(point) != window ||
                !SetCursorPos(point.X, point.Y)) throw new InvalidOperationException("WAR click target unavailable.");
            Target(game);
            var input = new Input();
            input.Data.Mouse.Flags = right ? 8u : 2u;
            Send(input);
            try { Thread.Sleep(50); }
            finally { input.Data.Mouse.Flags = right ? 16u : 4u; Send(input); }
        } finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }

    // Enter client-supported party commands through the normal chat field.
    public static void PartyCommand(Process game, string verb, string character)
    {
        if ((verb != "invite" && verb != "assist" && verb != "follow") ||
            !System.Text.RegularExpressions.Regex.IsMatch(character, @"\A[A-Za-z]{3,24}\z"))
            throw new ArgumentException("Invalid party command or character name.");
        TypeChatLine(game, "/" + verb + " " + character.ToLowerInvariant());
    }

    // Enter a server GM command (".teleport map 202 1412737 1444637 3552") through the chat field:
    // a dot, a lowercase command word, then up to eight lowercase or numeric arguments.
    public static void GmCommand(Process game, string command)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(command, @"\A\.[a-z]{2,24}( [a-z0-9]{1,12}){0,8}\z"))
            throw new ArgumentException("Invalid GM command.");
        TypeChatLine(game, command);
    }

    static void TypeChatLine(Process game, string command)
    {
        uint pid;
        var layout = GetKeyboardLayout(GetWindowThreadProcessId(Target(game), out pid));
        var keys = new short[command.Length];
        for (int i = 0; i < keys.Length; i++) {
            keys[i] = VkKeyScanEx(command[i], layout);
            if (keys[i] < 0 || (keys[i] >> 8) > 1)
                throw new InvalidOperationException("Chat command requires an unsupported keyboard mapping.");
        }
        HoldKey(game, 13, 50);
        Thread.Sleep(150);
        foreach (short key in keys) {
            Target(game);
            var shift = new Input { Type = 1 };
            shift.Data.Keyboard.Scan = 0x2a;
            shift.Data.Keyboard.Flags = 8;
            bool shifted = (key >> 8) != 0;
            if (shifted) Send(shift);
            try { HoldKey(game, key & 0xff, 40); }
            finally {
                if (shifted) { shift.Data.Keyboard.Flags |= 2; Send(shift); }
            }
        }
        HoldKey(game, 13, 50);
    }
}
