using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;
using Backshift.Core;

namespace Backshift.App
{
    /// <summary>
    /// The look comes from a factory time clock: a painted metal case, cards in a rack,
    /// and stamps in violet ink, with red for anything that went wrong. Other palettes only change the paint.
    /// </summary>
    internal static class Theme
    {
        private static Palette _palette = Palette.All[0];

        public static Color Case => Hex(_palette.Case);
        public static Color CaseDark => Hex(_palette.CaseDark);
        public static Color CaseLight => Hex(_palette.CaseLight);
        public static Color Floor => Hex(_palette.Floor);
        public static Color Light => Hex(_palette.Light);
        public static Color Steel => Hex(_palette.Steel);
        public static Color Card => Hex(_palette.Card);
        public static Color CardLine => Hex(_palette.CardLine);
        public static Color Ink => Hex(_palette.Ink);
        public static Color InkSoft => Hex(_palette.InkSoft);
        public static Color Red => Hex(_palette.Red);
        public static Color RedOnCase => Hex(_palette.RedOnCase);
        public static Color Ribbon => Hex(_palette.Ribbon);
        public static Color RibbonDark => Hex(_palette.RibbonDark);
        /// <summary>Text on a button that can't be used right now.</summary>
        public static Color Faint => Mix(Steel, Case, 0.35);

        /// <summary>Picks the colors for everything made from here on.</summary>
        public static void Use(Palette palette) => _palette = palette;

        /// <summary>Picks the colors and repaints what's already on screen.</summary>
        public static void Use(Palette palette, Control window)
        {
            if (palette == _palette) return;
            var swap = new Dictionary<int, Color>();
            for (int i = 0; i < palette.Colors.Length; i++) swap[Hex(_palette.Colors[i]).ToArgb()] = Hex(palette.Colors[i]);
            _palette = palette;
            Repaint(window, swap);
            window.Invalidate(true);
        }

        // Every control got its colors from the old palette, so each one can be looked up in the new.
        private static void Repaint(Control control, Dictionary<int, Color> swap)
        {
            if (swap.TryGetValue(control.BackColor.ToArgb(), out Color back)) control.BackColor = back;
            if (swap.TryGetValue(control.ForeColor.ToArgb(), out Color fore)) control.ForeColor = fore;
            if (control is ClockButton button && swap.TryGetValue(button.Behind.ToArgb(), out Color behind)) button.Behind = behind;
            foreach (Control child in control.Controls) Repaint(child, swap);
        }

        private static Color Mix(Color a, Color b, double part) => Color.FromArgb(
            (int)(a.R + (b.R - a.R) * part), (int)(a.G + (b.G - a.G) * part), (int)(a.B + (b.B - a.B) * part));

        private static readonly float Scale = ReadScale();
        private static readonly bool HasBahnschrift = new InstalledFontCollection().Families.Any(f => f.Name == "Bahnschrift");

        /// <summary>Turns a size in design pixels into one for this screen.</summary>
        public static int S(double pixels) => (int)Math.Round(pixels * Scale);

        public static Font Text(float points, FontStyle style = FontStyle.Regular) => new Font("Segoe UI", points, style);

        /// <summary>For headings and stamped times.</summary>
        public static Font Stamp(float points) =>
            HasBahnschrift ? new Font("Bahnschrift", points) : new Font("Segoe UI", points, FontStyle.Bold);

        /// <summary>False when the person has turned off animations in Windows.</summary>
        public static bool Animates => SystemInformation.IsMenuAnimationEnabled;

        public static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d - 1, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d - 1, r.Bottom - d - 1, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d - 1, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

        private static float ReadScale()
        {
            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero)) return screen.DpiX / 96f;
        }
    }

    internal enum ButtonLook
    {
        /// <summary>The one main action.</summary>
        Main,
        /// <summary>Main action while something is running.</summary>
        Outline,
        /// <summary>Text on the case.</summary>
        Quiet,
        /// <summary>An empty place in the card rack.</summary>
        Slot
    }

    /// <summary>A real button for keyboard and screen readers, drawn in the app's own style.</summary>
    internal sealed class ClockButton : Button
    {
        private readonly ButtonLook _look;
        private bool _hover, _down;

        public ClockButton(string text, ButtonLook look)
        {
            _look = look;
            Text = text;
            Font = look == ButtonLook.Main || look == ButtonLook.Outline ? Theme.Stamp(13) : Theme.Text(9.75f);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Cursor = Cursors.Hand;
        }

        /// <summary>The background this button sits on.</summary>
        public Color Behind { get; set; } = Theme.Case;

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Behind);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle area = ClientRectangle;
            bool active = Enabled && (_hover || _down);

            using (GraphicsPath shape = Theme.Rounded(area, Theme.S(4)))
            {
                Color fill = _look == ButtonLook.Main ? (active ? Theme.RibbonDark : Theme.Ribbon)
                    : _look == ButtonLook.Slot ? (active ? Theme.CaseLight : Theme.Floor)
                    : active ? Theme.CaseLight : Behind;
                if (!Enabled) fill = _look == ButtonLook.Main ? Theme.CaseLight : Behind;
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, shape);
                if (_look == ButtonLook.Outline || _look == ButtonLook.Slot)
                    using (var pen = new Pen(_look == ButtonLook.Slot ? Theme.CaseLight : Theme.Steel, Theme.S(1.5))) g.DrawPath(pen, shape);
            }

            Color color = !Enabled ? Theme.Faint : _look == ButtonLook.Quiet || _look == ButtonLook.Slot ? Theme.Steel : Theme.Light;
            if (active) color = Theme.Light;
            TextRenderer.DrawText(g, Text, Font, area, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            if (Focused && ShowFocusCues)
            {
                Rectangle ring = Rectangle.Inflate(area, -Theme.S(3), -Theme.S(3));
                using (GraphicsPath shape = Theme.Rounded(ring, Theme.S(3)))
                using (var pen = new Pen(Theme.Light, Theme.S(1.5))) g.DrawPath(pen, shape);
            }
        }
    }
}
