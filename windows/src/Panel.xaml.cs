using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Chatr
{
    public partial class Panel : Window
    {
        public static string L(string fa, string en) => Store.L(fa, en);
        public static readonly FontFamily Text = new FontFamily(new Uri("pack://application:,,,/"), "./fonts/#Vazirmatn, Segoe UI"), Head = new FontFamily(new Uri("pack://application:,,,/"), "./fonts/#Lalezar, Segoe UI");
        public Action<string> Submit = _ => { }; public Action Stop = () => { }, Fresh = () => { }, Quit = () => { }, Resume = () => { };
        public Action<Routine> RunRoutine = _ => { };
        public RECT Box; public bool Excluded; public IntPtr H;
        bool busy, folded, settings; TextBlock talk; double bottom = double.NaN; public bool Teach;

        public Panel()
        {
            Paint(Application.Current.Resources); InitializeComponent(); FontFamily = Text; Brand.FontFamily = Head;
            foreach (var w in new FrameworkElement[] { Bar, Canopy }) w.PreviewMouseLeftButtonDown += Drag;
            Canopy.Click += (_, __) => Fold(!folded);
            Send.Click += (_, __) => { if (busy && Input.Text.Trim() == "") Stop(); else Go(); };
            // which of our boxes the person is writing in, so that the hands can wait for them
            PreviewMouseDown += (_, e) => { wrote = Up<TextBox>(e.OriginalSource as DependencyObject); wroteAt = Environment.TickCount; };
            PreviewKeyDown += (_, __) => { if (Keyboard.FocusedElement is TextBox b) { wrote = b; wroteAt = Environment.TickCount; } };
            Deactivated += (_, __) => wrote = null;
            Mic.Click += (_, __) => { Come(); Win.Chord(new ushort[] { 0x5B, 0x48 }); };   // Windows' own voice typing
            Input.TextChanged += (_, __) => { Hint.Visibility = Input.Text == "" ? Visibility.Visible : Visibility.Collapsed; Buttons(); };
            Input.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; Go(); } };
            SourceInitialized += (_, __) =>
            {
                H = new WindowInteropHelper(this).Handle; lock (Win.Own) Win.Own.Add(H);
                Excluded = Environment.OSVersion.Version.Build >= 19041 && Win.SetWindowDisplayAffinity(H, 0x11);
                HwndSource.FromHwnd(H).AddHook(Hook);
            };
            SizeChanged += (_, __) => { if (!double.IsNaN(bottom)) Top = bottom - ActualHeight; Mark(); };
            LocationChanged += (_, __) => Mark();
            Loaded += (_, __) => Place(); Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, __) => Dispatcher.BeginInvoke(new Action(Place));
            Words();
        }

        /// <summary>Bottom corner of the main screen; again whenever the screens change, so a card is never left outside them.</summary>
        void Place()
        {
            var a = SystemParameters.WorkArea; Scroll.MaxHeight = Math.Max(100, Math.Min(330, a.Height - 560)); Left = a.Right - Width - 18; bottom = a.Bottom - 14; Top = bottom - ActualHeight; Mark();
        }

        // Clicking a button here must not take the focus away from the app being worked in; clicking a text box should.
        IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done)
        {
            if (m != 0x21 || Win.GetForegroundWindow() == H) return IntPtr.Zero;
            Win.GetCursorPos(out var c); if (InputHitTest(PointFromScreen(new Point(c.X, c.Y))) is DependencyObject d && Up<TextBox>(d) != null) return IntPtr.Zero;
            done = true; return (IntPtr)3;
        }
        void Mark() { if (H != IntPtr.Zero && Win.GetWindowRect(H, out var r)) { if (folded) { var c = (r.L + r.R) / 2; var k = r.W * 98 / 404; r.L = c - k; r.R = c + k; } Box = r; } }
        public void Pierce(bool on) { var s = Win.GetWindowLong(H, -20); Win.SetWindowLong(H, -20, on ? s | 0x20 : s & ~0x20); }

        void Drag(object s, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject d && Up<Button>(d) is var b && b != null && b != Canopy) return;
            var x = Left; var y = Top; try { DragMove(); } catch (InvalidOperationException) { }
            if (Math.Abs(Left - x) + Math.Abs(Top - y) > 3) { bottom = Top + ActualHeight; e.Handled = true; } else if (s == Canopy) { e.Handled = true; Fold(!folded); }
        }
        static T Up<T>(DependencyObject d) where T : class { while (d != null && !(d is T)) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); return d as T; }

        public void Come() { if (folded) Fold(false); Show(); Activate(); if (Ask.Content is FrameworkElement f && f.Tag is Button b) b.Focus(); else { Input.Focus(); wrote = Input; wroteAt = Environment.TickCount; } }
        TextBox wrote; int wroteAt;
        /// <summary>True from the first click into a box: a draft holds until it is sent or cleared, anything else for 20 seconds.</summary>
        public bool Writing => wrote != null && wrote.IsFocused && wrote.IsVisible && (wrote == Input && Input.Text.Trim() != "" || Environment.TickCount - wroteAt < 20000);
        public void Fold(bool on) { folded = on; Body.Visibility = on ? Visibility.Collapsed : Visibility.Visible; Tip(Canopy, on ? L("باز کردن چتر", "Open Chatr") : L("جمع کردن چتر", "Fold Chatr")); Dispatcher.BeginInvoke(new Action(Mark), System.Windows.Threading.DispatcherPriority.Loaded); }

        // ---- look

        static Brush C(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }
        public static void Paint(ResourceDictionary r)
        {
            var dark = false; try { dark = (int)(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) ?? 1) == 0; } catch { }
            void S(string k, string light, string night) => r[k] = C(dark ? night : light);
            S("Ink", "#0c2236", "#eaf4fc"); S("Soft", "#40566a", "#a9c0d2"); S("Win", "#ffffff", "#10273a"); S("Bar", "#e6f2fa", "#183750"); S("Line", "#b3cbdc", "#2b4d68"); S("Red", "#cf2f12", "#ff7a59"); S("OnRed", "#ffffff", "#2a0b03"); S("Cloth", "#ffffff", "#dcebf5"); S("Sky", "#a9d8f5", "#1f4563");
            if (!r.MergedDictionaries.Any()) r.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Chatr;component/src/theme.xaml") });
        }
        public Brush B(string k) => (Brush)FindResource(k);
        static void Tip(FrameworkElement e, string t) { e.ToolTip = t; AutomationProperties.SetName(e, t); }
        FrameworkElement Glyph(string d) => new Path { Data = Geometry.Parse(d), Stroke = B("Ink"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = 24, Height = 24, FlowDirection = FlowDirection.LeftToRight };
        public Button Btn(string text, Action a, bool go = false, double margin = 6) { var b = new Button { Content = text, Margin = new Thickness(0, 0, margin, 6), Style = (Style)FindResource(go ? "Go" : "Plain") }; b.Click += (_, __) => a(); return b; }
        public TextBlock T(string s, double size = 15, string color = "Ink", bool bold = false) => new TextBlock { Text = s, FontSize = size, Foreground = B(color), TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, LineHeight = size * 1.62 };

        public void Words()
        {
            FlowDirection = Store.S.Lang == "en" ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
            Brand.Text = L("چتر", "Chatr"); Hint.Text = L("بگو چه کار کنم…", "Tell me what to do…"); AutomationProperties.SetName(Input, L("درخواست", "Request"));
            Mic.Content = Glyph("M12,3 a3,3 0 0 0 -3,3 v5 a3,3 0 0 0 6,0 V6 a3,3 0 0 0 -3,-3z M5,11 a7,7 0 0 0 14,0 M12,18 v3"); Tip(Mic, L("گفتن با صدا (تایپ صوتی ویندوز)", "Speak (Windows voice typing)"));
            Mic.Visibility = Store.S.Lang == "en" ? Visibility.Visible : Visibility.Collapsed;   // Windows voice typing has no Persian
            Tools.Children.Clear();
            void I(string d, string tip, Action a) { var b = new Button { Style = (Style)FindResource("Icon"), Content = Glyph(d) }; Tip(b, tip); b.Click += (_, __) => a(); Tools.Children.Add(b); }
            I("M12,5 v14 M5,12 h14", L("گفت‌وگوی تازه", "New conversation"), () => { Prefs(false); Fresh(); });
            I("M4,7 h9 M17,7 h3 M4,17 h3 M11,17 h9 M15,4.5 a2.5,2.5 0 1 0 .01,0z M9,14.5 a2.5,2.5 0 1 0 .01,0z", L("تنظیمات", "Settings"), () => Prefs(!settings));
            I("M6,6 L18,18 M18,6 L6,18", L("بستن برنامه", "Close the app"), () => Quit());
            Fold(folded); Buttons(); Modes();
        }

        void Buttons() { var stop = busy && Input.Text.Trim() == ""; Send.Content = stop ? L("توقف", "Stop") : busy ? L("اصلاح کن", "Correct") : L("برو", "Go"); Send.IsEnabled = stop || Input.Text.Trim() != ""; }

        public void Modes()
        {
            Chips.Children.Clear();
            void M(string text, string tip, bool on, Action a)
            {
                var b = Btn((on ? "✓ " : "") + text, () => { a(); Modes(); }); b.MinHeight = 34; b.FontSize = 13; b.Padding = new Thickness(11, 0, 11, 0); b.Margin = new Thickness(0, 0, 6, 0); b.ToolTip = tip; b.IsEnabled = !busy;
                if (on) { b.Background = B("Ink"); b.Foreground = B("Win"); b.BorderBrush = B("Ink"); } Chips.Children.Add(b);
            }
            M(L("با اجازه", "Ask per app"), L("برای هر برنامه یک بار می‌پرسم", "I ask once for each app"), Store.S.Mode != "auto" && !Teach, () => { Teach = false; Store.S.Mode = "ask"; Store.Save(); });
            M(L("خودکار", "Automatic"), L("فقط قبل از ارسال، پرداخت، حذف و اجرای فرمان می‌پرسم", "I only ask before sending, paying, deleting or running commands"), Store.S.Mode == "auto" && !Teach, () => { Teach = false; Store.S.Mode = "auto"; Store.Save(); });
            M(L("یادم بده", "Teach me"), L("نشان می‌دهم؛ خودت انجام می‌دهی", "I point; you do it"), Teach, () => Teach = !Teach);
        }

        // ---- the cord: what was said and done

        /// <summary>Settings take the conversation's place for a while; the conversation is kept.</summary>
        public void Prefs(bool on)
        {
            settings = on; if (!on) { Scroll.Content = Log; Scroll.ScrollToEnd(); return; }
            var s = new StackPanel(); Scroll.Content = s; new SettingsView(this).Show(s); Scroll.ScrollToTop();
        }
        public void Clear() { Prefs(false); Log.Children.Clear(); talk = null; }
        void Go() { var t = Input.Text.Trim(); if (t == "") return; Prefs(false); Input.Text = ""; wrote = null; Submit(t); }
        /// <summary>English sentences read left to right even in the Persian panel, and the other way round.</summary>
        static void Way(TextBlock b) { var c = b.Text.FirstOrDefault(char.IsLetter); if (c != 0) b.FlowDirection = c >= 0x590 && c <= 0x8FF || c >= 0xFB1D && c <= 0xFEFC ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; }
        void Put(FrameworkElement e) { Log.Children.Add(e); while (Log.Children.Count > 250) Log.Children.RemoveAt(0); Down(); }
        void Down() { if (!settings) Scroll.ScrollToEnd(); }

        public void Me(string t) { talk = null; Put(new Border { Background = B("Sky"), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 6, 12, 7), Margin = new Thickness(0, 8, 0, 6), HorizontalAlignment = HorizontalAlignment.Left, Child = Say(t) }); }
        public void Said(string t, bool end) { if (talk == null) { talk = T(""); talk.Margin = new Thickness(0, 4, 0, 4); Put(talk); } talk.Text = t.Trim(); Way(talk); if (end) talk = null; Down(); }
        TextBlock Say(string t) { var b = T(t); Way(b); return b; }
        public void Bad(string t) { talk = null; var x = T(t, 14, "Red"); x.Margin = new Thickness(0, 4, 0, 4); Put(x); }

        /// <summary>One knot on the cord per step.</summary>
        public void Step(string text, Action undo)
        {
            talk = null; var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new Rectangle { Width = 2, Fill = B("Ink"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6, 0, 0, 0) });
            g.Children.Add(new Ellipse { Width = 12, Height = 12, Fill = B("Win"), Stroke = B("Ink"), StrokeThickness = 2.5, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1, 8, 0, 0), VerticalAlignment = VerticalAlignment.Top });
            var t = T(text, 14, "Soft"); t.Margin = new Thickness(0, 3, 0, 3); Grid.SetColumn(t, 1); g.Children.Add(t);
            if (undo != null)
            {
                Button b = null; b = Btn(L("برگردان", "Undo"), () => { try { undo(); b.IsEnabled = false; b.Content = L("برگشت", "Undone"); } catch (Exception e) { Bad(e.Message); } }, false, 0); b.MinHeight = 30; b.Margin = new Thickness(6, 2, 0, 2); Grid.SetColumn(b, 2); g.Children.Add(b);
            }
            Put(g);
        }

        public void State(bool on, string text)
        {
            if (busy != on) { busy = on; wrote = null; Modes(); Sailing(on); } Status.Text = text; Buttons();
        }
        void Sailing(bool on)
        {
            Sway.BeginAnimation(RotateTransform.AngleProperty, on && SystemParameters.ClientAreaAnimation ? new DoubleAnimation(-2.2, 2.2, TimeSpan.FromSeconds(1.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } } : null);
        }

        public void ShowCard(Card c, Action<string> pick)
        {
            if (c == null) { Ask.Content = null; return; }
            if (folded) Fold(false); Show();
            var s = new StackPanel(); var title = T(c.Title, 16, "Ink", true); s.Children.Add(title);
            if (c.Body != "") s.Children.Add(new ScrollViewer { MaxHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 4, 0, 0), Content = T(c.Body, 14, "Soft") });
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, -6) }; Button last = null;
            foreach (var k in c.Choices) { var key = k.Key; last = Btn(k.Value, () => pick(key), !c.Danger && (k.Key == "once" || k.Key == "yes")); row.Children.Add(last); }
            s.Children.Add(row);
            Ask.Content = new Border { Tag = last, BorderBrush = B(c.Danger ? "Red" : "Ink"), BorderThickness = new Thickness(2.5), CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 9, 13, 11), Margin = new Thickness(0, 8, 0, 0), Child = s };
            AutomationProperties.SetName(title, c.Title + ". " + c.Body); AutomationProperties.SetLiveSetting(title, AutomationLiveSetting.Assertive);
            Dispatcher.BeginInvoke(new Action(() => System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(title)?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged)), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }
}
