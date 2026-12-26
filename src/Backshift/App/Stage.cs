using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Backshift.App
{
    /// <summary>
    /// The middle of the window: the picture of the second desktop, with a cover over it
    /// that shows a message and a clock while there's nothing to see.
    /// </summary>
    internal sealed class Stage : Panel
    {
        private readonly Cover _cover = new Cover { Dock = DockStyle.Fill };
        private Size _shape = new Size(16, 9);
        private bool _controlling;

        public Stage()
        {
            BackColor = Theme.Floor;
            DoubleBuffered = true;
            ResizeRedraw = true;
            // Never hidden, only covered. The Remote Desktop control can't start in a hidden panel.
            Picture = new Panel { BackColor = Theme.Floor };
            Controls.AddRange(new Control[] { _cover, Picture });
            // The picture's own window is disabled while watching, so its clicks land here.
            Picture.MouseDown += (s, e) => OnMouseDown(e);
            Picture.MouseDoubleClick += (s, e) => OnMouseDoubleClick(e);
        }

        /// <summary>Holds the second desktop, always in the right proportions.</summary>
        public Panel Picture { get; }
        public ClockButton Action => _cover.Action;
        public ClockButton Second => _cover.Second;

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
            _cover.Fill(title, detail ?? "", isProblem, action, second);
            _cover.Visible = true;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Picture == null) return;
            int edge = IsBare ? 0 : Theme.S(4);
            int width = Math.Max(1, Width - 2 * edge), height = Math.Max(1, Height - 2 * edge);
            double scale = Math.Min((double)width / _shape.Width, (double)height / _shape.Height);
            var size = new Size(Math.Max(1, (int)(_shape.Width * scale)), Math.Max(1, (int)(_shape.Height * scale)));
            Picture.Bounds = new Rectangle((Width - size.Width) / 2, (Height - size.Height) / 2, size.Width, size.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!_controlling) return;
            using (var frame = new SolidBrush(Theme.Ribbon))
                e.Graphics.FillRectangle(frame, Rectangle.Inflate(Picture.Bounds, Theme.S(4), Theme.S(4)));
        }

        private sealed class Cover : Panel
        {
            private readonly Label _title = new Label { ForeColor = Theme.Light, Font = Theme.Stamp(21), AutoSize = true };
            private readonly Label _detail = new Label { ForeColor = Theme.Steel, Font = Theme.Text(11.25f), AutoSize = true };
            private readonly Timer _clock = new Timer { Interval = 5000 };

            public Cover()
            {
                BackColor = Theme.Floor;
                DoubleBuffered = true;
                ResizeRedraw = true;
                Action = new ClockButton("", ButtonLook.Main) { Behind = Theme.Floor, Visible = false };
                Second = new ClockButton("", ButtonLook.Quiet) { Behind = Theme.Floor, Visible = false };
                Controls.AddRange(new Control[] { _title, _detail, Action, Second });
                _clock.Tick += (s, e) =>
                {
                    if (Visible && HasClock) Invalidate(ClockArea);
                };
                _clock.Start();
            }

            public ClockButton Action { get; }
            public ClockButton Second { get; }

            public void Fill(string title, string detail, bool isProblem, string action, string second)
            {
                if (_title.Text == title && _detail.Text == detail && Action.Text == (action ?? "") && Second.Text == (second ?? "")) return;
                _title.Text = title;
                _title.ForeColor = isProblem ? Theme.RedOnCase : Theme.Light;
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
                if (Second == null) return;
                bool hasAction = Action.Text.Length > 0, hasSecond = Second.Text.Length > 0;
                int left = Theme.S(56);
                int room = Math.Max(Theme.S(260), (HasClock ? ClockArea.Left : Width) - left - Theme.S(40));
                _title.MaximumSize = new Size(room, 0);
                _detail.MaximumSize = new Size(Math.Min(room, Theme.S(520)), 0);
                int buttons = hasAction || hasSecond ? Theme.S(44 + 22) : 0;
                int y = Math.Max(Theme.S(24), (Height - _title.Height - Theme.S(10) - _detail.Height - buttons) / 2);
                _title.Location = new Point(left - Theme.S(3), y);
                y += _title.Height + Theme.S(10);
                _detail.Location = new Point(left, y);
                y += _detail.Height + Theme.S(22);
                int x = left;
                foreach (ClockButton button in new[] { Action, Second })
                {
                    if (button.Text.Length == 0) continue;
                    button.SetBounds(x, y, TextRenderer.MeasureText(button.Text, button.Font).Width + Theme.S(36), Theme.S(44));
                    x += button.Width + Theme.S(8);
                }
            }

            private bool HasClock => Width > Theme.S(860) && Height > Theme.S(300);

            private Rectangle ClockArea
            {
                get
                {
                    int size = Math.Min(Theme.S(300), Height - Theme.S(100));
                    return new Rectangle(Width - size - Theme.S(80), (Height - size) / 2, size, size);
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                if (HasClock) DrawClock(e.Graphics, ClockArea, DateTime.Now);
            }

            /// <summary>The clock on the wall, with the real time.</summary>
            private static void DrawClock(Graphics g, Rectangle area, DateTime now)
            {
                var center = new PointF(area.X + area.Width / 2f, area.Y + area.Height / 2f);
                float radius = area.Width / 2f - Theme.S(4);
                using (var rim = new SolidBrush(Theme.CaseLight)) g.FillEllipse(rim, center.X - radius, center.Y - radius, 2 * radius, 2 * radius);
                float inner = radius - Theme.S(9);
                using (var face = new SolidBrush(Theme.Card)) g.FillEllipse(face, center.X - inner, center.Y - inner, 2 * inner, 2 * inner);

                using (var hour = new Pen(Theme.Ink, Theme.S(4)))
                using (var minute = new Pen(Theme.CardLine, Theme.S(1.5)))
                {
                    for (int i = 0; i < 60; i++)
                    {
                        bool isHour = i % 5 == 0;
                        DrawHand(g, isHour ? hour : minute, center, i * 6, inner * (isHour ? 0.80f : 0.88f), inner * 0.93f);
                    }
                }
                using (var hour = new Pen(Theme.Ink, Theme.S(8)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    DrawHand(g, hour, center, (now.Hour % 12 + now.Minute / 60.0) * 30, 0, inner * 0.50f);
                using (var minute = new Pen(Theme.Ink, Theme.S(5)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    DrawHand(g, minute, center, now.Minute * 6, 0, inner * 0.76f);
                float hub = Theme.S(8);
                using (var brush = new SolidBrush(Theme.Red)) g.FillEllipse(brush, center.X - hub, center.Y - hub, 2 * hub, 2 * hub);
            }

            private static void DrawHand(Graphics g, Pen pen, PointF center, double degrees, float from, float to)
            {
                double angle = (degrees - 90) * Math.PI / 180;
                float x = (float)Math.Cos(angle), y = (float)Math.Sin(angle);
                g.DrawLine(pen, center.X + x * from, center.Y + y * from, center.X + x * to, center.Y + y * to);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) _clock.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
