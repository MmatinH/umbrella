using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Chatr
{
    /// <summary>A small see-through window that never takes clicks or focus.</summary>
    class Ghost : Window
    {
        IntPtr h; public Ghost()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Left = Top = -4000; Focusable = false; FontFamily = Panel.Text; IsHitTestVisible = false; Title = "Chatr pointer";
            SourceInitialized += (_, __) => { h = new WindowInteropHelper(this).Handle; lock (Win.Own) Win.Own.Add(h); Win.SetWindowLong(h, -20, Win.GetWindowLong(h, -20) | 0x20 | 0x80 | 0x8000000); if (Environment.OSVersion.Version.Build >= 19041) Win.SetWindowDisplayAffinity(h, 0x11); };
        }
        public void At(int x, int y, int w = 0, int hh = 0) { if (!IsVisible) Show(); Win.SetWindowPos(h, (IntPtr)(-1), x, y, w, hh, 0x10u | 0x40u | (w == 0 ? 1u : 0)); }
    }

    /// <summary>The red parachute that rides just above the pointer, with a few words on what is happening.</summary>
    class Sprite : Ghost
    {
        readonly TextBlock text = new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 240 }; readonly Border tag;
        public Sprite()
        {
            SizeToContent = SizeToContent.WidthAndHeight; FlowDirection = FlowDirection.LeftToRight;
            var c = new Canvas { Width = 46, Height = 30 };
            c.Children.Add(new Path { Data = Geometry.Parse("M4,15 L23,29 M14,17 L23,29 M32,17 L23,29 M42,15 L23,29"), Stroke = Res("Ink"), StrokeThickness = 1.1 });
            c.Children.Add(new Path { Data = Geometry.Parse("M2,15 C4,4 13,1 23,1 S42,4 44,15 q-5,-2 -9,1 -6,-2 -12,0 -6,-2 -12,0 -4,-3 -9,-1z"), Fill = Res("Red"), Stroke = Brushes.White, StrokeThickness = 1.4 });
            tag = new Border { Background = Res("Ink"), CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, Child = text }; text.Foreground = Res("Win");
            var s = new StackPanel { Orientation = Orientation.Horizontal }; s.Children.Add(c); s.Children.Add(tag); Content = s;
        }
        static Brush Res(string k) => (Brush)Application.Current.FindResource(k);
        public void Label(string t) { text.Text = t; tag.Visibility = t == "" ? Visibility.Collapsed : Visibility.Visible; text.FlowDirection = Store.S.Lang == "en" ? FlowDirection.LeftToRight : FlowDirection.RightToLeft; }
        public void Ride(int x, int y) { var k = VisualTreeHelper.GetDpi(this).PixelsPerDip; At(x - (int)(23 * k), y - (int)(36 * k)); }
    }

    /// <summary>Teach mode: a ring around the place to click, with one instruction beside it.</summary>
    class Ring : Ghost
    {
        readonly Border b = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(4) };
        public Ring() { b.SetResourceReference(Border.BorderBrushProperty, "Red"); Content = b; }
        public void Around(RECT r) { if (r.W <= 0) Hide(); else At(r.L - 8, r.T - 8, r.W + 16, r.H + 16); }
    }
}
