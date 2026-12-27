using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Chatr
{
    /// <summary>Wires the panel, the hands and Claude together.</summary>
    public class App : Application, IHost
    {
        public static App Me; Panel panel; Hands hands; Server server; Brain brain; Sprite sprite; Ring ring; string next; string usage = ""; bool ready, hot, gone; System.Windows.Forms.NotifyIcon tray; System.Speech.Synthesis.SpeechSynthesizer voice; string last = "";
        static string L(string fa, string en) => Store.L(fa, en);
        public bool Voices { get; private set; }

        [STAThread]
        static void Main(string[] args)
        {
            Win.SetErrorMode(1);   // an empty drive answers with an error, not with a box that blocks the run
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ChatrShow", out var first))
            {
                if (!first) { show.Set(); return; }
                System.Windows.Media.RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;   // small see-through windows: steadier than the graphics driver
                Store.Load(); Me = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Me.DispatcherUnhandledException += (_, e) => { Log.Add("ui", e.Exception.ToString()); e.Handled = true; Me.panel?.Bad(L("مشکلی پیش آمد: ", "Something went wrong: ") + e.Exception.Message); };
                ThreadPool.RegisterWaitForSingleObject(show, (_, __) => Me.Dispatcher.BeginInvoke(new Action(() => Me.panel?.Come())), null, -1, false);
                Me.Startup += (_, __) => Me.Open(args.Contains("--quiet")); Me.Run();
            }
        }

        void Open(bool quiet)
        {
            panel = new Panel { Submit = Submit, Stop = Stop, Fresh = Fresh, Quit = Quit, RunRoutine = r => Submit(r.Prompt) };
            sprite = new Sprite(); ring = new Ring(); hands = new Hands(this); server = new Server(hands, new Permit(hands, this)); Hook();
            panel.Closed += (_, __) => Quit();
            panel.Show(); if (quiet) panel.Fold(true);
            if (!panel.Excluded) Eyes.Hide = on => Dispatcher.Invoke(() => { panel.Opacity = on ? 0 : 1; if (on) { sprite.Hide(); Dispatcher.Invoke(() => { }, DispatcherPriority.Render); Thread.Sleep(40); } });
            if (!Win.Watch(OnMouse, OnKey)) panel.Bad(L("ویندوز اجازه نداد کلیک و کلیدهای تو را ببینم؛ برای توقف، دکمهٔ «توقف» را بزن.", "Windows didn't let me notice your mouse and keyboard; use the Stop button to stop."));
            hot = Win.RegisterHotKey(panel.H, 1, 0x4000 | 1 | 2, 0x20); HwndSource.FromHwnd(panel.H).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m == 0x312) { panel.Come(); done = true; } return IntPtr.Zero; });
            tray = new System.Windows.Forms.NotifyIcon { Text = "Chatr", Visible = true, Icon = new System.Drawing.Icon(GetResourceStream(new Uri("pack://application:,,,/chatr.ico")).Stream) }; tray.MouseClick += (_, __) => panel.Come();
            try { voice = new System.Speech.Synthesis.SpeechSynthesizer(); Voices = voice.GetInstalledVoices().Any(v => v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName == Store.S.Lang); } catch { }
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; var n = 0;
            t.Tick += (_, __) => { var h = Win.GetForegroundWindow(); if (h != IntPtr.Zero && !Win.IsOwn(h) && Win.Class(h) != "Shell_TrayWnd") Win.LastApp = h; if (++n % 50 == 0) Due(); }; t.Start();
            Hello();
        }

        // ---- first run: consent, then Claude Code

        void Hello()
        {
            panel.Clear(); panel.State(false, "");
            if (!Store.S.Agreed)
            {
                panel.Bad(""); panel.Clear();
                panel.Said(L("من چترم. بگو چه کار کنم تا جلوی چشمت روی همین رایانه انجامش بدهم. هر وقت کلیک کنی یا کلیدی بزنی، کنترل دست تو می‌شود؛ Esc هم کار را همان‌جا متوقف می‌کند.", "I'm Chatr. Tell me what to do and I'll do it on this computer while you watch. Click or press a key at any time and you have control; Esc stops the task there and then."), true);
                Pick(new Card { Title = L("قبل از شروع", "Before we start"), Body = L("هنگام کار از صفحه عکس می‌گیرم. Claude Code این عکس‌ها، نام پنجره‌های باز و نوشته‌های پنجرهٔ جلو را با حساب خودت برای Anthropic می‌فرستد. پنجره‌های محرمانه را قبلش ببند. ممکن است اشتباه کنم، و متن‌های روی صفحه ممکن است بخواهند گولم بزنند.\n\nچقدر بپرسم؟", "While working I take pictures of the screen. Claude Code sends them, the names of open windows and the text in the front window to Anthropic under your own account. Close anything confidential first. I can make mistakes, and text on screen can try to mislead me.\n\nHow much should I ask?") }
                    .Add("ask", L("برای هر برنامه یک بار بپرس", "Ask once per app")).Add("auto", L("خودکار؛ فقط کارهای مهم را بپرس", "Automatic; ask only for what matters")), r => { Store.S.Agreed = true; Store.S.Mode = r; Store.Save(); panel.Modes(); Account(); });
                return;
            }
            Account();
        }
        void Pick(Card c, Action<string> then) => panel.ShowCard(c, r => { panel.ShowCard(null, null); then(r); });

        void Account()
        {
            panel.State(false, L("بررسی Claude Code…", "Checking Claude Code…"));
            Task.Run(() => Brain.SignedIn()).ContinueWith(t => Dispatcher.Invoke(() =>
            {
                if (brain.Busy) return; panel.State(false, "");
                if (t.Result == null) Pick(new Card { Title = L("Claude Code نصب نیست", "Claude Code isn't installed"), Body = L("مغز چتر، Claude Code رسمی است که با اشتراک خودت کار می‌کند. اگر بزنی «نصب»، نصب‌کنندهٔ رسمی Anthropic در یک پنجرهٔ PowerShell اجرا می‌شود:\nirm https://claude.ai/install.ps1 | iex", "Chatr's brain is the official Claude Code, running on your own plan. Install runs Anthropic's official installer in a PowerShell window:\nirm https://claude.ai/install.ps1 | iex") }.Add("yes", L("نصب", "Install")).Add("again", L("نصب کردم", "It's installed")), r => { if (r == "yes") Terminal("irm https://claude.ai/install.ps1 | iex"); Later(L("بعد از پایان نصب بزن:", "When it has finished, press:")); });
                else if (t.Result == false) SignIn();
                else
                {
                    ready = true; panel.State(false, usage);
                    if (panel.Log.Children.Count == 0) panel.Said(L("آماده‌ام. مثلاً: «در نوت‌پد یک نامهٔ مرخصی یک‌روزه بنویس».", "Ready. For example: \"Write a one-day leave request in Notepad.\"") + (hot ? L(" با Ctrl+Alt+Space از هر جا صدایم کن.", " Press Ctrl+Alt+Space from anywhere to reach me.") : ""), true);
                    if (next != null) { var n = next; next = null; Begin(n); }
                }
            }));
        }
        void SignIn() => Pick(new Card { Title = L("یک بار وارد حساب Claude خودت شو", "Sign in to your Claude account once"), Body = L("ورود در پنجرهٔ خود Claude Code و مرورگر انجام می‌شود. چتر رمز یا نشانهٔ ورودت را نمی‌بیند و ذخیره نمی‌کند.", "You sign in through Claude Code's own window and your browser. Chatr never sees or stores your password or sign-in.") }.Add("yes", L("ورود", "Sign in")).Add("again", L("وارد شدم", "I'm signed in")), r => { if (r == "yes") { Terminal("& '" + (Brain.Path_() ?? "claude").Replace("'", "''") + "' auth login"); Later(L("بعد از ورود بزن:", "When you've signed in, press:")); } else Account(); });
        void Later(string t) => Pick(new Card { Title = t }.Add("yes", L("ادامه", "Continue")), _ => Account());
        static void Terminal(string cmd) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoExit -NoProfile -ExecutionPolicy Bypass -Command \"" + cmd.Replace("\"", "\\\"") + "\"") { UseShellExecute = true }); } catch (Exception e) { Log.Add("terminal", e.Message); } }

        void Hook()
        {
            brain = new Brain(server);
            brain.Said = (t, end) => { if (end) last = t; Dispatcher.BeginInvoke(new Action(() => panel.Said(t, end))); };
            brain.Usage = (p, reset) => { usage = L($"{p}٪ سقف مصرف شده، نو شدن {reset:HH:mm}", $"{p}% used, resets {reset:HH:mm}"); };
            brain.SignIn = () => ready = false;
            brain.Done = e => Dispatcher.BeginInvoke(new Action(() =>
            {
                hands.End(); sprite.Hide(); ring.Hide(); panel.ShowCard(null, null); if (e != "") panel.Bad(e); panel.State(false, usage);
                if (!ready && e != "") { SignIn(); return; }
                if (next != null) { var n = next; next = null; Begin(n); return; }
                if (e == "" && Store.S.Speak && last != "") Speak(last);
            }));
        }
        void Speak(string t) { try { var fa = t.Any(c => c >= 0x600 && c <= 0x6FF); var v = voice.GetInstalledVoices().FirstOrDefault(x => x.Enabled && x.VoiceInfo.Culture.TwoLetterISOLanguageName == (fa ? "fa" : "en")); if (v == null) return; voice.SelectVoice(v.VoiceInfo.Name); voice.SpeakAsyncCancelAll(); voice.SpeakAsync(t); } catch (Exception e) { Log.Add("voice", e.Message); } }

        // ---- the person's words

        void Submit(string text)
        {
            panel.Me(text); try { voice?.SpeakAsyncCancelAll(); } catch { }
            if (brain.Busy) { next = text; hands.Stop(); panel.State(true, L("در حال کار…", "Working…")); Task.Run(() => brain.Interrupt()); return; }   // a correction wins over the current step
            var app = Launch.Wanted(text);   // "open X" is instant and uses none of the plan
            if (app != null && !panel.Teach && Launch.Find(app) is var f && f != null) { try { Launch.Start(f.Value.Value); panel.Step(L("باز کردن ", "Open ") + f.Value.Key, null); } catch (ToolError e) { panel.Bad(e.Message); } return; }
            Begin(text);
        }
        void Begin(string text)
        {
            if (!ready) { next = text; if (Store.S.Agreed) Account(); return; }   // kept until consent and sign-in are done
            brain.Busy = true; last = ""; hands.Begin(panel.Teach); var ct = hands.Token; panel.State(true, L("در حال کار…", "Working…")); var teach = panel.Teach;
            Task.Run(() => { try { brain.Say(text, teach, ct); } catch (Exception e) { Log.Add("say", e.ToString()); brain.Busy = false; brain.Done(e is System.IO.FileNotFoundException ? L("Claude Code پیدا نشد.", "Claude Code was not found.") : e.Message); } });
        }
        void Stop() { next = null; hands.Stop(); panel.State(true, L("می‌ایستم…", "Stopping…")); if (brain.Busy) Task.Run(() => brain.Interrupt()); else brain.Done(""); }
        void Fresh() { next = null; hands.Stop(); Task.Run(() => brain.Reset()).ContinueWith(_ => Dispatcher.Invoke(() => { sprite.Hide(); ring.Hide(); Paused(false); Hello(); })); }
        public void Restart() { brain.Stale = true; }   // a changed setting applies from the next request
        void Quit() { if (gone) return; gone = true; hands.Stop(); brain.Reset(); server.Close(); tray.Visible = false; tray.Dispose(); Shutdown(); }

        void Due()
        {
            var h = Win.GetForegroundWindow(); if (!ready || brain.Busy || panel.Teach || panel.Input.Text != "" || h == IntPtr.Zero || Guard.Blocked(Win.App(h))) return;   // locked or occupied: it stays due
            var day = DateTime.Now.ToString("yyyy-MM-dd"); var now = DateTime.Now.ToString("HH:mm");
            var r = Store.S.Routines.FirstOrDefault(x => x.Time != "" && x.Last != day && string.CompareOrdinal(x.Time, now) <= 0); if (r == null) return;
            r.Last = day; Store.Save(); Submit(r.Prompt);
        }

        // ---- the person's hand

        int mx, my, far, since;
        void OnMouse(int x, int y, bool press, bool down)
        {
            if (press) { if (down) hands.Clicked(x, y); if (!panel.Box.Has(x, y)) hands.Take(); return; }
            if (!hands.Moving) { mx = x; my = y; far = 0; return; }
            var now = Environment.TickCount; if (now - since > 500) { far = 0; since = now; mx = x; my = y; }
            far += Math.Abs(x - mx) + Math.Abs(y - my); mx = x; my = y; if (far > 70 && !panel.Box.Has(x, y)) hands.Take();
        }
        bool OnKey(uint vk)
        {
            if (!hands.Active) return false;
            if (vk == 0x1B) { Dispatcher.BeginInvoke(new Action(Stop)); return true; }
            if (vk >= 0x10 && vk <= 0x12 || vk >= 0xA0 && vk <= 0xB7 || vk == 0x5B || vk == 0x5C || vk == 0x14 || Win.GetForegroundWindow() == panel.H) return false;
            hands.Take(); return false;
        }

        // ---- IHost

        public string Ask(Card c, CancellationToken ct)
        {
            var got = new TaskCompletionSource<string>();
            using (ct.Register(() => got.TrySetResult("")))
            {
                Dispatcher.Invoke(() => { sprite.Hide(); panel.State(true, L("منتظر تو هستم", "Waiting for you")); panel.ShowCard(c, r => got.TrySetResult(r)); System.Media.SystemSounds.Asterisk.Play(); });
                var a = got.Task.Result; Dispatcher.Invoke(() => { panel.ShowCard(null, null); if (!ct.IsCancellationRequested) panel.State(true, L("در حال کار…", "Working…")); }); Thread.Sleep(60); return a;
            }
        }
        public void Step(string t, Action undo = null) => Dispatcher.BeginInvoke(new Action(() => panel.Step(t, undo)));
        public bool Writing => brain.Busy && Win.GetForegroundWindow() == panel.H && Dispatcher.Invoke(() => panel.Writing);
        public void Waiting(bool on) => Dispatcher.BeginInvoke(new Action(() => { if (brain.Busy) panel.State(true, on ? L("منتظرم حرفت را بفرستی", "Waiting for you to finish writing") : L("در حال کار…", "Working…")); }));
        public void Pierce(bool on) => Dispatcher.Invoke(() => panel.Pierce(on));
        public void Ring(RECT r, string label) => Dispatcher.Invoke(() => { ring.Around(r); if (r.W <= 0) { sprite.Hide(); panel.ShowCard(null, null); } else { panel.ShowCard(new Card { Title = label }.Add("done", L("انجامش دادم", "Done")), _ => hands.Did()); sprite.Label(label); sprite.Ride((r.L + r.R) / 2, r.T - 6); } });
        public void Paused(bool on) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!on) { panel.ShowCard(null, null); return; }
            sprite.Hide(); panel.State(true, L("کنترل دست توست", "You have control"));
            panel.ShowCard(new Card { Title = L("کنترل دست توست", "You have control"), Body = L("هر کاری خواستی بکن. تا نگویی، دست نمی‌زنم.", "Do what you need. I won't touch anything until you say so.") }.Add("yes", L("ادامه بده", "Carry on")).Add("no", L("همین‌جا متوقف شو", "Stop here")), r => { if (r == "yes") { panel.State(true, L("در حال کار…", "Working…")); hands.Give(); } else { panel.ShowCard(null, null); Stop(); } });
        }));

        public void Point(int x, int y, string label, bool press)
        {
            Win.GetCursorPos(out var a); var d = Math.Sqrt(Math.Pow(x - a.X, 2) + Math.Pow(y - a.Y, 2)); var n = (int)Math.Max(6, Math.Min(26, d / 34));
            Dispatcher.Invoke(() => { sprite.Label(label); sprite.Ride(a.X, a.Y); });
            for (var i = 1; i <= n; i++)
            {
                var k = i / (double)n; k = 1 - Math.Pow(1 - k, 3); var px = i == n ? x : (int)(a.X + (x - a.X) * k); var py = i == n ? y : (int)(a.Y + (y - a.Y) * k);
                if (!hands.Active || hands.Taken) return;
                Win.Move(px, py); Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() => sprite.Ride(px, py))); Thread.Sleep(12);
            }
            if (press) Thread.Sleep(70);
        }
    }
}
