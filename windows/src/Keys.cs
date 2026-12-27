using System;
using System.Collections.Generic;

namespace Chatr
{
    public static class Keys
    {
        static readonly Dictionary<string, ushort> Map = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            ["ctrl"] = 0x11, ["control"] = 0x11, ["shift"] = 0x10, ["alt"] = 0x12, ["win"] = 0x5B, ["windows"] = 0x5B, ["cmd"] = 0x5B, ["super"] = 0x5B,
            ["enter"] = 0x0D, ["return"] = 0x0D, ["tab"] = 0x09, ["esc"] = 0x1B, ["escape"] = 0x1B, ["space"] = 0x20, ["backspace"] = 0x08,
            ["delete"] = 0x2E, ["del"] = 0x2E, ["insert"] = 0x2D, ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pagedown"] = 0x22, ["pgup"] = 0x21, ["pgdn"] = 0x22,
            ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28, ["printscreen"] = 0x2C, ["menu"] = 0x5D, ["apps"] = 0x5D,
            ["plus"] = 0xBB, ["="] = 0xBB, ["minus"] = 0xBD, ["-"] = 0xBD, [","] = 0xBC, ["."] = 0xBE, ["/"] = 0xBF, [";"] = 0xBA, ["'"] = 0xDE, ["["] = 0xDB, ["]"] = 0xDD, ["\\"] = 0xDC, ["`"] = 0xC0,
            ["volumeup"] = 0xAF, ["volumedown"] = 0xAE, ["mute"] = 0xAD, ["playpause"] = 0xB3, ["nexttrack"] = 0xB0, ["prevtrack"] = 0xB1,
        };

        /// <summary>"ctrl+shift+s" to virtual keys, or null when a part is not a key.</summary>
        public static ushort[] Parse(string combo)
        {
            var list = new List<ushort>();
            foreach (var raw in (combo ?? "").Replace("++", "+plus").Split('+'))
            {
                var p = raw.Trim();
                if (p.Length == 0) return null;
                if (Map.TryGetValue(p, out var v)) list.Add(v);
                else if (p.Length == 1 && (char.ToUpperInvariant(p[0]) is var c) && (c >= 'A' && c <= 'Z' || c >= '0' && c <= '9')) list.Add(c);
                else if ((p[0] == 'f' || p[0] == 'F') && int.TryParse(p.Substring(1), out var n) && n >= 1 && n <= 24) list.Add((ushort)(0x6F + n));
                else return null;
            }
            return list.Count > 0 && list.Count <= 4 ? list.ToArray() : null;
        }

        public static bool Extended(ushort v) => v >= 0x21 && v <= 0x28 || v == 0x2D || v == 0x2E || v == 0x5B || v == 0x5D || v >= 0xAD && v <= 0xB3;
    }
}
