using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Backshift.Core;

namespace Backshift.App
{
    /// <summary>
    /// One program as a time card. Stamped with the time it came in, and raised out of the rack
    /// while it runs, so a glance along the rack shows what's working.
    /// </summary>
    internal sealed class ProgramCard : Button
    {
        private ProgramStatus _status;
        private bool _hover;

        public ProgramCard(ProgramEntry entry)
        {
            Entry = entry;
            Font = Theme.Text(10.5f, FontStyle.Bold);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Describe();
        }

        public ProgramEntry Entry { get; }

        public bool IsUp => _status != null &&
            (_status.State == ProgramState.Running || _status.State == ProgramState.Opened || _status.State == ProgramState.Starting);

        private bool IsTrouble => _status != null && (_status.State == ProgramState.Closed || _status.State == ProgramState.Failed);

        public void Show(ProgramStatus status)
        {
            _status = status;
            Describe();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        private string _line = "", _more = "";

        private void Describe()
        {
            string line = Entry.IsOff && (_status == null || _status.State == ProgramState.Off) ? "Switched off" : Say.Status(_status, DateTime.UtcNow);
            string more = Say.Reopened(_status?.Reopened ?? 0);
            if (line == _line && more == _more) return;
            _line = line;
            _more = more;
            AccessibleName = Entry.Name + ", " + line + (more.Length > 0 ? ", " + more : "");
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.CaseDark);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = ClientSize.Width - 1, h = ClientSize.Height + Theme.S(4), cut = Theme.S(16), pad = Theme.S(14);

            // A time card has one cut corner, so it only fits the clock the right way round.
            using (var card = new GraphicsPath())
            {
                card.AddLines(new[] { new Point(0, 0), new Point(w - cut, 0), new Point(w, cut), new Point(w, h), new Point(0, h) });
                card.CloseFigure();
                using (var fill = new SolidBrush(_hover ? Color.White : Theme.Card)) g.FillPath(fill, card);
            }

            var name = new Rectangle(pad, Theme.S(9), w - pad - cut, Theme.S(22));
            TextRenderer.DrawText(g, Entry.Name, Font, name, Entry.IsOff && !IsUp ? Theme.InkSoft : Theme.Ink,
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            using (var line = new Pen(Theme.CardLine)) g.DrawLine(line, pad, Theme.S(36), w - pad, Theme.S(36));

            using (Font stamp = Theme.Stamp(10.5f))
            {
                var place = new Rectangle(pad, Theme.S(42), w - 2 * pad, Theme.S(20));
                Color color = IsTrouble ? Theme.Red : IsUp ? Theme.Ink : Theme.InkSoft;
                TextRenderer.DrawText(g, _line, stamp, place, color,
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                if (_more.Length > 0)
                {
                    place.Offset(0, Theme.S(20));
                    using (Font small = Theme.Text(8.5f))
                        TextRenderer.DrawText(g, _more, small, place, Theme.Red,
                            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                }
            }

            if (Focused && ShowFocusCues)
                using (var pen = new Pen(Theme.Ribbon, Theme.S(2)))
                    g.DrawRectangle(pen, Theme.S(4), Theme.S(4), w - cut - Theme.S(4), Theme.S(28));
        }
    }

    /// <summary>The strip at the bottom: a card per program, a place for one more, and the main button.</summary>
    internal sealed class Rack : Panel
    {
        private const int CardHeight = 96, UpTop = 12, DownTop = 28;

        private readonly List<ProgramCard> _cards = new List<ProgramCard>();
        private readonly Panel _lip = new Panel { BackColor = Theme.Case };
        private readonly Timer _motion = new Timer { Interval = 15 };

        public Rack()
        {
            BackColor = Theme.CaseDark;
            DoubleBuffered = true;
            Height = Theme.S(108);
            Add = new ClockButton("Add program", ButtonLook.Slot) { Behind = Theme.CaseDark };
            Main = new ClockButton("Start", ButtonLook.Main) { Behind = Theme.CaseDark };
            Stop = new ClockButton("Stop", ButtonLook.Outline) { Behind = Theme.CaseDark, Visible = false };
            Controls.AddRange(new Control[] { _lip, Main, Stop, Add });
            _motion.Tick += (s, e) => Move();
        }

        public ClockButton Add { get; }
        public ClockButton Main { get; }
        public ClockButton Stop { get; }

        public event Action<ProgramCard> CardClicked;

        public void Fill(IEnumerable<ProgramEntry> entries)
        {
            SuspendLayout();
            foreach (ProgramCard card in _cards)
            {
                Controls.Remove(card);
                card.Dispose();
            }
            _cards.Clear();
            int tab = 0;
            foreach (ProgramEntry entry in entries)
            {
                var card = new ProgramCard(entry) { TabIndex = tab++, Top = Theme.S(DownTop) };
                card.Click += (s, e) => CardClicked?.Invoke(card);
                _cards.Add(card);
                Controls.Add(card);
            }
            Add.TabIndex = tab++;
            Main.TabIndex = tab++;
            Stop.TabIndex = tab;
            _lip.BringToFront();
            ResumeLayout();
            PerformLayout();
        }

        public void Show(Func<string, ProgramStatus> statusOf)
        {
            foreach (ProgramCard card in _cards) card.Show(statusOf(card.Entry.Id));
            if (_cards.Any(c => c.Top != Target(c))) _motion.Start();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Main == null) return;
            int side = Theme.S(20), gap = Theme.S(10), lip = Theme.S(10);
            _lip.SetBounds(0, Height - lip, Width, lip);

            var main = new Rectangle(Width - side - Theme.S(132), Theme.S(26), Theme.S(132), Theme.S(52));
            Main.Bounds = main;
            Stop.Bounds = main;

            int addWidth = Theme.S(120);
            int room = main.Left - Theme.S(24) - side - addWidth;
            int width = _cards.Count == 0 ? 0 : Math.Max(Theme.S(96), Math.Min(Theme.S(210), room / _cards.Count - gap));
            int x = side;
            foreach (ProgramCard card in _cards)
            {
                card.SetBounds(x, card.Top, width, Theme.S(CardHeight));
                x += width + gap;
            }
            Add.SetBounds(x, Theme.S(DownTop), addWidth, Height - Theme.S(DownTop) - lip - Theme.S(8));
        }

        private static int Target(ProgramCard card) => Theme.S(card.IsUp ? UpTop : DownTop);

        private new void Move()
        {
            bool moving = false;
            foreach (ProgramCard card in _cards)
            {
                int left = Target(card) - card.Top;
                if (left == 0) continue;
                card.Top += Theme.Animates ? Math.Sign(left) * Math.Max(1, Math.Abs(left) / 3) : left;
                moving = true;
            }
            if (!moving) _motion.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _motion.Dispose();
            base.Dispose(disposing);
        }
    }
}
