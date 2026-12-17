using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace LosClientTester
{
    /// <summary>
    /// Screen capture and input for the WAR window (from tools/playtest/PlaytestWindow.cs). Input is
    /// only ever sent while WAR's main window is the foreground window, and captures refuse to run
    /// while anything covers it, so nothing typed or clicked can land in another program.
    /// </summary>
    public static class GameWindow
    {
        public const string NotForeground = "WAR must be the foreground window.";

        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct Mouse { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Explicit)] struct Payload { [FieldOffset(0)] public Mouse Mouse; [FieldOffset(0)] public Keyboard Keyboard; }
        [StructLayout(LayoutKind.Sequential)] struct Input { public uint Type; public Payload Data; }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, uint attribute, out int value, int size);
        [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] events, int size);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint key, uint mode);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScanEx(char character, IntPtr layout);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, ref Rect rect, uint winIni);

        /// <summary>The process id owning the foreground window.</summary>
        public static int ForegroundProcessId()
        {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            return (int)pid;
        }

        static IntPtr Target(Process game)
        {
            game.Refresh();
            if (game.HasExited) throw new InvalidOperationException("WAR exited.");
            IntPtr window = GetForegroundWindow();
            uint pid;
            GetWindowThreadProcessId(window, out pid);
            if (pid != game.Id || window != game.MainWindowHandle || window == IntPtr.Zero)
                throw new InvalidOperationException(NotForeground);
            return window;
        }

        static Size ClientSize(IntPtr window)
        {
            Rect rect;
            if (!GetClientRect(window, out rect) || rect.Right <= 0 || rect.Bottom <= 0)
                throw new InvalidOperationException("WAR has no visible client area.");
            return new Size(rect.Right, rect.Bottom);
        }

        static Rectangle UncoveredClient(Process game)
        {
            var window = Target(game);
            var origin = Point.Empty;
            if (!ClientToScreen(window, ref origin)) throw new InvalidOperationException("WAR screen position unavailable.");
            var region = new Rectangle(origin, ClientSize(window));
            var other = GetWindow(window, 3); // GW_HWNDPREV: the window above in top-level Z order.
            for (int i = 0; other != IntPtr.Zero && i < 1024; i++, other = GetWindow(other, 3))
            {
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
        /// <summary>
        /// Centers the game window in the primary work area, or puts it at the top-left if it is larger.
        /// The client moves its own window as it changes screens, so this runs before every capture.
        /// Returns a description when it had to move the window, null when it was already in place.
        /// </summary>
        public static string KeepCentered(Process game)
        {
            game.Refresh();
            IntPtr window = game.MainWindowHandle;
            if (window == IntPtr.Zero) return null;
            Rect area = new Rect(), now;
            if (!SystemParametersInfo(0x30, 0, ref area, 0) || !GetWindowRect(window, out now)) return null;
            int width = now.Right - now.Left, height = now.Bottom - now.Top;
            int x = area.Left + Math.Max(0, (area.Right - area.Left - width) / 2);
            int y = area.Top + Math.Max(0, (area.Bottom - area.Top - height) / 2);
            if (Math.Abs(now.Left - x) <= 1 && Math.Abs(now.Top - y) <= 1) return null;
            if (!SetWindowPos(window, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010)) // NOSIZE|NOZORDER|NOACTIVATE
                return $"could not move the WAR window from {now.Left},{now.Top} (error {Marshal.GetLastWin32Error()})";
            return $"moved the WAR window ({width}x{height}) from {now.Left},{now.Top} to {x},{y}";
        }

        /// <summary>Brings WAR to the front the way a user switching to it would (WScript.Shell AppActivate).</summary>
        public static bool Activate(Process game)
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            try { return (bool)shellType.InvokeMember("AppActivate", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { game.Id }); }
            finally { Marshal.FinalReleaseComObject(shell); }
        }

        public static Bitmap CaptureVisible(Process game)
        {
            var region = UncoveredClient(game);
            var image = new Bitmap(region.Width, region.Height);
            try
            {
                using (var graphics = Graphics.FromImage(image))
                    graphics.CopyFromScreen(region.Location, Point.Empty, region.Size);
                if (UncoveredClient(game) != region) throw new InvalidOperationException("WAR moved during capture.");
                return image;
            }
            catch { image.Dispose(); throw; }
        }

        static void Send(Input input)
        {
            if (SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Input))) != 1)
                throw new InvalidOperationException("Windows rejected test input.");
        }

        public static void HoldKey(Process game, int key, int milliseconds)
        {
            Target(game);
            var input = new Input { Type = 1 };
            input.Data.Keyboard.Scan = (ushort)MapVirtualKey((uint)key, 0);
            if (input.Data.Keyboard.Scan == 0 || milliseconds < 30 || milliseconds > 2000)
                throw new ArgumentOutOfRangeException(nameof(key), "Unmapped key or hold outside 30-2000 ms.");
            input.Data.Keyboard.Flags = 8; // KEYEVENTF_SCANCODE
            Send(input);
            try
            {
                var timer = Stopwatch.StartNew();
                while (timer.ElapsedMilliseconds < milliseconds)
                {
                    Target(game);
                    Thread.Sleep(20);
                }
            }
            finally
            {
                input.Data.Keyboard.Flags |= 2; // KEYEVENTF_KEYUP
                Send(input);
            }
        }

        public static void Click(Process game, int x, int y, Size frameSize)
        {
            var window = Target(game);
            if (ClientSize(window) != frameSize || x < 0 || y < 0 || x >= frameSize.Width || y >= frameSize.Height)
                throw new ArgumentOutOfRangeException(nameof(x), "Click outside the captured frame or window resized.");
            var point = new Point(x, y);
            if (!ClientToScreen(window, ref point) || WindowFromPoint(point) != window || !SetCursorPos(point.X, point.Y))
                throw new InvalidOperationException("WAR click target unavailable.");
            Target(game);
            var input = new Input();
            input.Data.Mouse.Flags = 2; // LEFTDOWN
            Send(input);
            try { Thread.Sleep(50); }
            finally { input.Data.Mouse.Flags = 4; Send(input); } // LEFTUP
        }

        /// <summary>
        /// Types a server GM command (".teleport map 202 1412737 1444637 3552") into the chat field: a dot,
        /// a lowercase command word, then up to eight lowercase or numeric arguments.
        /// </summary>
        public static void GmCommand(Process game, string command)
        {
            if (!Regex.IsMatch(command, @"\A\.[a-z]{2,24}( [a-z0-9]{1,12}){0,8}\z"))
                throw new ArgumentException("Invalid GM command: " + command);
            uint pid;
            var layout = GetKeyboardLayout(GetWindowThreadProcessId(Target(game), out pid));
            var keys = new short[command.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i] = VkKeyScanEx(command[i], layout);
                if (keys[i] < 0 || (keys[i] >> 8) > 1)
                    throw new InvalidOperationException("The chat command needs a key this keyboard layout lacks.");
            }
            HoldKey(game, 13, 50);
            Thread.Sleep(150);
            foreach (short key in keys)
            {
                Target(game);
                var shift = new Input { Type = 1 };
                shift.Data.Keyboard.Scan = 0x2a;
                shift.Data.Keyboard.Flags = 8;
                bool shifted = (key >> 8) != 0;
                if (shifted) Send(shift);
                try { HoldKey(game, key & 0xff, 40); }
                finally { if (shifted) { shift.Data.Keyboard.Flags |= 2; Send(shift); } }
            }
            HoldKey(game, 13, 50);
        }
    }
}
