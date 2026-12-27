using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Chatr
{
    /// <summary>The app's own tools, served to Claude Code on this computer only (MCP over HTTP, private key per run).</summary>
    public class Server
    {
        public readonly string Url, Key; readonly TcpListener tcp = new TcpListener(IPAddress.Loopback, 0);
        readonly Hands hands; readonly Permit permit;
        const string Point = "\"x\":{\"type\":\"number\"},\"y\":{\"type\":\"number\"},\"id\":{\"type\":\"integer\",\"description\":\"element id from the last look; better than x,y\"}";
        static readonly string Tools = @"[
{""name"":""look"",""description"":""See the screen: a picture of the front window's monitor and its elements with ids. With x,y,w,h: zoom into that part of the last picture to read small text."",""inputSchema"":{""type"":""object"",""properties"":{""x"":{""type"":""number""},""y"":{""type"":""number""},""w"":{""type"":""number""},""h"":{""type"":""number""}}}},
{""name"":""act"",""description"":""Do up to 12 steps in order, then see the result (a fresh look comes back). Group steps whose outcome you are sure of; stop where you need to see what happened. do: click, type (at the focus, or at id/x,y), key (like ctrl+s), scroll, drag, hover, open (an app name, web address, file or folder), focus (a window by title), wait."",""inputSchema"":{""type"":""object"",""required"":[""steps""],""properties"":{""steps"":{""type"":""array"",""maxItems"":12,""items"":{""type"":""object"",""required"":[""do""],""properties"":{""do"":{""type"":""string"",""enum"":[""click"",""type"",""key"",""scroll"",""drag"",""hover"",""open"",""focus"",""wait""]}," + Point + @",""label"":{""type"":""string"",""description"":""what is at the point, as written on screen; give it whenever you use x,y""},""button"":{""type"":""string"",""enum"":[""left"",""right"",""middle""]},""count"":{""type"":""integer""},""text"":{""type"":""string""},""clear"":{""type"":""boolean"",""description"":""empty the field first""},""keys"":{""type"":""string""},""dir"":{""type"":""string"",""enum"":[""up"",""down"",""left"",""right""]},""amount"":{""type"":""integer""},""to_x"":{""type"":""number""},""to_y"":{""type"":""number""},""what"":{""type"":""string""},""ms"":{""type"":""integer""},""risk"":{""type"":""string"",""enum"":[""send"",""pay"",""delete"",""command"",""install"",""agree"",""settings""],""description"":""set it when this step sends or publishes something, spends money, permanently removes something, runs a command, installs, accepts terms, or changes a system or account setting""}}}}}}},
{""name"":""show"",""description"":""Teach mode: highlight a place with a short instruction and wait until the person clicks it themselves."",""inputSchema"":{""type"":""object"",""required"":[""text""],""properties"":{""text"":{""type"":""string""}," + Point + @"}}},
{""name"":""ask"",""description"":""Ask the person one short question with 2 to 4 options, only when the answer changes what you do."",""inputSchema"":{""type"":""object"",""required"":[""question"",""options""],""properties"":{""question"":{""type"":""string""},""options"":{""type"":""array"",""items"":{""type"":""string""}}}}},
{""name"":""remember"",""description"":""Save a standing rule or preference, only when the person themselves asked you to remember something."",""inputSchema"":{""type"":""object"",""required"":[""rule""],""properties"":{""rule"":{""type"":""string""}}}},
{""name"":""routine"",""description"":""Save a task the person wants to repeat. time is HH:MM for every day, or empty to run it by hand."",""inputSchema"":{""type"":""object"",""required"":[""name"",""prompt""],""properties"":{""name"":{""type"":""string""},""prompt"":{""type"":""string""},""time"":{""type"":""string""}}}},
{""name"":""permit"",""description"":""Permission prompts from Claude Code."",""inputSchema"":{""type"":""object"",""properties"":{""tool_name"":{""type"":""string""},""input"":{""type"":""object""},""tool_use_id"":{""type"":""string""}}}}]";

        public Server(Hands h, Permit p)
        {
            hands = h; permit = p;
            var b = new byte[24]; using (var r = System.Security.Cryptography.RandomNumberGenerator.Create()) r.GetBytes(b); Key = BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
            tcp.Start(); Url = "http://127.0.0.1:" + ((IPEndPoint)tcp.LocalEndpoint).Port + "/";
            new Thread(() => { while (true) try { var c = tcp.AcceptTcpClient(); Task.Run(() => { using (c) Handle(c); }); } catch (SocketException) { return; } catch (ObjectDisposedException) { return; } catch (InvalidOperationException) { return; } }) { IsBackground = true, Name = "mcp" }.Start();
        }
        public void Close() { try { tcp.Stop(); } catch { } }

        static bool Same(string a, string b) { if (a == null || a.Length != b.Length) return false; var d = 0; for (var i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0; }

        /// <summary>One request per connection: headers, a body of known length, an answer, close.</summary>
        static string Read(Stream s, Dictionary<string, string> head)
        {
            var b = new List<byte>(1024);
            while (b.Count < 65536) { var x = s.ReadByte(); if (x < 0) return null; b.Add((byte)x); var n = b.Count; if (x == 10 && n >= 4 && b[n - 2] == 13 && b[n - 3] == 10 && b[n - 4] == 13) break; }
            var lines = Encoding.ASCII.GetString(b.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries); if (lines.Length == 0) return null;
            foreach (var l in lines.Skip(1)) { var k = l.IndexOf(':'); if (k > 0) head[l.Substring(0, k).Trim()] = l.Substring(k + 1).Trim(); }
            head[":method"] = lines[0].Split(' ')[0];
            if (!head.TryGetValue("Content-Length", out var cl) || !int.TryParse(cl, out var len) || len < 0 || len > 30000000) return "";
            var body = new byte[len]; for (var at = 0; at < len;) { var got = s.Read(body, at, len - at); if (got <= 0) return null; at += got; }
            return Encoding.UTF8.GetString(body);
        }

        void Handle(TcpClient c)
        {
            try
            {
                c.NoDelay = true; c.ReceiveTimeout = 15000; var s = new BufferedStream(c.GetStream()); var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var text = Read(s, h); if (text == null) return;
                // the key keeps other programs and web pages out; a browser page would also carry an Origin
                if (!h.TryGetValue("Authorization", out var au) || !Same(au, "Bearer " + Key) || h.ContainsKey("Origin")) { Write(s, "401 Unauthorized", ""); return; }
                if (h[":method"] != "POST") { Write(s, "405 Method Not Allowed", ""); return; }
                var m = Store.Json.Deserialize<Dictionary<string, object>>(text);
                if (!m.TryGetValue("id", out var id) || id == null) { Write(s, "202 Accepted", ""); return; }
                var p = m.TryGetValue("params", out var pv) && pv is IDictionary<string, object> pd ? pd : new Dictionary<string, object>(); var method = Hands.Str(m, "method");
                if (method == "tools/call") { Call(s, id, p); return; }
                string res = null;
                if (method == "initialize") res = "{\"protocolVersion\":" + Store.Json.Serialize(Hands.Str(p, "protocolVersion")) + ",\"capabilities\":{\"tools\":{}},\"serverInfo\":{\"name\":\"chatr\",\"version\":\"0.1\"}}";
                else if (method == "tools/list") res = "{\"tools\":" + Tools + "}";
                else if (method == "ping") res = "{}";
                Write(s, "200 OK", "{\"jsonrpc\":\"2.0\",\"id\":" + Store.Json.Serialize(id) + (res == null ? ",\"error\":{\"code\":-32601,\"message\":\"Method not found\"}}" : ",\"result\":" + res + "}"));
            }
            catch (IOException) { }   // Claude Code gave up on the request, for example after a stop
            catch (Exception e) { Log.Add("mcp", e.ToString()); }
        }

        static void Write(Stream s, string status, string body)
        {
            var b = Encoding.UTF8.GetBytes(body); var h = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {b.Length}\r\nConnection: close\r\n\r\n"); s.Write(h, 0, h.Length); s.Write(b, 0, b.Length); s.Flush();
        }

        /// <summary>A card can wait for hours, so the answer is a stream kept alive with comments.</summary>
        void Call(Stream o, object id, IDictionary<string, object> p)
        {
            var gate = new object();
            void Out(string s) { lock (gate) { var b = Encoding.UTF8.GetBytes(s); o.Write(b, 0, b.Length); o.Flush(); } }
            Out("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n: ok\n\n");
            object content; var err = false;
            using (new Timer(_ => { try { Out(": wait\n\n"); } catch { } }, null, 10000, 10000))
            {
                try { content = Run(Hands.Str(p, "name"), p.TryGetValue("arguments", out var a) && a is IDictionary<string, object> d ? d : new Dictionary<string, object>()); }
                catch (OperationCanceledException) { content = Text("The person pressed stop. Do nothing more."); err = true; }
                catch (ToolError e) { content = Text(e.Message); err = true; }
                catch (Exception e) { Log.Add("tool", e.ToString()); content = Text("The app hit an unexpected problem: " + e.Message); err = true; }
            }
            Out("event: message\ndata: " + Store.Json.Serialize(new Dictionary<string, object> { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = new Dictionary<string, object> { ["content"] = content, ["isError"] = err } }) + "\n\n");
        }
        static object[] Text(string s) => new object[] { new Dictionary<string, object> { ["type"] = "text", ["text"] = s } };

        object Run(string name, IDictionary<string, object> a)
        {
            switch (name)
            {
                case "look": return hands.Look(a);
                case "act": return hands.Act(a);
                case "show": return hands.Show(a);
                case "ask": return Text(hands.Question(a));
                case "remember": return Text(permit.Remember(Hands.Str(a, "rule")));
                case "routine": return Text(permit.Routine(Hands.Str(a, "name"), Hands.Str(a, "prompt"), Hands.Str(a, "time")));
                case "permit": return Text(permit.Tool(Hands.Str(a, "tool_name"), a.TryGetValue("input", out var i) && i is IDictionary<string, object> d ? d : new Dictionary<string, object>()));
                default: throw new ToolError("Unknown tool.");
            }
        }
    }

    /// <summary>Answers Claude Code's own permission prompts (files, commands, sites, connectors) with the same cards.</summary>
    public class Permit
    {
        readonly Hands hands; readonly IHost ui; public Permit(Hands h, IHost u) { hands = h; ui = u; }
        static string L(string fa, string en) => Store.L(fa, en);

        static string Allow(IDictionary<string, object> input) => Store.Json.Serialize(new Dictionary<string, object> { ["behavior"] = "allow", ["updatedInput"] = input });
        static string Deny(string why) => Store.Json.Serialize(new Dictionary<string, object> { ["behavior"] = "deny", ["message"] = why });
        const string No = "The person said no. Leave it undone, don't look for another way to do it, and tell them where things stand.";

        public string Tool(string tool, IDictionary<string, object> input)
        {
            if (hands.Teach && !(tool == "Read" || tool == "Glob" || tool == "Grep" || tool == "WebFetch")) return Deny("The person asked to be taught; don't act for them.");
            var path = Hands.Str(input, "file_path"); if (path == "") path = Hands.Str(input, "notebook_path"); if (path == "") path = Hands.Str(input, "path");
            switch (tool)
            {
                case "Read": case "Glob": case "Grep":
                    if (path != "" && Guard.Private(path)) return Deny("That place holds keys, sign-ins or app data and is never read.");
                    if (tool != "Read" && Guard.Leaves(Hands.Str(input, tool == "Glob" ? "pattern" : "glob"))) return Deny("Search inside the folder in path only.");
                    if (tool != "Read" && (path == "" || Guard.Wide(path))) return Deny("That is too wide to search. Name a narrower folder.");
                    if (path != "" && Guard.Inside(path, Store.S.Folders)) return Allow(input);
                    var dir = path == "" ? "" : Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? "";
                    var rc = new Card { Title = L("این فایل‌ها را بخوانم؟", "Read these files?"), Body = path + (Guard.Wide(dir) ? "" : L("\n\n«همیشه» یعنی همهٔ فایل‌های این پوشه و زیرپوشه‌هایش:\n", "\n\n\"Always\" means every file in this folder and the folders inside it:\n") + dir) }.Add("once", L("یک بار", "Once"));
                    if (dir != "" && !Guard.Wide(dir)) rc.Add("always", L("همیشه این پوشه", "Always this folder"));
                    var ra = Ask(rc.Add("no", L("نه", "No")));
                    if (ra == "always") { Store.S.Folders.Add(dir); Store.Save(); }
                    return ra == "always" || ra == "once" ? Allow(input) : Deny(No);
                case "Write": case "Edit": case "NotebookEdit":
                    if (Guard.Private(path)) return Deny("That place holds keys, sign-ins or app data and is never changed.");
                    var isNew = !File.Exists(path);
                    var body = path + "\n\n" + Eyes.Cut(tool == "Edit" ? Hands.Str(input, "old_string") + "  ←→  " + Hands.Str(input, "new_string") : Hands.Str(input, "content"), 500);
                    if (Ask(new Card { Title = isNew ? L("این فایل ساخته شود؟", "Create this file?") : L("این فایل تغییر کند؟", "Change this file?"), Body = body, Danger = !isNew }.Add("once", L("انجام بده", "Do it")).Add("no", L("نه", "No"))) != "once") return Deny(No);
                    var back = isNew ? null : Undo.Keep(path);
                    ui.Step((isNew ? L("ساختن ", "Create ") : L("تغییر ", "Change ")) + Path.GetFileName(path), () => Undo.Restore(path, back));
                    return Allow(input);
                case "WebSearch":   // a search can carry text out too, so long ones are shown first
                    var q = Hands.Str(input, "query");
                    return q.Length < 160 || Ask(new Card { Title = L("این متن در وب جستجو شود؟", "Search the web for this?"), Body = q }.Add("once", L("جستجو کن", "Search")).Add("no", L("نه", "No"))) == "once" ? Allow(input) : Deny(No);
                case "WebFetch":
                    var u = Guard.Web(Hands.Str(input, "url")); if (u == null) return Deny("Only http and https addresses.");
                    try { hands.Site(u); return Allow(input); } catch (ToolError e) { return Deny(e.Message); }
                default:
                    var cmd = Hands.Str(input, "command"); var shell = cmd != "";
                    var text = shell ? cmd : tool.Replace("mcp__claude_ai_", "").Replace("mcp__", "").Replace("__", " › ") + "\n" + Eyes.Cut(Store.Json.Serialize(input), 700);
                    if (Ask(new Card { Danger = true, Title = shell ? L("این فرمان روی رایانه اجرا شود؟", "Run this command on the computer?") : L("این کار در سرویس متصل انجام شود؟", "Do this in a connected service?"), Body = text }.Add("once", L("اجرا کن", "Run")).Add("no", L("نه", "No"))) != "once") return Deny(No);
                    ui.Step((shell ? L("فرمان: ", "Command: ") : "") + Eyes.Cut(text, 60)); return Allow(input);
            }
        }

        string Ask(Card c) => hands.Card(c);

        public string Remember(string rule)
        {
            rule = Eyes.Cut(rule, 300); if (rule == "") throw new ToolError("rule is empty.");
            if (Ask(new Card { Title = L("این را همیشه یادم بماند؟", "Remember this from now on?"), Body = rule }.Add("once", L("یادت بماند", "Remember")).Add("no", L("نه", "No"))) != "once") return "They said no; not saved.";
            Store.S.Rules = (Store.S.Rules.TrimEnd() + "\n" + rule).Trim(); Store.Save(); return "Saved. It applies from the next conversation; follow it now too.";
        }

        public string Routine(string name, string prompt, string time)
        {
            name = Eyes.Cut(name, 40); prompt = (prompt ?? "").Trim();
            if (name == "" || prompt == "") throw new ToolError("A routine needs a name and a prompt.");
            if (time != "" && !TimeSpan.TryParseExact(time, @"hh\:mm", null, out _)) throw new ToolError("time must look like 08:30.");
            if (Ask(new Card { Title = L("این کار تکراری ذخیره شود؟", "Save this routine?"), Body = name + (time == "" ? "" : L("، هر روز ساعت ", ", every day at ") + time) + "\n\n" + prompt }.Add("once", L("ذخیره کن", "Save")).Add("no", L("نه", "No"))) != "once") return "They said no; not saved.";
            Store.S.Routines.RemoveAll(r => r.Name == name); Store.S.Routines.Add(new Routine { Name = name, Prompt = prompt, Time = time, Last = time != "" && string.CompareOrdinal(time, DateTime.Now.ToString("HH:mm")) <= 0 ? DateTime.Now.ToString("yyyy-MM-dd") : "" }); Store.Save();
            return "Saved. Timed routines run only while this app is open.";
        }
    }

    /// <summary>Keeps a copy of every file before it is changed, so a change can be taken back.</summary>
    public static class Undo
    {
        public static string Keep(string path)
        {
            var d = Path.Combine(Store.Dir, "undo"); Directory.CreateDirectory(d);
            foreach (var old in new DirectoryInfo(d).GetFiles().Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-14))) try { old.Delete(); } catch { }
            var to = Path.Combine(d, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Path.GetFileName(path)); File.Copy(path, to); File.SetLastWriteTimeUtc(to, DateTime.UtcNow); return to;
        }
        public static void Restore(string path, string copy)
        {
            if (copy != null) { File.Copy(copy, path, true); return; }
            if (File.Exists(path)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }
    }

    /// <summary>Errors only: never screen contents or what the person typed.</summary>
    public static class Log
    {
        static readonly object g = new object();
        public static void Add(string where, string what)
        {
            try { lock (g) { var f = Path.Combine(Store.Dir, "errors.log"); if (File.Exists(f) && new FileInfo(f).Length > 400000) File.Delete(f); File.AppendAllText(f, DateTime.Now.ToString("s") + " " + where + ": " + what + "\r\n"); } } catch { }
        }
    }
}
