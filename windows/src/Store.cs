using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace Chatr
{
    public class Routine { public string Name = "", Prompt = "", Time = "", Last = ""; }

    public class Settings
    {
        public string Lang = "fa", Mode = "", Model = "sonnet", Rules = "";
        public bool Agreed, Connectors, Speak;
        public List<string> Apps = new List<string>(), Sites = new List<string>(), Folders = new List<string>();
        public List<Routine> Routines = new List<Routine>();
    }

    public static class Store
    {
        public static string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Chatr");
        public static Settings S = new Settings();
        static string File_ => Path.Combine(Dir, "settings.json");
        static readonly object Gate = new object();

        public static JavaScriptSerializer Json => new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };

        public static void Load()
        {
            Directory.CreateDirectory(Dir);
            if (!File.Exists(File_)) return;
            try { S = Json.Deserialize<Settings>(File.ReadAllText(File_)) ?? new Settings(); }
            catch { File.Copy(File_, File_ + ".broken", true); S = new Settings(); }   // keep the unreadable file for the person
            S.Apps = S.Apps ?? new List<string>(); S.Sites = S.Sites ?? new List<string>(); S.Folders = S.Folders ?? new List<string>(); S.Routines = S.Routines ?? new List<Routine>();
        }

        public static void Save()
        {
            lock (Gate)
            {
                var t = File_ + ".new"; File.WriteAllText(t, Json.Serialize(S));
                if (File.Exists(File_)) File.Replace(t, File_, null); else File.Move(t, File_);
            }
        }

        public static string L(string fa, string en) => S.Lang == "en" ? en : fa;
    }
}
