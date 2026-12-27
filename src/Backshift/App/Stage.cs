using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Backshift.App
{
    /// <summary>
    /// The middle of the window: the picture of the second desktop, with a cover over it
    /// that shows a message while there's nothing to see.
    /// </summary>
    internal sealed class Stage : Panel
    {
        private readonly Cover _cover = new Cover { Dock = DockStyle.Fill };
        private Size _shape = new Size(16, 9);
        private bool _controlling;

        public Stage()
        {
            BackColor = Theme.Stage;
            DoubleBuffered = true;
            ResizeRedraw = true;
            // Never hidden, only covered. The Remote Desktop control can't start in a hidden panel.
            Picture = new Panel { BackColor = Theme.Stage };
            Controls.AddRange(new Control[] { _cover, Picture });
            // The picture's own window is disabled while watching, so its clicks land here.
            Picture.MouseDown += (s, e) => OnMouseDown(e);
            Picture.MouseDoubleClick += (s, e) => OnMouseDoubleClick(e);
        }

        /// <summary>Holds the second desktop, always in the right proportions.</summary>
        public Panel Picture { get; }
        public AppButton Action => _cover.Action;
        public AppButton Second => _cover.Second;

        /// <summary>In the small corner window the picture goes all the way to the edges.</summary>
        public bool IsBare { get; set; }

        public Size Shape
        {
            set
            {
                _shape = value;
                PerformLayout();
            }
        }

        /// <summary>Draws a frame around the picture while the person's mouse is in it.</summary>
        public bool Controlling
        {
            set
            {
                if (_controlling == value) return;
                _controlling = value;
                Invalidate();
            }
        }

        public void ShowPicture() => _cover.Visible = false;

        public void ShowMessage(string title, string detail, bool isProblem, string action, string second)
        {
            _cover.Fill(title ?? "", detail ?? "", isProblem, action, second);
            _cover.Visible = true;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Picture == null) return;
            Picture.Bounds = Fit();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!_controlling) return;
            using (var frame = new SolidBrush(Theme.Accent))
                e.Graphics.FillRectangle(frame, Rectangle.Inflate(Picture.Bounds, Theme.S(3), Theme.S(3)));
        }

        /// <summary>The space for the picture or for the box behind a message.</summary>
        private Rectangle Room => IsBare ? ClientRectangle
            : new Rectangle(Theme.S(16), Theme.S(4), Math.Max(1, Width - Theme.S(32)), Math.Max(1, Height - Theme.S(20)));

        private Rectangle Fit()
        {
            Rectangle room = Room;
            double scale = Math.Max(0, Math.Min((double)room.Width / _shape.Width, (double)room.Height / _shape.Height));
            var size = new Size(Math.Max(1, (int)(_shape.Width * scale)), Math.Max(1, (int)(_shape.Height * scale)));
            return new Rectangle(room.X + (room.Width - size.Width) / 2, room.Y + (room.Height - size.Height) / 2, size.Width, size.Height);
        }

        private sealed class Cover : Panel
        {
            private readonly Label _title = new Label { ForeColor = Theme.Ink, BackColor = Theme.Side, Font = Theme.Strong(18), UseMnemonic = false, TextAlign = ContentAlignment.MiddleCenter };
            private readonly Label _detail = new Label { ForeColor = Theme.Soft, BackColor = Theme.Side, Font = Theme.Text(10.5f), UseMnemonic = false, TextAlign = ContentAlignment.MiddleCenter };
            private readonly AppButton[] _buttons;
            private Rectangle _drawing;
            private bool _isProblem;

            public Cover()
            {
                // The buttons take their background from here. Only the edge around the box shows the stage.
                BackColor = Theme.Side;
                DoubleBuffered = true;
                ResizeRedraw = true;
                _buttons = new[] { Action, Second };
                Controls.AddRange(new Control[] { _title, _detail, Action, Second });
            }

            public AppButton Action { get; } = new AppButton("", ButtonLook.Main) { Visible = false };
            public AppButton Second { get; } = new AppButton("", ButtonLook.Plain) { Visible = false };

            public void Fill(string title, string detail, bool isProblem, string action, string second)
            {
                if (_title.Text == title && _detail.Text == detail && Action.Text == (action ?? "") && Second.Text == (second ?? "")) return;
                _isProblem = isProblem;
                _title.Text = title;
                _title.ForeColor = isProblem ? Theme.Bad : Theme.Ink;
                _detail.Text = detail;
                Action.Text = action ?? "";
                Action.Visible = action != null;
                Second.Text = second ?? "";
                Second.Visible = second != null;
                PerformLayout();
                Invalidate();
            }

            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                if (_buttons == null) return;
                int room = Math.Max(Theme.S(240), Width - Theme.S(96));
                _title.Size = Needed(_title, Math.Min(room, Theme.S(620)));
                _detail.Size = Needed(_detail, Math.Min(room, Theme.S(480)));
                AppButton[] shown = _buttons.Where(b => b.Text.Length > 0).ToArray();

                int text = _title.Height + Theme.S(8) + _detail.Height + (shown.Length > 0 ? Theme.S(24 + 42) : 0);
                var picture = new Size(Theme.S(190), Theme.S(118));
                bool fits = text + picture.Height + Theme.S(28 + 48) < Height;
                int y = Math.Max(Theme.S(16), (Height - text - (fits ? picture.Height + Theme.S(28) : 0)) / 2);
                _drawing = fits ? new Rectangle((Width - picture.Width) / 2, y, picture.Width, picture.Height) : Rectangle.Empty;
                if (fits) y += picture.Height + Theme.S(28);

                _title.Location = new Point((Width - _title.Width) / 2, y);
                y += _title.Height + Theme.S(8);
                _detail.Location = new Point((Width - _detail.Width) / 2, y);
                y += _detail.Height + Theme.S(24);
                int x = (Width - shown.Sum(b => b.FittingWidth) - Theme.S(8) * Math.Max(0, shown.Length - 1)) / 2;
                foreach (AppButton button in shown)
                {
                    button.SetBounds(x, y, button.FittingWidth, Theme.S(42));
                    x += button.Width + Theme.S(8);
                }
            }

            private static Size Needed(Label label, int width) => label.Text.Length == 0 ? Size.Empty
                : new Size(width, TextRenderer.MeasureText(label.Text, label.Font, new Size(width - Theme.S(12), 0), TextFormatFlags.WordBreak).Height + Theme.S(2));

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Theme.Stage);
                if (Parent is Stage stage) Theme.Box(g, stage.Room, 12, Theme.Side, Theme.Line);
                if (!_drawing.IsEmpty) DrawScreens(g, _drawing, _isProblem);
            }

            /// <summary>What the app does: the macro's desktop at work behind yours, and your mouse still on your own.</summary>
            private static void DrawScreens(Graphics g, Rectangle area, bool isProblem)
            {
                Rectangle At(double x, double y, double width, double height) =>
                    new Rectangle(area.X + Theme.S(x), area.Y + Theme.S(y), Theme.S(width), Theme.S(height));

                Color light = isProblem ? Theme.Line : Theme.Mix(Theme.Accent, Theme.OnAccent, 0.3);
                Theme.Box(g, At(56, 0, 134, 86), 9, isProblem ? Theme.Hover : Theme.Accent);
                Theme.Box(g, At(66, 11, 72, 50), 4, light);
                Theme.Box(g, At(145, 11, 35, 28), 4, light);

                Theme.Box(g, At(-4, 28, 140, 92), 12, Theme.Side);
                Theme.Box(g, At(0, 32, 132, 84), 9, Theme.Raised, Theme.Line, 2);
                Theme.Box(g, At(12, 44, 46, 6), 3, Theme.Line);
                Theme.Box(g, At(12, 56, 74, 6), 3, Theme.Line);
                Theme.Box(g, At(12, 68, 60, 6), 3, Theme.Line);

                PointF[] arrow = new[] { new[] { 84.0, 66 }, new[] { 84.0, 97 }, new[] { 91.5, 90 }, new[] { 96.5, 101 }, new[] { 102.0, 98.5 }, new[] { 97.0, 88 }, new[] { 107.0, 87 } }
                    .Select(p => new PointF(area.X + Theme.S(p[0]), area.Y + Theme.S(p[1]))).ToArray();
                using (var fill = new SolidBrush(Theme.Ink))
                using (var edge = new Pen(Theme.Raised, Theme.S(4)) { LineJoin = LineJoin.Round })
                {
                    g.DrawPolygon(edge, arrow);
                    g.FillPolygon(fill, arrow);
                }
            }
        }
    }
}
