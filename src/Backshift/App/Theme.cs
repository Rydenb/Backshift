using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace Backshift.App
{
    /// <summary>
    /// The look comes from a factory time clock: a painted metal case, cards in a rack,
    /// and stamps in violet ink, with red for anything that went wrong.
    /// </summary>
    internal static class Theme
    {
        public static readonly Color Case = Hex(0x2F3F3D);
        public static readonly Color CaseDark = Hex(0x243230);
        public static readonly Color CaseLight = Hex(0x4A5F5B);
        public static readonly Color Floor = Hex(0x172020);
        public static readonly Color Light = Hex(0xF3F7F5);
        public static readonly Color Steel = Hex(0xC2CFCA);
        public static readonly Color Card = Hex(0xE3EBE6);
        public static readonly Color CardLine = Hex(0xB7C6BF);
        public static readonly Color Ink = Hex(0x2A2E78);
        public static readonly Color InkSoft = Hex(0x535889);
        public static readonly Color Red = Hex(0xAE2219);
        public static readonly Color RedOnCase = Hex(0xFFB5A9);
        public static readonly Color Ribbon = Hex(0x5560D9);
        public static readonly Color RibbonDark = Hex(0x434DBE);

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

            Color color = !Enabled ? Color.FromArgb(0x8F, 0xA0, 0x9B) : _look == ButtonLook.Quiet || _look == ButtonLook.Slot ? Theme.Steel : Theme.Light;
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
