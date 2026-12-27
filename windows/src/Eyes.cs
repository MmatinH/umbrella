using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Chatr
{
    public class El
    {
        public int Id; public string Type = "", Name = "", Value = ""; public bool Password, Enabled = true; public RECT Box; public object Live;
        public int X => (Box.L + Box.R) / 2; public int Y => (Box.T + Box.B) / 2;
    }

    /// <summary>One look at the screen. Points the model gives are always in this picture's pixels.</summary>
    public class Frame
    {
        public IntPtr Window; public RECT Mon; public double Scale = 1; public int W, H; public List<El> Els = new List<El>(); public string Title = "", App = "";
        public POINT Out(double x, double y)
        {
            if (x < 0 || y < 0 || x > W || y > H) throw new ToolError($"Point {x},{y} is outside the picture ({W}x{H}).");
            return new POINT { X = Mon.L + Math.Min(Mon.W - 1, (int)Math.Round(x / Scale)), Y = Mon.T + Math.Min(Mon.H - 1, (int)Math.Round(y / Scale)) };
        }
    }

    public static class Eyes
    {
        const int Side = 1366, Max = 110;
        public static Frame Last;
        public static Action<bool> Hide = _ => { };   // set by the UI when Windows can't leave our windows out of captures
        static Task _scan = Task.CompletedTask;

        /// <summary>Looks at the front window's screen. zoom is a part of the last picture to see at full size.</summary>
        public static byte[] Look(out string text, double[] zoom = null, CancellationToken ct = default)
        {
            if (zoom != null)
            {
                var f0 = Last ?? throw new ToolError("Look first, then zoom.");
                var a = f0.Out(zoom[0], zoom[1]); var b = f0.Out(Math.Min(f0.W, zoom[0] + zoom[2]), Math.Min(f0.H, zoom[1] + zoom[3]));
                var r = new RECT { L = a.X, T = a.Y, R = Math.Max(a.X + 8, b.X), B = Math.Max(a.Y + 8, b.Y) };
                text = "Zoomed part. Points for act still use the full picture's coordinates.";
                using (var z = Grab(r)) { var k = Math.Min(3.0, Side / (double)Math.Max(r.W, r.H)); using (var s = Win.Scale(z, Math.Max(1, (int)(r.W * k)), Math.Max(1, (int)(r.H * k)))) return Win.Jpeg(s); }
            }
            var h = Win.Target(); var f = new Frame { Window = h, Mon = Win.Monitor(h), Title = Win.Title(h), App = Win.App(h) };
            f.Scale = Math.Min(1.0, Side / (double)Math.Max(f.Mon.W, f.Mon.H)); f.W = (int)(f.Mon.W * f.Scale); f.H = (int)(f.Mon.H * f.Scale);
            byte[] jpg;
            using (var shot = Grab(f.Mon)) using (var s = Win.Scale(shot, f.W, f.H)) jpg = Win.Jpeg(s);
            var slow = !Scan(f, ct);
            Last = f;
            var t = new StringBuilder();
            t.AppendLine($"front window: \"{Cut(f.Title, 90)}\" ({f.App}); picture {f.W}x{f.H}");
            var others = Win.Windows().Where(w => w != h).Take(10).Select(w => $"\"{Cut(Win.Title(w), 50)}\" ({Win.App(w)})").ToList();
            if (others.Count > 0) t.AppendLine("also open: " + string.Join(", ", others));
            t.AppendLine(f.Els.Count == 0 ? "no element list for this window; use points from the picture" : "elements (id type \"name\" center):");
            foreach (var e in f.Els)
                t.AppendLine($"{e.Id} {e.Type} \"{Cut(e.Name, 60)}\" {(int)((e.X - f.Mon.L) * f.Scale)},{(int)((e.Y - f.Mon.T) * f.Scale)}{(e.Password ? " password" : e.Value != "" ? " = \"" + Cut(e.Value, 80) + "\"" : "")}{(e.Enabled ? "" : " disabled")}");
            if (slow) t.AppendLine("(the list may be incomplete)");
            text = t.ToString(); return jpg;
        }

        static Bitmap Grab(RECT r)
        {
            Bitmap b; Hide(true); try { b = Win.Shot(r); } finally { Hide(false); }
            // a password manager that is merely visible beside the work is blacked out before the picture goes anywhere
            using (var g = Graphics.FromImage(b)) foreach (var w in Win.Windows())   // front to back, so only what shows is covered
                {
                    if (Win.IsIconic(w) || !Win.GetWindowRect(w, out var q)) continue;
                    var box = new Rectangle(q.L - r.L, q.T - r.T, q.W, q.H);
                    if (Guard.Blocked(Win.App(w), Win.Title(w))) g.FillRectangle(Brushes.Black, box);
                    else if ((Win.GetWindowLong(w, -20) & 0x20) == 0) g.ExcludeClip(box);
                }
            return b;
        }
        public static string Cut(string s, int n) { s = System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\s+", " ").Trim(); return s.Length <= n ? s : s.Substring(0, n) + "…"; }

        static bool Scan(Frame f, CancellationToken ct)
        {
            if (!_scan.IsCompleted) return false;   // an app that stopped answering must not pile up scans
            var found = new List<El>();
            _scan = Task.Run(() => { try { Uia.Scan(f, found, Max); } catch { } });   // some apps expose nothing; the picture still works
            var done = _scan.Wait(2500, ct);
            lock (found) f.Els = found.ToList();
            return done;
        }

        /// <summary>What is really under a point, right before acting on it.</summary>
        public static El At(int x, int y) => Ask(() => Uia.At(x, y));
        public static El Focused() => Ask(() => Uia.Focused());
        static El Ask(Func<El> f)
        {
            var t = Task.Run(() => { try { return f(); } catch { return null; } });
            if (!t.Wait(2500)) throw new ToolError("That app is not answering right now, so the step was not run. Wait a moment and look again.");   // never act unchecked
            return t.Result;
        }

        /// <summary>Where a listed element is now; apps scroll and move between looks.</summary>
        public static El Find(int id)
        {
            var e = Last?.Els.FirstOrDefault(x => x.Id == id) ?? throw new ToolError($"There is no element {id} in the last look. Look again.");
            var now = e.Live == null ? null : Ask(() => Uia.Read(e.Live));
            if (now == null) throw new ToolError($"Element {id} \"{Cut(e.Name, 40)}\" is gone. Look again.");
            if (now.Box.W < 1) throw new ToolError($"Element {id} \"{Cut(e.Name, 40)}\" is not visible now. Scroll or look again.");
            now.Id = id; return now;
        }

        /// <summary>Waits until the picture stops changing, so the next look isn't of a half-drawn window.</summary>
        public static void Settle(CancellationToken ct)
        {
            ct.WaitHandle.WaitOne(220); byte[] was = null;
            for (var i = 0; i < 9; i++)
            {
                ct.ThrowIfCancellationRequested(); byte[] now;
                using (var s = Win.Shot(Win.Monitor(Win.Target()))) using (var t = Win.Scale(s, 64, 36)) now = Raw(t);
                if (was != null && now.Zip(was, (a, b) => Math.Abs(a - b) > 14).Count(d => d) < 40) return;
                was = now; ct.WaitHandle.WaitOne(170);
            }
        }
        static byte[] Raw(Bitmap b)
        {
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            try { var a = new byte[d.Stride * d.Height]; System.Runtime.InteropServices.Marshal.Copy(d.Scan0, a, 0, a.Length); return a; } finally { b.UnlockBits(d); }
        }
    }
}
