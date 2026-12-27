using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Chatr
{
    /// <summary>Finds installed apps by name and opens them. Also the free path: "open X" needs no model.</summary>
    public static class Launch
    {
        static readonly Dictionary<string, string> Fa = new Dictionary<string, string>
        {
            ["کروم"] = "chrome", ["گوگل کروم"] = "chrome", ["اج"] = "edge", ["فایرفاکس"] = "firefox", ["ورد"] = "word", ["اکسل"] = "excel", ["پاورپوینت"] = "powerpoint", ["اوت لوک"] = "outlook", ["اوتلوک"] = "outlook",
            ["تلگرام"] = "telegram", ["واتساپ"] = "whatsapp", ["واتس اپ"] = "whatsapp", ["نوت پد"] = "notepad", ["نوتپد"] = "notepad", ["دفترچه یادداشت"] = "notepad", ["ماشین حساب"] = "calculator", ["نقاشی"] = "paint", ["پینت"] = "paint",
            ["تنظیمات"] = "settings", ["فایل ها"] = "file explorer", ["اکسپلورر"] = "file explorer", ["تقویم"] = "calendar", ["دوربین"] = "camera", ["کلاد"] = "claude", ["اسپاتیفای"] = "spotify", ["زوم"] = "zoom", ["تیمز"] = "teams", ["وی اس کد"] = "visual studio code", ["ساعت"] = "clock",
            ["دانلودها"] = "downloads", ["دانلود ها"] = "downloads", ["دسکتاپ"] = "desktop", ["اسناد"] = "documents", ["عکس ها"] = "pictures",
        };
        static readonly Dictionary<string, string> Fixed = new Dictionary<string, string>
        {
            ["settings"] = "ms-settings:", ["file explorer"] = "explorer.exe", ["explorer"] = "explorer.exe", ["downloads"] = "shell:Downloads", ["documents"] = "shell:Personal", ["pictures"] = "shell:My Pictures", ["desktop"] = "shell:Desktop", ["notepad"] = "notepad.exe", ["paint"] = "mspaint.exe",
        };
        static List<KeyValuePair<string, string>> apps;

        static string Norm(string s) => Regex.Replace(Guard.Fold(s).Replace('\u200c', ' ').ToLowerInvariant(), @"\s+", " ").Trim();

        /// <summary>"کروم رو باز کن" or "open chrome"; null when it's anything more than that.</summary>
        public static string Wanted(string cmd)
        {
            var s = Norm(cmd).TrimEnd('.', '!', '؟', '?');
            var m = Regex.Match(s, @"^(?:لطفا |لطفاً )?(?:برنامه |اپ )?(.{2,28}?)(?: را| رو| ?و)? باز کن(?: لطفا| لطفاً)?$");
            if (!m.Success) m = Regex.Match(s, @"^(?:please )?(?:open|launch|start) (?:the )?(.{2,28}?)(?: app)?(?: please)?$");
            if (!m.Success || Regex.IsMatch(m.Groups[1].Value, @" (و|and|then|بعد|to|in|در|توی) ")) return null;
            return m.Groups[1].Value;
        }

        public static KeyValuePair<string, string>? Find(string name)
        {
            var q = Norm(name); if (Fa.TryGetValue(q, out var en)) q = en;
            if (Fixed.TryGetValue(q, out var f)) return new KeyValuePair<string, string>(name.Trim(), f);
            var hits = Apps().Select(a => new { a, n = Norm(a.Key) }).Where(z => z.n == q || Regex.IsMatch(z.n, @"(^|\W)" + Regex.Escape(q) + @"(\W|$)")).Where(z => !Regex.IsMatch(z.n, "uninstall|حذف|readme|help|website")).OrderBy(z => z.n == q ? 0 : 1).ThenBy(z => z.n.Length).ToList();
            return hits.Count == 0 ? (KeyValuePair<string, string>?)null : hits[0].a;
        }

        static List<KeyValuePair<string, string>> Apps()
        {
            if (apps != null) return apps;
            var l = new List<KeyValuePair<string, string>>();
            try   // the same list the Start menu shows, store apps included
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (dynamic i in shell.NameSpace("shell:AppsFolder").Items()) l.Add(new KeyValuePair<string, string>((string)i.Name, "shell:AppsFolder\\" + (string)i.Path));
            }
            catch { }
            if (l.Count == 0)
                foreach (var d in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu })
                    try { l.AddRange(Directory.GetFiles(Environment.GetFolderPath(d), "*.lnk", SearchOption.AllDirectories).Select(p => new KeyValuePair<string, string>(Path.GetFileNameWithoutExtension(p), p))); } catch { }
            return apps = l;
        }

        public static void Start(string target)
        {
            try
            {
                if (target.StartsWith("shell:")) Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\"") { UseShellExecute = false })?.Dispose();
                else Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception e) when (!(e is ToolError)) { throw new ToolError("Windows could not open it: " + e.Message); }
        }
    }
}
