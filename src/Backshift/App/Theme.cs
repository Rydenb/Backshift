using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Backshift.Core;
using Backshift.Windows;

namespace Backshift.App
{
    /// <summary>Colors, type and shapes shared by every window.</summary>
    internal static class Theme
    {
        private static Palette _palette = Palette.All[0];

        public static Color Stage => Hex(_palette.Stage);
        public static Color Side => Hex(_palette.Side);
        public static Color Raised => Hex(_palette.Raised);
        public static Color Hover => Hex(_palette.Hover);
        public static Color Line => Hex(_palette.Line);
        public static Color Ink => Hex(_palette.Text);
        public static Color Soft => Hex(_palette.Soft);
        public static Color Good => Hex(_palette.Good);
        public static Color Bad => Hex(_palette.Bad);
        public static Color Accent => Hex(_palette.Accent);
        public static Color AccentHover => Hex(_palette.AccentHover);
        public static Color OnAccent => Hex(_palette.OnAccent);
        /// <summary>Text on something that can't be used right now.</summary>
        public static Color Faint => Mix(Soft, Side, 0.4);

        /// <summary>Picks the colors for everything made from here on.</summary>
        public static void Use(Palette palette) => _palette = palette;

        /// <summary>Picks the colors and repaints what's already on screen.</summary>
        public static void Use(Palette palette, Form window)
        {
            if (palette == _palette) return;
            var swap = new Dictionary<int, Color>();
            for (int i = 0; i < palette.Colors.Length; i++) swap[Hex(_palette.Colors[i]).ToArgb()] = Hex(palette.Colors[i]);
            _palette = palette;
            Repaint(window, swap);
            PaintTitleBar(window);
            window.Invalidate(true);
        }

        // Every control got its colors from the old palette, so each one can be looked up in the new.
        private static void Repaint(Control control, Dictionary<int, Color> swap)
        {
            if (swap.TryGetValue(control.BackColor.ToArgb(), out Color back)) control.BackColor = back;
            if (swap.TryGetValue(control.ForeColor.ToArgb(), out Color fore)) control.ForeColor = fore;
            foreach (Control child in control.Controls) Repaint(child, swap);
        }

        /// <summary>Makes the title bar match. Older versions of Windows ignore what they don't know.</summary>
        public static void PaintTitleBar(Form window)
        {
            int dark = _palette.IsDark ? 1 : 0;
            int color = ColorTranslator.ToWin32(Side);
            Native.DwmSetWindowAttribute(window.Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            Native.DwmSetWindowAttribute(window.Handle, Native.DWMWA_CAPTION_COLOR, ref color, sizeof(int));
        }

        public static Color Mix(Color a, Color b, double part) => Color.FromArgb(
            (int)(a.R + (b.R - a.R) * part), (int)(a.G + (b.G - a.G) * part), (int)(a.B + (b.B - a.B) * part));

        private static readonly float Scale = ReadScale();
        private static readonly bool HasSemibold = new InstalledFontCollection().Families.Any(f => f.Name == "Segoe UI Semibold");

        /// <summary>Turns a size in design pixels into one for this screen.</summary>
        public static int S(double pixels) => (int)Math.Round(pixels * Scale);

        public static Font Text(float points) => new Font("Segoe UI", points);

        public static Font Strong(float points) =>
            HasSemibold ? new Font("Segoe UI Semibold", points) : new Font("Segoe UI", points, FontStyle.Bold);

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// <summary>A filled rounded box that covers the area exactly, with a line around it if there's a color for one.</summary>
        public static void Box(Graphics g, Rectangle area, double radius, Color fill, Color? line = null, double thickness = 1)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float width = Math.Max(1, S(thickness));
            RectangleF inner = area;
            inner.Inflate(-width / 2, -width / 2);
            using (GraphicsPath shape = Rounded(inner, S(radius)))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(line ?? fill, width))
            {
                g.FillPath(brush, shape);
                g.DrawPath(pen, shape);
            }
        }

        public static void Dot(Graphics g, Color color, float centerX, float centerY, float radius)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(color)) g.FillEllipse(brush, centerX - radius, centerY - radius, 2 * radius, 2 * radius);
        }

        private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

        private static float ReadScale()
        {
            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero)) return screen.DpiX / 96f;
        }
    }

    internal enum Glyph { None, Plus, Play, Stop, Clock, Sliders, Corner, Hide, Open, Down, More }

    /// <summary>The app's own small icons, drawn on a grid of 16 by 16.</summary>
    internal static class Icons
    {
        public static void Draw(Graphics g, Glyph glyph, Color color, Rectangle area)
        {
            GraphicsState before = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(area.X, area.Y);
            g.ScaleTransform(area.Width / 16f, area.Height / 16f);
            using (var pen = new Pen(color, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var brush = new SolidBrush(color))
            {
                switch (glyph)
                {
                    case Glyph.Plus:
                        g.DrawLine(pen, 8, 3, 8, 13);
                        g.DrawLine(pen, 3, 8, 13, 8);
                        break;
                    case Glyph.Play:
                        var play = new[] { new PointF(5, 3.2f), new PointF(12.6f, 8), new PointF(5, 12.8f) };
                        g.FillPolygon(brush, play);
                        g.DrawPolygon(pen, play);
                        break;
                    case Glyph.Stop:
                        using (GraphicsPath box = Theme.Rounded(new RectangleF(3.5f, 3.5f, 9, 9), 1.5f)) g.FillPath(brush, box);
                        break;
                    case Glyph.Clock:
                        g.DrawEllipse(pen, 2, 2, 12, 12);
                        g.DrawLines(pen, new[] { new PointF(8, 4.8f), new PointF(8, 8), new PointF(10.4f, 9.6f) });
                        break;
                    case Glyph.Sliders:
                        g.DrawLine(pen, 2, 5, 14, 5);
                        g.DrawLine(pen, 2, 11, 14, 11);
                        g.FillEllipse(brush, 8.2f, 2.7f, 4.6f, 4.6f);
                        g.FillEllipse(brush, 3.2f, 8.7f, 4.6f, 4.6f);
                        break;
                    case Glyph.Corner:
                        using (GraphicsPath box = Theme.Rounded(new RectangleF(1.8f, 3, 12.4f, 10), 1.8f)) g.DrawPath(pen, box);
                        g.FillRectangle(brush, 8, 8, 4.2f, 3);
                        break;
                    case Glyph.Hide:
                        g.DrawLines(pen, new[] { new PointF(4.5f, 5.5f), new PointF(8, 9), new PointF(11.5f, 5.5f) });
                        g.DrawLine(pen, 3, 13, 13, 13);
                        g.DrawLine(pen, 8, 2.5f, 8, 9);
                        break;
                    case Glyph.Open:
                        g.DrawLines(pen, new[] { new PointF(9, 3), new PointF(13, 3), new PointF(13, 7) });
                        g.DrawLines(pen, new[] { new PointF(7, 13), new PointF(3, 13), new PointF(3, 9) });
                        g.DrawLine(pen, 13, 3, 9.5f, 6.5f);
                        g.DrawLine(pen, 3, 13, 6.5f, 9.5f);
                        break;
                    case Glyph.Down:
                        g.DrawLines(pen, new[] { new PointF(4.5f, 6.5f), new PointF(8, 10), new PointF(11.5f, 6.5f) });
                        break;
                    case Glyph.More:
                        foreach (float x in new[] { 3.5f, 8, 12.5f }) g.FillEllipse(brush, x - 1.2f, 6.8f, 2.4f, 2.4f);
                        break;
                }
            }
            g.Restore(before);
        }
    }

    /// <summary>Context menus in the app's colors.</summary>
    internal sealed class AppMenu : ContextMenuStrip
    {
        public AppMenu()
        {
            Font = Theme.Text(9.75f);
            Renderer = new Look();
            ShowImageMargin = true;
        }

        private sealed class Look : ToolStripProfessionalRenderer
        {
            public Look() : base(new Shades()) => RoundedEdges = false;

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? Theme.Ink : Theme.Faint;
                base.OnRenderItemText(e);
            }

            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
            {
                using (var brush = new SolidBrush(Theme.Raised)) e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                Rectangle r = e.ImageRectangle;
                Theme.Dot(e.Graphics, e.Item.Enabled ? Theme.Good : Theme.Faint, r.X + r.Width / 2f, r.Y + r.Height / 2f, Theme.S(4));
            }
        }

        private sealed class Shades : ProfessionalColorTable
        {
            public Shades() => UseSystemColors = false;
            public override Color ToolStripDropDownBackground => Theme.Raised;
            public override Color ImageMarginGradientBegin => Theme.Raised;
            public override Color ImageMarginGradientMiddle => Theme.Raised;
            public override Color ImageMarginGradientEnd => Theme.Raised;
            public override Color MenuBorder => Theme.Line;
            public override Color MenuItemBorder => Theme.Hover;
            public override Color MenuItemSelected => Theme.Hover;
            public override Color MenuItemSelectedGradientBegin => Theme.Hover;
            public override Color MenuItemSelectedGradientEnd => Theme.Hover;
            public override Color SeparatorDark => Theme.Line;
            public override Color SeparatorLight => Theme.Raised;
        }
    }
}
