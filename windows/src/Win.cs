using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Chatr
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int L, T, R, B;
        public int W => R - L; public int H => B - T;
        public bool Has(int x, int y) => x >= L && x < R && y >= T && y < B;
    }

    /// <summary>Thin layer over user32: windows, input, capture.</summary>
    public static class Win
    {
        static readonly IntPtr Mine = (IntPtr)0x43484154;   // marks our own input so the person's hand is never confused with it

        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public int data; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct U { [FieldOffset(0)] public MOUSEINPUT m; [FieldOffset(0)] public KEYBDINPUT k; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public U u; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int size; public RECT mon, work; public uint flags; }
        delegate bool EnumProc(IntPtr h, IntPtr l);

        [DllImport("user32", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);
        [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32")] static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);
        [DllImport("user32")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h, uint f);
        [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32")] static extern int GetSystemMetrics(int i);
        [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
        [DllImport("user32")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr r);
        /// <summary>The title bar or a sizing edge: dragging there moves the window, it hands nothing over.</summary>
        public static bool Frame(IntPtr h, int x, int y) => SendMessageTimeout(h, 0x84, IntPtr.Zero, (IntPtr)((y & 0xFFFF) << 16 | x & 0xFFFF), 2, 500, out var r) != IntPtr.Zero && ((int)r == 2 || (int)r >= 10 && (int)r <= 17);
        [DllImport("kernel32")] public static extern uint SetErrorMode(uint m);
        [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("kernel32")] static extern IntPtr OpenProcess(uint a, bool i, uint pid);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        [DllImport("advapi32", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, uint a, out IntPtr t);
        [DllImport("advapi32")] static extern bool GetTokenInformation(IntPtr t, int c, out int v, int n, out int r);

        public static readonly HashSet<IntPtr> Own = new HashSet<IntPtr>();
        public static IntPtr LastApp;   // the window the person was in before they came to our panel
        public static bool IsOwn(IntPtr h) { lock (Own) return Own.Contains(h); }

        // ---- windows

        public static string Title(IntPtr h) { var s = new StringBuilder(400); GetWindowText(h, s, 400); return s.ToString(); }
        public static string Class(IntPtr h) { var s = new StringBuilder(200); GetClassName(h, s, 200); return s.ToString(); }
        public static uint Pid(IntPtr h) { GetWindowThreadProcessId(h, out var p); return p; }
        static string Exe(uint pid) { try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName.ToLowerInvariant(); } catch { return ""; } }

        /// <summary>Process name of the app that owns a window; store apps live inside a shared frame, so look within it.</summary>
        public static string App(IntPtr h)
        {
            var pid = Pid(h); var name = Exe(pid);
            if (name != "applicationframehost") return name;
            var inner = "";
            EnumChildWindows(h, (c, _) => { var q = Pid(c); if (q != pid) { inner = Exe(q); return false; } return true; }, IntPtr.Zero);
            return inner == "" ? name : inner;
        }

        /// <summary>Windows drops our input to programs running as administrator; say so instead of failing silently.</summary>
        public static bool Elevated(IntPtr h)
        {
            var p = OpenProcess(0x1000, false, Pid(h)); if (p == IntPtr.Zero) return false;
            try
            {
                if (!OpenProcessToken(p, 8, out var t)) return !Self && Marshal.GetLastWin32Error() == 5;
                try { return GetTokenInformation(t, 20, out var on, 4, out _) && on != 0 && !Self; } finally { CloseHandle(t); }
            }
            finally { CloseHandle(p); }
        }
        static readonly bool Self = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

        public static List<IntPtr> Windows()
        {
            var list = new List<IntPtr>();
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h) || IsOwn(h) || Title(h).Length == 0) return true;
                try { if (DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0) return true; } catch { }
                var c = Class(h); if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return true;
                list.Add(h); return true;
            }, IntPtr.Zero);
            return list;
        }

        /// <summary>The app window the work is about: in front, or the one behind our own panel.</summary>
        public static IntPtr Target()
        {
            var h = GetForegroundWindow();
            if (h != IntPtr.Zero && !IsOwn(h)) return h;
            var all = Windows(); return all.Contains(LastApp) ? LastApp : all.FirstOrDefault();
        }

        public static IntPtr At(int x, int y) => GetAncestor(WindowFromPoint(new POINT { X = x, Y = y }), 2);

        public static bool Front(IntPtr h)
        {
            if (h == IntPtr.Zero || !IsWindow(h)) return false;
            if (IsIconic(h)) ShowWindow(h, 9);
            for (var i = 0; i < 4; i++)
            {
                if (GetForegroundWindow() == h) return true;
                if (i > 0) { Key(0x12, false); Key(0x12, true); }   // Windows lets the last input's sender change the front window
                SetForegroundWindow(h); Thread.Sleep(60);
            }
            return GetForegroundWindow() == h;
        }

        public static RECT Monitor(IntPtr h)
        {
            var i = new MONITORINFO { size = Marshal.SizeOf(typeof(MONITORINFO)) };
            GetMonitorInfo(MonitorFromWindow(h, 1), ref i); return i.mon;
        }

        // ---- input

        static void Send(params INPUT[] a) { if (SendInput((uint)a.Length, a, Marshal.SizeOf(typeof(INPUT))) == 0 && a.Length > 0) throw new ToolError("Windows refused the input (the screen may be locked or showing a security prompt)."); }
        static INPUT M(uint flags, int dx = 0, int dy = 0, int data = 0) => new INPUT { type = 0, u = new U { m = new MOUSEINPUT { dx = dx, dy = dy, data = data, flags = flags, extra = Mine } } };
        static INPUT K(ushort vk, ushort scan, uint flags) => new INPUT { type = 1, u = new U { k = new KEYBDINPUT { vk = vk, scan = scan, flags = flags, extra = Mine } } };

        static INPUT To(int x, int y)
        {
            int l = GetSystemMetrics(76), t = GetSystemMetrics(77), w = GetSystemMetrics(78), h = GetSystemMetrics(79);
            return M(0xC001, (int)Math.Ceiling((x - l) * 65536.0 / w), (int)Math.Ceiling((y - t) * 65536.0 / h));
        }
        static INPUT Btn(string b, bool up)
        {
            if (GetSystemMetrics(23) != 0) b = b == "right" ? "left" : b == "middle" ? b : "right";   // left-handed mouse setting swaps injected clicks too
            var down = b == "right" ? 0x8u : b == "middle" ? 0x20u : 0x2u; return M(up ? down << 1 : down);
        }
        public static void Move(int x, int y) => Send(To(x, y));
        /// <summary>Move and press in one batch, so a nudge of the mouse cannot slip in between.</summary>
        public static void Press(int x, int y, string b) => Send(To(x, y), Btn(b, false));
        public static void Release(string b) => Send(Btn(b, true));
        public static void Wheel(int notches, bool side) => Send(M(side ? 0x1000u : 0x800u, 0, 0, notches * 120));
        public static void Key(ushort vk, bool up) => Send(K(vk, 0, (up ? 2u : 0) | (Keys.Extended(vk) ? 1u : 0)));
        public static void Chord(ushort[] keys)
        {
            try { foreach (var k in keys) { Key(k, false); Thread.Sleep(12); } }
            finally { foreach (var k in keys.Reverse()) Key(k, true); }   // never leave a modifier held down
        }
        public static void Text(string s, bool softBreaks, Action check)
        {
            foreach (var part in s.Replace("\r\n", "\n").Replace('\r', '\n').Select((c, i) => new { c, i }).GroupBy(z => z.i / 24))
            {
                check();
                foreach (var z in part)
                {
                    if (z.c == '\n') { Chord(softBreaks ? new ushort[] { 0x10, 0x0D } : new ushort[] { 0x0D }); continue; }
                    if (z.c == '\t') { Chord(new ushort[] { 0x09 }); continue; }
                    Send(K(0, z.c, 4), K(0, z.c, 6));
                }
                Thread.Sleep(8);
            }
        }

        // ---- capture

        public static Bitmap Shot(RECT r)
        {
            var b = new Bitmap(r.W, r.H);
            try { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.L, r.T, 0, 0, new Size(r.W, r.H)); return b; }
            catch { b.Dispose(); throw new ToolError("The screen can't be captured right now (it may be locked)."); }
        }
        public static Bitmap Scale(Bitmap b, int w, int h)
        {
            var s = new Bitmap(w, h);
            using (var g = Graphics.FromImage(s)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(b, 0, 0, w, h); }
            return s;
        }
        public static byte[] Jpeg(Bitmap b)
        {
            var enc = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(e => e.MimeType == "image/jpeg");
            using (var p = new System.Drawing.Imaging.EncoderParameters(1)) using (var m = new MemoryStream())
            {
                p.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 82L);
                b.Save(m, enc, p); return m.ToArray();
            }
        }

        // ---- the person's own hand

        delegate IntPtr HookProc(int n, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct MSLL { public POINT p; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct KBLL { public uint vk, scan, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public POINT p; }
        [DllImport("user32", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint tid);
        [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("user32")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
        static HookProc _m, _k;   // kept alive: Windows holds only a raw pointer

        /// <summary>Reports real (not injected) input. key returns true to swallow the press.</summary>
        public static bool Watch(Action<int, int, bool, bool> mouse, Func<uint, bool> key)
        {
            var ok = false; var ready = new ManualResetEvent(false);
            _m = (n, w, l) =>
            {
                if (n >= 0) { var d = (MSLL)Marshal.PtrToStructure(l, typeof(MSLL)); if ((d.flags & 3) == 0 && d.extra != Mine) mouse(d.p.X, d.p.Y, (int)w != 0x200, (int)w == 0x201 || (int)w == 0x204 || (int)w == 0x207); }
                return CallNextHookEx(IntPtr.Zero, n, w, l);
            };
            _k = (n, w, l) =>
            {
                if (n >= 0) { var d = (KBLL)Marshal.PtrToStructure(l, typeof(KBLL)); if ((d.flags & 0x12) == 0 && d.extra != Mine && ((int)w == 0x100 || (int)w == 0x104) && key(d.vk)) return (IntPtr)1; }
                return CallNextHookEx(IntPtr.Zero, n, w, l);
            };
            var t = new Thread(() =>   // its own thread: Windows drops hooks that answer slowly
            {
                var mod = GetModuleHandle(null);
                ok = SetWindowsHookEx(14, _m, mod, 0) != IntPtr.Zero & SetWindowsHookEx(13, _k, mod, 0) != IntPtr.Zero;
                ready.Set(); while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
            }) { IsBackground = true, Name = "hand" };
            t.Start(); ready.WaitOne(3000); return ok;
        }
    }

    /// <summary>A plain message for the model; the run goes on.</summary>
    public class ToolError : Exception { public ToolError(string m) : base(m) { } }
}
