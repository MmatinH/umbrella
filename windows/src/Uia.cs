using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Automation;

namespace Chatr
{
    /// <summary>Reads real controls through Windows UI Automation. Kept apart so the app still runs where that is missing.</summary>
    static class Uia
    {
        static readonly ControlType[] Kinds = { ControlType.Button, ControlType.Edit, ControlType.Hyperlink, ControlType.MenuItem, ControlType.CheckBox, ControlType.RadioButton, ControlType.ComboBox, ControlType.ListItem, ControlType.TabItem, ControlType.TreeItem, ControlType.SplitButton, ControlType.Document, ControlType.DataItem, ControlType.Slider, ControlType.Spinner };

        public static void Scan(Frame f, List<El> found, int max)
        {
            var cr = new CacheRequest { TreeScope = TreeScope.Element, AutomationElementMode = AutomationElementMode.Full };
            foreach (var p in new[] { AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.BoundingRectangleProperty, AutomationElement.IsPasswordProperty, AutomationElement.IsEnabledProperty, ValuePattern.ValueProperty }) cr.Add(p);
            var want = new AndCondition(new PropertyCondition(AutomationElement.IsOffscreenProperty, false), new OrCondition(Kinds.Select(k => (Condition)new PropertyCondition(AutomationElement.ControlTypeProperty, k)).ToArray()));
            AutomationElementCollection all;
            using (cr.Activate()) all = AutomationElement.FromHandle(f.Window).FindAll(TreeScope.Descendants, want);
            foreach (AutomationElement e in all)
            {
                var b = e.Cached.BoundingRectangle; if (b.IsEmpty || b.Width < 3 || b.Height < 3) continue;
                var el = new El { Type = Type(e.Cached.ControlType), Name = e.Cached.Name ?? "", Password = e.Cached.IsPassword, Enabled = e.Cached.IsEnabled, Live = e, Box = Rect(b) };
                if (!f.Mon.Has(el.X, el.Y)) continue;
                if (!el.Password && (el.Type == "edit" || el.Type == "combobox")) el.Value = e.GetCachedPropertyValue(ValuePattern.ValueProperty) as string ?? "";
                if (el.Name == "" && el.Value == "" && el.Type != "edit") continue;
                lock (found) { if (found.Count >= max) break; el.Id = found.Count + 1; found.Add(el); }
            }
        }

        public static El At(int x, int y)
        {
            var e = AutomationElement.FromPoint(new System.Windows.Point(x, y)); var best = Read(e);
            // the text inside a button is not the button: climb to the thing that acts
            for (var i = 0; i < 3 && !Acts(best.Type); i++) { e = TreeWalker.ControlViewWalker.GetParent(e); if (e == null) break; var up = Read(e); if (Acts(up.Type)) { if (up.Name == "") up.Name = best.Name; return up; } }
            return best;
        }
        public static El Focused() => Read(AutomationElement.FocusedElement);
        public static El Read(object live)
        {
            var e = (AutomationElement)live; var c = e.Current;
            return new El { Type = Type(c.ControlType), Name = c.Name ?? "", Password = c.IsPassword, Enabled = c.IsEnabled, Live = e, Box = Rect(c.BoundingRectangle) };
        }
        static RECT Rect(System.Windows.Rect b) => b.IsEmpty ? new RECT() : new RECT { L = (int)b.Left, T = (int)b.Top, R = (int)b.Right, B = (int)b.Bottom };
        static string Type(ControlType c) => c == null ? "" : c.ProgrammaticName.Replace("ControlType.", "").ToLowerInvariant();
        static bool Acts(string t) => t == "button" || t == "splitbutton" || t == "menuitem" || t == "hyperlink" || t == "checkbox" || t == "radiobutton";
    }
}
