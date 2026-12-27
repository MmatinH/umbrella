using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Chatr
{
    public class Card { public string Title = "", Body = ""; public bool Danger; public List<KeyValuePair<string, string>> Choices = new List<KeyValuePair<string, string>>(); public Card Add(string key, string label) { Choices.Add(new KeyValuePair<string, string>(key, label)); return this; } }

    /// <summary>What the hands need from the panel. A headless test can supply its own.</summary>
    public interface IHost
    {
        string Ask(Card c, CancellationToken ct);            // blocks until the person answers; "" when cancelled
        void Step(string text, Action undo = null);
        void Point(int x, int y, string label, bool press);  // moves the parachute (and the real pointer) there
        void Ring(RECT r, string label);
        void Pierce(bool on);                                // lets clicks pass through our own panel
        void Paused(bool on);
        bool Writing { get; }                                // the person is typing in one of our own boxes
        void Waiting(bool on);                               // says so while a step waits for that
    }

    /// <summary>Runs the model's steps on the real desktop, one at a time, each one checked first.</summary>
    public class Hands
    {
        public static string L(string fa, string en) => Store.L(fa, en);
        readonly IHost ui; readonly object one = new object(), cards = new object();
        readonly HashSet<string> once = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // apps allowed for this task only
        readonly ManualResetEvent free = new ManualResetEvent(true);
        CancellationTokenSource stop = new CancellationTokenSource();
        public CancellationToken Token => stop.Token;
        public volatile bool Active, Teach, Moving, Asking; volatile bool taken; public bool Taken => taken;

        public Hands(IHost h) { ui = h; }

        // ---- lifecycle

        public void Begin(bool teach) { lock (once) once.Clear(); Teach = teach; taken = false; free.Set(); if (stop.IsCancellationRequested) stop = new CancellationTokenSource(); Active = true; }
        public void End() { stop.Cancel(); Active = false; free.Set(); }   // leftovers of a finished run must not touch the next one
        public void Stop() { stop.Cancel(); Active = false; free.Set(); }

        /// <summary>The person touched the mouse or keyboard: their hand wins, at once.</summary>
        public void Take() { if (!Active || Teach || Asking || taken) return; taken = true; free.Reset(); ui.Paused(true); }
        public void Give() { free.Set(); ui.Paused(false); }

        void Check(CancellationToken ct, bool look = false)
        {
            ct.ThrowIfCancellationRequested();
            if (!look && ui.Writing)   // they are writing to us: moving the focus would send their words into another app
            {
                Moving = false; ui.Pierce(false); ui.Waiting(true);   // our own buttons must stay clickable meanwhile
                while (ui.Writing && !taken) { ct.WaitHandle.WaitOne(150); ct.ThrowIfCancellationRequested(); }
                if (!taken) { ui.Waiting(false); throw new ToolError("The person was writing to you, so this step stopped here. Things may have changed: look again and continue from what you see."); }
            }
            if (!taken) return;
            ui.Pierce(false);   // the card that hands control back must be clickable
            WaitHandle.WaitAny(new[] { free, ct.WaitHandle }); ct.ThrowIfCancellationRequested();
            taken = false;
            throw new ToolError("The person took over for a while and has now handed back control. Things may have changed: look again and continue from what you see. Don't redo what they did.");
        }

        // ---- tools

        public object[] Look(IDictionary<string, object> a)
        {
            var ct = stop.Token; Check(ct, true);
            double[] z = a.ContainsKey("w") ? new[] { Num(a, "x"), Num(a, "y"), Num(a, "w"), Num(a, "h") } : null;
            lock (one) { MaySee(ct); var img = Eyes.Look(out var t, z, ct); return Result(t, img); }
        }

        public object[] Act(IDictionary<string, object> a)
        {
            var ct = stop.Token; var steps = (a.TryGetValue("steps", out var s) ? s as IEnumerable : null)?.OfType<IDictionary<string, object>>().ToList();
            if (steps == null || steps.Count == 0) throw new ToolError("act needs steps.");
            if (steps.Count > 12) throw new ToolError("At most 12 steps at a time.");
            lock (one)
            {
                var done = 0; string bad = null;
                try { foreach (var st in steps) { Check(ct); Run(st, ct); done++; } }
                catch (ToolError e) { bad = $"Step {done + 1} of {steps.Count} did not run: {e.Message}"; }
                finally { ui.Pierce(false); }
                return After((bad ?? $"All {done} steps ran.") + (bad != null && done > 0 ? $" ({done} ran before it.)" : ""), ct);
            }
        }

        /// <summary>A fresh look after something was done. What was done is reported even when the look fails, or it would be done twice.</summary>
        object[] After(string did, CancellationToken ct)
        {
            byte[] img = null; string t;
            try { Eyes.Settle(ct); MaySee(ct); img = Eyes.Look(out t, null, ct); } catch (Exception e) when (!(e is OperationCanceledException)) { t = "No picture: " + e.Message; }
            return Result(did + "\n" + t, img);
        }

        /// <summary>Teach mode: show where, wait for the person's own click.</summary>
        public object[] Show(IDictionary<string, object> a)
        {
            if (!Teach) throw new ToolError("show works only in teach mode.");
            var ct = stop.Token; ct.ThrowIfCancellationRequested();
            lock (one)
            {
                MaySee(ct); var text = Str(a, "text"); RECT r;
                if (a.ContainsKey("id")) r = Eyes.Find((int)Num(a, "id")).Box;
                else { var p = (Eyes.Last ?? throw new ToolError("Look first.")).Out(Num(a, "x"), Num(a, "y")); r = new RECT { L = p.X - 26, T = p.Y - 18, R = p.X + 26, B = p.Y + 18 }; }
                ui.Step(text); ui.Ring(r, text);
                try
                {
                    clicked = null; watch = r;
                    using (var c = new ManualResetEvent(false)) { clicked = c; var i = WaitHandle.WaitAny(new WaitHandle[] { c, ct.WaitHandle }, 180000); clicked = null; ct.ThrowIfCancellationRequested(); if (i == WaitHandle.WaitTimeout) return Result("They have not done it after three minutes. Ask if they need help.", null); }
                }
                finally { ui.Ring(new RECT(), ""); }
                return After("They did that step.", ct);
            }
        }
        ManualResetEvent clicked; RECT watch; int lastX, lastY, lastAt = int.MinValue / 2;
        /// <summary>For steps that aren't a click, and for people who use the keyboard.</summary>
        public void Did() { try { clicked?.Set(); } catch (ObjectDisposedException) { } }
        public void Clicked(int x, int y) { var c = clicked; if (c != null && watch.Has(x, y)) try { c.Set(); } catch (ObjectDisposedException) { } }

        public string Question(IDictionary<string, object> a)
        {
            var c = new Card { Title = Str(a, "question") };
            foreach (var o in (a.TryGetValue("options", out var v) ? v as IEnumerable : null)?.OfType<object>().Select(o => o.ToString()).Take(4) ?? new string[0]) c.Add(o, o);
            if (c.Choices.Count == 0) { c.Add("yes", L("بله", "Yes")); c.Add("no", L("نه", "No")); }
            var r = Ask(c, stop.Token); return r == "" ? "No answer." : "They chose: " + r;
        }

        // ---- one step

        void Run(IDictionary<string, object> s, CancellationToken ct)
        {
            var what = Str(s, "do").ToLowerInvariant();
            if (Teach) throw new ToolError("The person asked to be taught. Use show for each step; don't act for them.");
            if (what == "wait") { ct.WaitHandle.WaitOne(Math.Min(10000, (int)Num(s, "ms", 1000))); return; }
            if (what == "open") { Open(Str(s, "what"), ct); return; }
            if (what == "focus") { Focus(Str(s, "what"), ct); return; }

            // twice: once to ask, and again after the answer, because the screen can change while a card is up
            var t = Aim(s, what, out var act); string asked = null;
            if (MayUse(t, ct)) { var again = Aim(s, what, out act); if (again.App != t.App) throw new ToolError("The screen changed while the person was deciding. Look again."); t = again; }
            var risk = Guard.Risk(t);
            if (risk != null)
            {
                asked = Approve(risk, t, ct);
                var now = Aim(s, what, out act);
                if (now.App != t.App || now.Name != t.Name || Bare(now.Title) != Bare(t.Title)) throw new ToolError("The screen changed while the person was deciding, so the approved step was not run. Look again.");
            }
            Check(ct); ui.Step(Say(t) + (asked != null ? L(" (با تأیید تو)", " (approved)") : ""));
            Moving = true; try { act(); } finally { Moving = false; }
        }

        /// <summary>Works out what a step would touch right now and returns the move that does it.</summary>
        Touch Aim(IDictionary<string, object> s, string what, out Action act)
        {
            var ct = stop.Token; var f = Eyes.Last ?? throw new ToolError("Look first.");
            El el = null; var p = new POINT(); var at = s.ContainsKey("id") || s.ContainsKey("x");
            if (s.ContainsKey("id")) { el = Eyes.Find((int)Num(s, "id")); p = new POINT { X = el.X, Y = el.Y }; }
            else if (s.ContainsKey("x")) p = f.Out(Num(s, "x"), Num(s, "y"));
            IntPtr h;
            if (at)
            {
                ui.Pierce(true); try { h = Win.At(p.X, p.Y); } finally { ui.Pierce(false); }
                if (el != null && Win.App(h) != f.App && Win.App(h) != "explorer") { Win.Front(f.Window); el = Eyes.Find((int)Num(s, "id")); p = new POINT { X = el.X, Y = el.Y }; ui.Pierce(true); try { h = Win.At(p.X, p.Y); } finally { ui.Pierce(false); } }
                El hit; ui.Pierce(true); try { hit = Eyes.At(p.X, p.Y); } finally { ui.Pierce(false); }
                if (el != null && hit != null && Guard.Acts(hit.Type) && hit.Name != "" && el.Name != "" && hit.Name != el.Name && Guard.Acts(el.Type)) throw new ToolError($"\"{Eyes.Cut(hit.Name, 40)}\" is covering \"{Eyes.Cut(el.Name, 40)}\". Look again.");
                if (el == null || hit != null && Guard.Acts(hit.Type)) el = hit;   // judge the thing that will really receive the click
                if ((what == "click" || what == "type") && Str(s, "label") == "" && (el == null || el.Name == "" && el.Type != "edit" || System.Text.RegularExpressions.Regex.IsMatch(el.Type, "^(window|pane|image|group|custom)$"))) throw new ToolError("Nothing on screen names what is at that point. Give the step a label saying what it is.");
            }
            else { h = Win.Target(); if (what == "key" || what == "type") { Check(ct); if (!Win.Front(h)) throw new ToolError("The app window could not be brought to the front."); el = Eyes.Focused(); } }
            if (h == IntPtr.Zero) throw new ToolError("There is no app window there.");
            var t = new Touch { Do = what, App = Win.App(h), Title = Win.Title(h), Class = Win.Class(h), Name = el?.Name ?? "", Label = Str(s, "label"), Type = el?.Type ?? "", At = at, Tall = el != null && el.Box.H > 48, Count = (int)Num(s, "count", 1), Password = el?.Password ?? false, Keys = Str(s, "keys"), Text = Str(s, "text"), Declared = Str(s, "risk"), Button = Str(s, "button") };
            if (what == "click" && Math.Abs(p.X - lastX) + Math.Abs(p.Y - lastY) < 8 && Environment.TickCount - lastAt < 1500) t.Count++;   // two quick clicks are a double-click
            if (what == "key" && System.Text.RegularExpressions.Regex.IsMatch(t.Keys.Trim(), "^[A-Za-z]$") && (t.Type == "menuitem" || t.Type == "menu")) throw new ToolError("Click the menu item instead of using its letter, so it can be checked.");
            if (Guard.Blocked(t.App, t.Title)) throw new ToolError($"{t.App} is off limits: the person has to do this part themselves.");
            if (Win.Elevated(h)) throw new ToolError("That window runs as administrator, and Windows doesn't let this app touch it. Ask the person to do this step.");
            act = null; var label = Say(t);
            switch (what)
            {
                case "click":
                    var btn = Str(s, "button") is var b && b == "" ? "left" : b; var count = Math.Max(1, Math.Min(3, (int)Num(s, "count", 1)));
                    act = () => Through(() => { ui.Point(p.X, p.Y, label, true); Check(ct); lastX = p.X; lastY = p.Y; lastAt = Environment.TickCount; for (var i = 0; i < count; i++) { Win.Press(p.X, p.Y, btn); Thread.Sleep(25); Win.Release(btn); Thread.Sleep(60); } });
                    break;
                case "hover": act = () => ui.Point(p.X, p.Y, label, false); break;
                case "drag":
                    var q = f.Out(Num(s, "to_x"), Num(s, "to_y")); IntPtr h2; ui.Pierce(true); try { h2 = Win.At(q.X, q.Y); } finally { ui.Pierce(false); }
                    if (Win.App(h2) != t.App && !Win.Frame(h, p.X, p.Y)) throw new ToolError("Dragging from one app into another can hand a file or text over. Use the other app's own button instead.");
                    act = () => Through(() => { ui.Point(p.X, p.Y, label, false); Check(ct); Win.Press(p.X, p.Y, "left"); try { for (var i = 1; i <= 14; i++) { Win.Move(p.X + (q.X - p.X) * i / 14, p.Y + (q.Y - p.Y) * i / 14); Thread.Sleep(16); } } finally { Win.Release("left"); } });
                    break;
                case "scroll":
                    if (!at) { Win.GetCursorPos(out var c0); ui.Pierce(true); try { at = Win.At(c0.X, c0.Y) == h; } finally { ui.Pierce(false); } if (at) p = c0; }
                    if (!at) { Win.GetWindowRect(h, out var wr); p = new POINT { X = (wr.L + wr.R) / 2, Y = (wr.T + wr.B) / 2 }; at = true; }   // the wheel goes to whatever is under the pointer
                    var n2 = (int)Num(s, "amount", 3); act = () => Through(() => { if (at) ui.Point(p.X, p.Y, label, false); var side = Str(s, "dir"); for (var i = 0; i < Math.Min(30, Math.Abs(n2)); i++) { Check(ct); Win.Wheel(side == "up" || side == "right" ? 1 : -1, side == "left" || side == "right"); Thread.Sleep(24); } });
                    break;
                case "key":
                    var keys = Keys.Parse(t.Keys) ?? throw new ToolError($"\"{t.Keys}\" is not a key combination."); var times = Math.Max(1, Math.Min(30, (int)Num(s, "count", 1)));
                    act = () => { for (var i = 0; i < times; i++) { Check(ct); Win.Chord(keys); Thread.Sleep(30); } };
                    break;
                case "type":
                    if (t.Text == "" && !Flag(s, "clear")) throw new ToolError("type needs text.");
                    if (t.Password) throw new ToolError("That is a password field. Passwords are typed only by the person: ask them to type it, then continue.");
                    var soft = Guard.Chat(t.App, t.Title) || Guard.Browser(t.App);
                    if (t.Text.Contains("\t") && !t.Tall) throw new ToolError("A tab here would jump to another field. Type one field at a time.");
                    act = () =>
                    {
                        if (at) { Through(() => { ui.Point(p.X, p.Y, label, true); Check(ct); Win.Press(p.X, p.Y, "left"); Thread.Sleep(25); Win.Release("left"); }); Thread.Sleep(130); }
                        if (Eyes.Focused()?.Password == true) throw new ToolError("The focus is in a password field. Ask the person to type it.");
                        if (Flag(s, "clear")) { Win.Chord(new ushort[] { 0x11, 0x41 }); Thread.Sleep(40); Win.Chord(new ushort[] { 0x2E }); Thread.Sleep(40); }
                        Win.Text(t.Text, soft, () => { Check(ct); if (Win.GetForegroundWindow() != h) throw new ToolError("The front window changed while typing, so typing stopped. Look again."); });
                    };
                    break;
                default: throw new ToolError($"Unknown step \"{what}\".");
            }
            return t;
        }

        /// <summary>Titles tick over by themselves: "(3) Inbox", "*Untitled".</summary>
        static string Bare(string t) => System.Text.RegularExpressions.Regex.Replace(t ?? "", @"[\d()\[\]*•●\s]", "");
        void Through(Action a) { ui.Pierce(true); try { a(); Thread.Sleep(40); } finally { ui.Pierce(false); } }

        // ---- permission

        public string Card(Card c) => Ask(c, stop.Token);

        /// <summary>One card at a time, and never over the person's own turn at the controls.</summary>
        string Ask(Card c, CancellationToken ct)
        {
            lock (cards)
            {
                if (taken) WaitHandle.WaitAny(new[] { free, ct.WaitHandle });
                ct.ThrowIfCancellationRequested(); Asking = true;
                try { return ui.Ask(c, ct); } finally { Asking = false; ct.ThrowIfCancellationRequested(); }
            }
        }

        /// <summary>Careful mode asks once per app, like Claude Duet. Terminals and settings ask in every mode. True when a card was shown.</summary>
        bool MayUse(Touch t, CancellationToken ct)
        {
            var broad = Guard.Broad(t.App);
            if (Store.S.Apps.Contains(t.App, StringComparer.OrdinalIgnoreCase)) return false;
            lock (once) if (once.Contains(t.App)) return false;
            if (Store.S.Mode == "auto" && !Guard.Shell(t.App) && !t.App.Equals("systemsettings", StringComparison.OrdinalIgnoreCase)) return false;
            var c = new Card { Title = L($"با «{t.App}» کار کنم؟", $"Use {t.App}?"), Body = broad ? L("این برنامه دسترسی گسترده دارد: می‌تواند فایل‌ها یا تنظیمات رایانه را تغییر دهد.", "This app has wide reach: it can change files or settings on this computer.") : L("بعد از اجازه، در این برنامه کلیک می‌کنم و می‌نویسم. قبل از ارسال، پرداخت و حذف باز هم می‌پرسم.", "Once allowed, I can click and type in it. I still ask before sending, paying or deleting.") };
            c.Add("once", L("برای همین کار", "For this task")); if (!broad) c.Add("always", L("همیشه", "Always")); c.Add("no", L("نه", "No"));
            var r = Ask(c, ct);
            if (r == "always") { Store.S.Apps.Add(t.App); Store.Save(); }
            else if (r == "once") lock (once) once.Add(t.App);
            else throw new ToolError($"The person did not allow using {t.App}. Don't try to reach it another way; ask how they'd like to go on, or finish without it.");
            return true;
        }

        /// <summary>Secret stores are never photographed.</summary>
        void MaySee(CancellationToken ct)
        {
            var h = Win.Target(); var app = h == IntPtr.Zero ? "" : Win.App(h);
            if (Guard.Blocked(app, Win.Title(h))) throw new ToolError($"{app} is in front, and it is never looked at. Ask the person to finish there and put another window in front.");
        }

        string Approve(string risk, Touch t, CancellationToken ct)
        {
            var c = new Card { Danger = true, Title = Title(risk), Body = Say(t) + L("\nبرنامه: ", "\nApp: ") + t.App + (t.Title != "" ? "\n" + Eyes.Cut(t.Title, 80) : "") + (t.Do == "type" ? "\n\n" + t.Text : "") };
            c.Add("once", L("انجام بده", "Do it")); c.Add("no", L("نه", "No"));
            var r = Ask(c, ct);
            if (r != "once") throw new ToolError("The person said no to this step. Leave it undone, don't look for another way to do it, and tell them where things stand.");
            return risk;
        }

        static string Title(string risk)
        {
            switch (risk)
            {
                case "send": return L("ارسال شود؟ برگشت ندارد.", "Send this? It can't be undone.");
                case "pay": return L("پرداخت یا خرید انجام شود؟", "Go ahead with this payment or purchase?");
                case "delete": return L("این تغییر شاید برگشت نداشته باشد. انجام شود؟", "This may not be reversible. Go ahead?");
                case "command": return L("این فرمان اجرا شود؟", "Run this?");
                case "install": return L("نصب شود یا اجازه بدهم؟", "Install or allow this?");
                case "agree": return L("از طرف تو تأیید کنم؟", "Confirm this on your behalf?");
                default: return L("تنظیمات تغییر کند؟", "Change this setting?");
            }
        }

        static string Say(Touch t)
        {
            var n = Eyes.Cut(t.Name != "" && t.Type != "window" && t.Type != "pane" ? t.Name : t.Label, 50);
            switch (t.Do)
            {
                case "click": return n == "" ? L("کلیک", "Click") : L($"کلیک روی «{n}»", $"Click \"{n}\"");
                case "hover": return L("نشان دادن ", "Point at ") + n;
                case "type": return L("نوشتن: ", "Type: ") + Eyes.Cut(t.Text, 60);
                case "key": return L("کلید ", "Press ") + t.Keys + (n != "" && t.Keys.ToLowerInvariant().Contains("enter") ? L($" روی «{n}»", $" on \"{n}\"") : "");
                case "scroll": return L("پیمایش صفحه", "Scroll");
                case "drag": return L("کشیدن ", "Drag ") + n;
                default: return t.Do;
            }
        }

        // ---- opening things

        void Open(string what, CancellationToken ct)
        {
            if (what.Trim() == "") throw new ToolError("open needs what.");
            var u = Guard.Web(what);
            if (u != null)
            {
                Site(u, ct); Check(ct); ui.Step(L("باز کردن ", "Open ") + u.Host); Launch.Start(u.AbsoluteUri); Arrive(ct); return;
            }
            var path = Environment.ExpandEnvironmentVariables(what.Trim().Trim('"'));
            if (Path.IsPathRooted(path))
            {
                if (path.StartsWith("\\\\") || path.StartsWith("//")) throw new ToolError("Network paths are not opened.");
                if (Guard.Private(path)) throw new ToolError("That place holds keys, sign-ins or app data and is never opened.");
                if (!File.Exists(path) && !Directory.Exists(path)) throw new ToolError("There is nothing at that path.");
                var t = new Touch { Do = "open", App = "explorer", What = path, Name = path }; if (Guard.Risk(t) is var r && r != null) { Approve(r, new Touch { Do = L("باز کردن ", "Open ") + path, App = "Windows" }, ct); }
                Check(ct); ui.Step(L("باز کردن ", "Open ") + Path.GetFileName(path)); Launch.Start(path); Arrive(ct); return;
            }
            var app = Launch.Find(what) ?? throw new ToolError($"No installed app matches \"{what}\". Try its English name, or look in the Start menu.");
            Check(ct); ui.Step(L("باز کردن ", "Open ") + app.Key); Launch.Start(app.Value); Arrive(ct);
        }

        /// <summary>A web address can carry data out, so careful mode asks once per site.</summary>
        public void Site(Uri u, CancellationToken? tok = null)
        {
            var ct = tok ?? stop.Token; var host = u.Host.ToLowerInvariant(); if (host.StartsWith("www.")) host = host.Substring(4);
            if (Store.S.Sites.Contains(host)) return; lock (once) if (once.Contains("site:" + host)) return;
            if (Store.S.Mode == "auto" && u.ToString().Length < 180) return;
            var r = Ask(new Card { Title = L($"سایت {host} باز شود؟", $"Open {host}?"), Body = Eyes.Cut(u.AbsoluteUri, 300) }.Add("once", L("برای همین کار", "For this task")).Add("always", L("همیشه", "Always")).Add("no", L("نه", "No")), ct);
            if (r == "always") { Store.S.Sites.Add(host); Store.Save(); } else if (r == "once") lock (once) once.Add("site:" + host); else throw new ToolError($"The person did not allow opening {host}.");
        }

        void Arrive(CancellationToken ct)
        {
            var was = Win.GetForegroundWindow();
            for (var i = 0; i < 24 && (Win.GetForegroundWindow() == was || Win.IsOwn(Win.GetForegroundWindow())); i++) ct.WaitHandle.WaitOne(150);
            ct.WaitHandle.WaitOne(300);
        }

        void Focus(string what, CancellationToken ct)
        {
            var w = Win.Windows().FirstOrDefault(h => Win.Title(h).IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0 || Win.App(h).Equals(what, StringComparison.OrdinalIgnoreCase));
            if (w == IntPtr.Zero) throw new ToolError($"No open window matches \"{what}\".");
            ui.Step(L("رفتن به ", "Switch to ") + Eyes.Cut(Win.Title(w), 40));
            if (!Win.Front(w)) throw new ToolError("Windows did not let that window come to the front. Click it in the taskbar.");
            ct.WaitHandle.WaitOne(150);
        }

        // ---- helpers

        static object[] Result(string text, byte[] img)
        {
            var l = new List<object> { new Dictionary<string, object> { ["type"] = "text", ["text"] = text } };
            if (img != null) l.Add(new Dictionary<string, object> { ["type"] = "image", ["mimeType"] = "image/jpeg", ["data"] = Convert.ToBase64String(img) });
            return l.ToArray();
        }
        public static string Str(IDictionary<string, object> a, string k) => a.TryGetValue(k, out var v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : "";
        static double Num(IDictionary<string, object> a, string k, double d = double.NaN)
        {
            if (a.TryGetValue(k, out var v) && v != null && double.TryParse(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n)) return n;
            return double.IsNaN(d) ? throw new ToolError($"The step needs a number for {k}.") : d;
        }
        static bool Flag(IDictionary<string, object> a, string k) => a.TryGetValue(k, out var v) && v is bool b && b;
    }
}
