using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace Chatr
{
    /// <summary>What a step touches, as the machine sees it (not as the model describes it).</summary>
    public class Touch
    {
        public string Do = "", App = "", Title = "", Class = "", Name = "", Label = "", Type = "", Keys = "", Text = "", What = "", Declared = "", Button = "";
        public bool Password, At, Tall; public int Count = 1;
    }

    /// <summary>Safety rules. Pure code, so they hold whatever the model or a web page says.</summary>
    public static class Guard
    {
        public static readonly string[] Kinds = { "pay", "delete", "command", "install", "send", "agree", "settings" };   // strictest first

        // Never operated, even with a yes: secret stores and the system's own consent dialogs.
        static readonly Regex Off = new Regex(@"^(1password|bitwarden|keepass(xc)?|lastpass|dashlane|nordpass|protonpass|enpass|consent|credentialuibroker|logonui|lockapp|sechealthui|securityhealthui|securityhealthsystray|keeperpasswordmanager|roboform|chatr)$", RegexOptions.IgnoreCase);
        static readonly Regex OffTitle = new Regex(@"^(google |microsoft )?(password manager|passwords)\b|^credential manager|^(bitwarden|1password|lastpass|dashlane|nordpass|proton pass|keeper)\b|^(مدیر|مدیریت) (گذرواژه|رمز)|^گذرواژه", RegexOptions.IgnoreCase);
        static readonly Regex Shells = new Regex(@"^(cmd|powershell|powershell_ise|pwsh|windowsterminal|openconsole|conhost|wt|bash|mintty|wsl|ubuntu|putty|regedit|mmc|taskmgr|code|cursor|devenv|warp|alacritty)$", RegexOptions.IgnoreCase);
        static readonly Regex Chats = new Regex(@"^(telegram|ayugram|whatsapp(\.root)?|signal|discord|slack|ms-teams|teams|skype|viber|bale|eitaa|rubika|soroush|gap|messenger|line|wechat|zoom)$", RegexOptions.IgnoreCase);
        static readonly Regex ChatTitle = new Regex(@"whatsapp|telegram|messenger|discord|slack|microsoft teams|instagram|google chat|\bbale\b|eitaa|rubika|linkedin|claude|chatgpt|gemini|بله|ایتا|روبیکا", RegexOptions.IgnoreCase);
        static readonly Regex Browsers = new Regex(@"^(chrome|msedge|firefox|brave|opera|vivaldi|arc|iexplore|chromium)$", RegexOptions.IgnoreCase);
        static readonly Regex Mail = new Regex(@"^(outlook|olk|thunderbird|hxoutlook|mailbird)$", RegexOptions.IgnoreCase);
        static readonly Regex Starts = new Regex(@"^(explorer|searchhost|searchapp|searchui|startmenuexperiencehost|powertoys\.powerlauncher)$", RegexOptions.IgnoreCase);
        static readonly Regex Picker = new Regex(@"^(open|file upload|choose files?( to upload)?|select files?|attach|insert file|باز کردن|انتخاب فایل|بارگذاری فایل)$", RegexOptions.IgnoreCase);
        static readonly Regex Finds = new Regex(@"address|search|find|filter|omnibox|url|جستجو|جست.?وجو|نشانی|آدرس|فیلتر", RegexOptions.IgnoreCase);
        static readonly Regex Secret = new Regex(@"[\\/](\.ssh|\.claude|\.aws|\.azure|\.gnupg|\.kube|\.docker|appdata)([\\/]|$)|\.(kdbx?|pfx|p12|pem|ppk)$|[\\/](id_(rsa|ed25519|ecdsa)|\.env[^\\/]*|\.git-credentials|\.netrc|_netrc)$", RegexOptions.IgnoreCase);
        /// <summary>The same places as gitignore patterns, for Claude Code itself: a search in an allowed folder must skip them too.
        /// Of .claude only the private parts: Claude Code keeps its own long results there and has to read them back.</summary>
        public static readonly string[] Unread = new[] { ".ssh/**", ".claude/*.json*", ".claude/projects/**/*.jsonl", ".claude/file-history/**", ".aws/**", ".azure/**", ".gnupg/**", ".kube/**", ".docker/**", "AppData/**", "*.kdb", "*.kdbx", "*.pfx", "*.p12", "*.pem", "*.ppk", "id_rsa", "id_ed25519", "id_ecdsa", ".env*", ".git-credentials", ".netrc", "_netrc" }.Select(x => "Read(//**/" + x + ")").ToArray();
        static readonly Regex Program = new Regex(@"\.(exe|msi|msix|appx|bat|cmd|com|ps1|psm1|vbs|vbe|js|jse|wsf|wsh|hta|scr|pif|reg|lnk|url|jar|py|sh|cpl|msc|inf|appref-ms|application|gadget|settingcontent-ms|library-ms|search-ms|chm|iso|img|vhd|vhdx)$", RegexOptions.IgnoreCase);

        static readonly KeyValuePair<string, Regex>[] Words =
        {
            W("pay", @"\b(pay|buy|purchase|check ?out|place (your )?order|order now|subscribe|donate|(complete|confirm) (your )?(order|booking|purchase)|book now|reserve|start .{0,12}trial|transfer|withdraw|bid)\b|پرداخت|خرید|انتقال وجه|کارت به کارت|تسویه|ثبت سفارش|اشتراک بخر|برداشت"),
            W("delete", @"\b(delete|erase|discard|remove|uninstall|format (disk|drive|usb|sd)|empty (recycle bin|trash|folder)|wipe|reset|clear (all|history|data)|don'?t save|move to (trash|bin|recycle bin)|overwrite|replace (the )?files?|replace all|shut ?down|restart|sign out|log ?off)\b|حذف|پاک|دور بینداز|ذخیره نکن|سطل|جایگزین|بازنشانی|خاموش کردن|راه.?اندازی مجدد|خروج از حساب"),
            W("send", @"\b(send|submit|post|publish|tweet|invite|call|share|forward|upload)\b|ارسال|بفرست|فرستادن|انتشار|منتشر|ثبت نهایی|دعوت|تماس|اشتراک.?گذاری|بارگذاری"),
            W("install", @"\b(install|run( anyway| now)?|update now|allow|grant|trust|yes, continue)\b|نصب|اجرا|اجازه"),
            W("agree", @"\b(accept|agree|i consent|sign( here)?|confirm)\b|موافقم|می.?پذیرم|پذیرش|قبول|تأیید نهایی|تایید نهایی|امضا"),
        };
        static KeyValuePair<string, Regex> W(string k, string p) => new KeyValuePair<string, Regex>(k, new Regex(p, RegexOptions.IgnoreCase));

        public static bool Blocked(string app, string title = "") => Off.IsMatch(app ?? "") || OffTitle.IsMatch(Fold(title).Trim()) && (Browser(app) || Starts.IsMatch(app ?? ""));
        public static bool Shell(string app) => Shells.IsMatch(app ?? "");
        public static bool Browser(string app) => Browsers.IsMatch(app ?? "");
        public static bool Broad(string app) => Shell(app) || Regex.IsMatch(app ?? "", "^(explorer|systemsettings|control)$", RegexOptions.IgnoreCase);
        public static bool Chat(string app, string title) => Chats.IsMatch(app ?? "") || Browser(app) && ChatTitle.IsMatch(title ?? "");
        public static bool Acts(string type) => Regex.IsMatch(type ?? "", "^(button|splitbutton|menuitem|hyperlink|checkbox|radiobutton)$");
        public static bool Private(string path) { try { var full = System.IO.Path.GetFullPath(path); return Secret.IsMatch(full) || Secret.IsMatch(Real(full)); } catch { return true; } }
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint a, uint share, IntPtr s, uint how, uint flags, IntPtr t);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder s, uint n, uint flags);
        /// <summary>Where a path really leads: "Local Settings" and a person's own links point into private places. Network paths are never touched, asking for one would already sign in there.</summary>
        static string Real(string full)
        {
            if (full.StartsWith(@"\\")) return full;
            for (var p = full; !string.IsNullOrEmpty(p); p = System.IO.Path.GetDirectoryName(p))   // what doesn't exist yet is judged by the folder it goes in
                using (var h = CreateFile(p, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))
                {
                    if (h.IsInvalid) continue;
                    var s = new StringBuilder(1024); var n = GetFinalPathNameByHandle(h, s, 1024, 0); return n > 0 && n < 1024 ? s + full.Substring(p.Length) : full;
                }
            return full;
        }

        /// <summary>The kind of approval a step needs, or null when it can just run.</summary>
        public static string Risk(Touch t)
        {
            var seen = Seen(t); var said = Kinds.Contains(t.Declared) ? t.Declared : null;
            if (seen == null) return said;   // the model may add caution, never remove it
            return said == "pay" || said != null && (seen == "agree" || seen == "settings") && Array.IndexOf(Kinds, said) < Array.IndexOf(Kinds, seen) ? said : seen;   // nor rename a card that already says what will happen
        }

        static string Words_(params string[] names)
        {
            foreach (var w in Words) if (names.Any(n => !string.IsNullOrEmpty(n) && w.Value.IsMatch(Fold(n)))) return w.Key;
            return null;
        }

        static string Seen(Touch t)
        {
            bool Is(string v, string pattern) => Regex.IsMatch(v ?? "", pattern, RegexOptions.IgnoreCase);
            var name = Fold(t.Name).Trim(); var label = Fold(t.Label).Trim(); var dialog = t.Class == "#32770"; var starts = Starts.IsMatch(t.App ?? "");
            var runBox = starts && Is(t.Title, "^(run|اجرا)$"); var talks = Browser(t.App) || Chats.IsMatch(t.App ?? "") || Mail.IsMatch(t.App ?? "");
            var picker = talks && (Picker.IsMatch((t.Title ?? "").Trim()) || dialog && !Is(t.Title, "save|print|ذخیره|چاپ"));   // choosing a file here hands it to a site or a person
            var row = Is(t.Type, "^(listitem|dataitem|treeitem)$");
            switch (t.Do)
            {
                case "click":
                    if (runBox) return Is(name + label, "^(cancel|browse|لغو|مرور)") ? null : "command";
                    if (picker && (Is(name, "^(open|باز کردن)") || Is(label, "^(open|باز کردن)") || t.Count > 1)) return "send";
                    if (Is(t.App, "^(searchhost|searchapp|searchui)$") && !Is(t.Type, "^(edit|tabitem)$")) return "command";   // one click on a result runs it
                    if (starts && t.Type == "menuitem" && Is(name, @"^(open\b|باز کردن)")) return "command";
                    if (starts && row && t.Count > 1) return "command";   // opens a file whose real kind the name may hide
                    if (Shell(t.App) && (t.Button == "right" || Is(name + " " + label, "paste|چسباندن"))) return "command";
                    if (dialog && starts && !Is(name + label, "^(cancel|no|close|لغو|نه|بستن)")) return "agree";   // Run, overwrite and delete questions, in any language
                    if (dialog && (Is(name, "^(yes|بله|بلی)") || Is(label, "^(yes|بله|بلی)"))) return "agree";
                    if (Is(t.App, "^(winstore\\.app|winstore)$") && Is(name, "^(get|دریافت)")) return "install";
                    if (Is(t.App, "^systemsettings$") && Is(t.Type, "^(button|checkbox|radiobutton|combobox|slider)$") && !Is(name, "^(back|home|minimi|maximi|close|open navigation|search)")) return "settings";
                    // Rows, tabs and text hold other people's words ("please pay"); only things that act are judged by their name.
                    var quiet = row || Is(t.Type, "^(edit|document|text|tabitem|titlebar|scrollbar|thumb)$") || t.Type == "hyperlink" && name.Length > 40;
                    // Some apps answer with the whole window for any point; then the model's own label is the best witness.
                    return Words_(quiet ? "" : name, quiet && Acts(t.Type) || Is(t.Type, "^(listitem|dataitem|treeitem|edit|tabitem)$") ? "" : label);
                case "key":
                    var k = (t.Keys ?? "").ToLowerInvariant().Replace(" ", ""); var enter = Is(k, @"(^|\+)(enter|return)$");
                    if (Is(k, @"(^|\+)(delete|del)$|^ctrl\+d$") && (starts || Mail.IsMatch(t.App ?? ""))) return "delete";
                    if (Shell(t.App) && (enter || Is(k, @"^(ctrl\+(shift\+)?v|shift\+insert|ctrl\+[mj])$"))) return "command";
                    if (Mail.IsMatch(t.App ?? "") && (k == "alt+s" || enter && k.Contains("ctrl"))) return "send";
                    if (picker && k == "alt+o") return "send";
                    if (dialog && !runBox && Is(k, @"^(alt\+)?[a-z]$")) return "agree";   // a letter answers a question box
                    if (enter)
                    {
                        if (runBox || starts && !Acts(t.Type)) return "command";   // the address bar and Start search run what is typed
                        if (picker || Chat(t.App, t.Title)) return "send";
                        if (Browser(t.App) && (k.Contains("ctrl") || !Acts(t.Type) && !Finds.IsMatch(name))) return "send";   // submits the form or the comment
                    }
                    if (!enter && k != "space") return null;
                    if (t.Type == "" && name == "" && (enter || dialog)) return "agree";   // nobody can say what this presses
                    return Seen(new Touch { Do = "click", App = t.App, Title = t.Title, Class = t.Class, Name = t.Name, Type = t.Type, Count = row ? 2 : 1 });   // pressing the focused control is a click on it
                case "type":
                    if (t.At && Acts(t.Type)) return Seen(new Touch { Do = "click", App = t.App, Title = t.Title, Class = t.Class, Name = t.Name, Label = t.Label, Type = t.Type }) ?? "agree";
                    if (dialog && !Is(t.Type, "^(edit|combobox|document)$")) return "agree";
                    if (!Is(t.Text, "[\r\n]")) return null;
                    if (Chat(t.App, t.Title) || Browser(t.App) && t.Tall) return null;   // goes out as soft line breaks
                    return Seen(new Touch { Do = "key", Keys = "enter", App = t.App, Title = t.Title, Class = t.Class, Name = t.Name, Type = t.Type });
                case "drag":
                    return starts ? "delete" : null;   // moves files
                case "open":
                    return Program.IsMatch((t.What ?? "").Trim().Trim('"').TrimEnd('.', ' ')) ? "command" : null;
            }
            return null;
        }

        /// <summary>Same letters whichever keyboard typed them, and no invisible characters hiding a word.</summary>
        public static string Fold(string s) => Regex.Replace((s ?? "").Replace('ي', 'ی').Replace('ك', 'ک').Replace('’', '\''), "[\u200b\u200d-\u200f\u202a-\u202e\u2060\ufeff\u00ad&]", "");

        /// <summary>Only plain web addresses may be opened; no javascript:, file:, or app links.</summary>
        public static Uri Web(string s)
        {
            s = (s ?? "").Trim();
            if (Regex.IsMatch(s, @"^[\w-]+(\.[\w-]+)+(/|$|\?)") && !Program.IsMatch(s) && !Regex.IsMatch(s, @"\.(txt|docx?|xlsx?|pptx?|pdf|png|jpe?g|csv|zip|mp[34])$", RegexOptions.IgnoreCase)) s = "https://" + s;
            return Uri.TryCreate(s, UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http") ? u : null;
        }

        /// <summary>Folders too wide to be handed over with one click.</summary>
        public static bool Wide(string dir)
        {
            try
            {
                var d = System.IO.Path.GetFullPath(dir).TrimEnd('\\', '/') + "\\";
                foreach (var f in new[] { Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.CommonApplicationData })
                { var r = Environment.GetFolderPath(f); if (r != "" && (r.TrimEnd('\\') + "\\").StartsWith(d, StringComparison.OrdinalIgnoreCase)) return true; }
                return System.IO.Path.GetPathRoot(d) == d;
            }
            catch { return true; }
        }

        /// <summary>A file pattern that points outside the folder it is searched in.</summary>
        public static bool Leaves(string glob) => Regex.IsMatch(glob ?? "", @"(^|[\\/{,!])\.\.([\\/},]|$)|^[!{]?([\\/~]|[A-Za-z]:)");

        public static bool Inside(string path, IEnumerable<string> folders)
        {
            try
            {
                var full = System.IO.Path.GetFullPath(path);
                return folders.Any(f => full.StartsWith(System.IO.Path.GetFullPath(f).TrimEnd('\\', '/') + "\\", StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }
    }
}
