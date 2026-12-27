using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Chatr
{
    /// <summary>Settings, permissions already given, and routines, shown in the panel itself.</summary>
    class SettingsView
    {
        readonly Panel p; StackPanel to; TextBox rules, name, time, what;   // kept across redraws, so half-typed text survives
        public SettingsView(Panel x) { p = x; }
        static string L(string fa, string en) => Store.L(fa, en);
        const string Run = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";

        void Head(string t) { var h = p.T(t, 15, "Ink", true); h.Margin = new Thickness(0, 12, 0, 4); to.Children.Add(h); }
        void Pick(string title, Func<string> now, Action<string> set, params string[] kv)
        {
            Head(title); var w = new WrapPanel();
            for (var i = 0; i < kv.Length; i += 2) { var k = kv[i]; var b = p.Btn((now() == k ? "✓ " : "") + kv[i + 1], () => { set(k); Store.Save(); Show(to); }); b.MinHeight = 36; if (now() == k) { b.Background = p.B("Ink"); b.Foreground = p.B("Win"); } w.Children.Add(b); }
            to.Children.Add(w);
        }
        void Names(string title, List<string> l)
        {
            if (l.Count == 0) return; Head(title); var w = new WrapPanel();
            foreach (var x in l.ToList()) { var b = p.Btn(x + "  ×", () => { l.Remove(x); Store.Save(); Show(to); }); b.MinHeight = 34; AutomationProperties.SetName(b, L("پس گرفتن اجازهٔ ", "Remove ") + x); w.Children.Add(b); }
            to.Children.Add(w);
        }
        TextBox Box(string name, string text, double h = 40) { var b = new TextBox { Text = text, Style = (Style)p.FindResource("Box"), MinHeight = h, Margin = new Thickness(0, 0, 0, 6), TextWrapping = h > 50 ? TextWrapping.Wrap : TextWrapping.NoWrap, AcceptsReturn = h > 50, FontSize = 14 }; AutomationProperties.SetName(b, name); return b; }

        void Field(string label, TextBox b) { var t = p.T(label, 13, "Soft"); to.Children.Add(t); to.Children.Add(b); }

        public void Show(StackPanel where)
        {
            to = where; to.Children.Clear(); var s = Store.S; to.Children.Add(p.Btn(L("برگشت به گفت‌وگو", "Back to the conversation"), () => p.Prefs(false)));
            Pick(L("زبان", "Language"), () => s.Lang, v => { s.Lang = v; p.Words(); }, "fa", "فارسی", "en", "English");
            Pick(L("مدل (هرچه قوی‌تر، سقف اشتراک زودتر پر می‌شود)", "Model (stronger ones use up your plan sooner)"), () => s.Model, v => { s.Model = v; App.Me.Restart(); }, "haiku", L("سریع", "Fast"), "sonnet", L("متعادل", "Balanced"), "opus", L("قوی", "Strong"));
            Pick(L("سرویس‌های متصل به حساب Claude، مثل Gmail و تقویم", "Services connected to your Claude account (Gmail, Calendar…)"), () => s.Connectors ? "1" : "0", v => { s.Connectors = v == "1"; App.Me.Restart(); }, "0", L("خاموش", "Off"), "1", L("روشن، با تأیید هر کار", "On, approving each action"));
            if (App.Me.Voices) Pick(L("جواب را بلند بخوان", "Read answers aloud"), () => s.Speak ? "1" : "0", v => s.Speak = v == "1", "0", L("نه", "No"), "1", L("بله", "Yes"));

            Head(L("قانون‌های همیشگی من", "My standing rules")); rules = rules ?? Box(L("قانون‌ها", "Rules"), s.Rules, 74); rules.MaxHeight = 130; to.Children.Add(rules);
            to.Children.Add(p.Btn(L("ذخیرهٔ قانون‌ها", "Save rules"), () => { s.Rules = rules.Text.Trim(); Store.Save(); App.Me.Restart(); Show(to); }));

            Head(L("کارهای تکراری", "Routines"));
            foreach (var r in s.Routines.ToList())
            {
                var t = p.T(r.Name + (r.Time == "" ? "" : L("، هر روز ", ", daily ") + r.Time), 14); to.Children.Add(t);
                var w = new WrapPanel(); w.Children.Add(p.Btn(L("همین حالا", "Run now"), () => { p.Prefs(false); p.RunRoutine(r); })); w.Children.Add(p.Btn(L("حذف", "Delete"), () => { s.Routines.Remove(r); Store.Save(); Show(to); })); to.Children.Add(w);
            }
            name = name ?? Box(L("نام", "Name"), L("مرور صبح", "Morning brief")); time = time ?? Box(L("ساعت", "Time"), "08:30"); time.FlowDirection = FlowDirection.LeftToRight;
            what = what ?? Box(L("چه کاری انجام شود", "What to do"), L("ایمیل و تقویم باز امروزم را ببین و سه کار مهم امروز را بگو. چیزی نفرست.", "Look at today's open mail and calendar and tell me my top three priorities. Don't send anything."), 74);
            Field(L("نام", "Name"), name); Field(L("ساعت", "Time"), time); Field(L("چه کاری انجام شود", "What to do"), what); var note = p.T(L("ساعت خالی یعنی فقط دستی. کار زمان‌دار وقتی اجرا می‌شود که چتر باز باشد.", "Leave the time empty to run it by hand. Timed ones run while Chatr is open."), 13, "Soft"); to.Children.Add(note);
            to.Children.Add(p.Btn(L("افزودن کار تکراری", "Add routine"), () =>
            {
                var h = time.Text.Trim(); if (name.Text.Trim() == "" || what.Text.Trim() == "" || h != "" && !Regex.IsMatch(h, @"^([01]\d|2[0-3]):[0-5]\d$")) { note.Text = L("نام و کار را بنویس؛ ساعت باید مثل 08:30 باشد.", "Fill in a name and a task; the time must look like 08:30."); note.Foreground = p.B("Red"); return; }
                s.Routines.RemoveAll(r => r.Name == name.Text.Trim()); s.Routines.Add(new Routine { Name = name.Text.Trim(), Time = h, Prompt = what.Text.Trim(), Last = h != "" && string.CompareOrdinal(h, DateTime.Now.ToString("HH:mm")) <= 0 ? DateTime.Now.ToString("yyyy-MM-dd") : "" }); Store.Save(); name = time = what = null; Show(to);
            }));
            Pick(L("با روشن شدن ویندوز باز شود", "Open when Windows starts"), () => Microsoft.Win32.Registry.GetValue(Run, "Chatr", null) == null ? "0" : "1", v =>
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) if (v == "1") k.SetValue("Chatr", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --quiet"); else k.DeleteValue("Chatr", false);
            }, "0", L("نه", "No"), "1", L("بله", "Yes"));

            Names(L("برنامه‌هایی که همیشه اجازه دارند", "Apps always allowed"), s.Apps); Names(L("سایت‌ها", "Sites"), s.Sites); Names(L("پوشه‌هایی که بدون پرسیدن می‌خوانم", "Folders it can read"), s.Folders);
        }
    }
}
