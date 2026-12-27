using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Backshift.Core;

namespace Backshift.App
{
    /// <summary>One program in the list: its icon, its name and what it's doing.</summary>
    internal sealed class ProgramRow : Button
    {
        private readonly Bitmap _icon;
        private ProgramStatus _status;
        private bool _hover;
        private string _line = "", _more = "";

        public ProgramRow(ProgramEntry entry)
        {
            Entry = entry;
            Font = Theme.Strong(10);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            _icon = FindIcon(entry);
            Describe();
        }

        public ProgramEntry Entry { get; }

        public bool IsUp => _status != null &&
            (_status.State == ProgramState.Running || _status.State == ProgramState.Opened || _status.State == ProgramState.Starting);

        public int FittingHeight => Theme.S(_more.Length > 0 ? 80 : 62);

        private bool IsTrouble => _status != null && (_status.State == ProgramState.Closed || _status.State == ProgramState.Failed);

        public void Show(ProgramStatus status)
        {
            _status = status;
            Describe();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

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
            const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            Graphics g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Side);
            Theme.Box(g, ClientRectangle, 10, _hover ? Theme.Hover : Theme.Raised);
            bool isOff = Entry.IsOff && !IsUp;

            var tile = new Rectangle(Theme.S(12), Theme.S(13), Theme.S(36), Theme.S(36));
            if (_icon != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(_icon, Rectangle.Inflate(tile, -Theme.S(2), -Theme.S(2)));
            }
            else
            {
                Theme.Box(g, tile, 8, isOff ? Theme.Line : Theme.Accent);
                using (Font letter = Theme.Strong(12))
                    TextRenderer.DrawText(g, Entry.Name.Length == 0 ? "?" : char.ToUpper(Entry.Name[0]).ToString(), letter, tile, isOff ? Theme.Ink : Theme.OnAccent,
                        flags | TextFormatFlags.HorizontalCenter);
            }

            int left = tile.Right + Theme.S(12), width = Width - left - Theme.S(_hover ? 34 : 10);
            TextRenderer.DrawText(g, Entry.Name, Font, new Rectangle(left, Theme.S(10), width, Theme.S(22)), isOff ? Theme.Soft : Theme.Ink, flags);
            Color state = IsTrouble ? Theme.Bad : IsUp ? Theme.Good : Theme.Soft;
            int dot = IsTrouble || IsUp ? Theme.S(13) : 0;
            if (dot > 0) Theme.Dot(g, state, left + Theme.S(4), Theme.S(42), Theme.S(3.5));
            using (Font small = Theme.Text(9))
            {
                var place = new Rectangle(left + dot, Theme.S(32), width - dot, Theme.S(19));
                TextRenderer.DrawText(g, _line, small, place, state, flags);
                place = new Rectangle(left, Theme.S(51), width, Theme.S(19));
                if (_more.Length > 0) TextRenderer.DrawText(g, _more, small, place, Theme.Soft, flags);
            }

            if (_hover) Icons.Draw(g, Glyph.More, Theme.Soft, new Rectangle(Width - Theme.S(26), (Height - Theme.S(16)) / 2, Theme.S(16), Theme.S(16)));
            if (Focused && ShowFocusCues) AppButton.FocusRing(g, ClientRectangle, Theme.Accent);
        }

        /// <summary>The program's own icon. Links and files that can't be read get a letter instead.</summary>
        private static Bitmap FindIcon(ProgramEntry entry)
        {
            try
            {
                string path = Environment.ExpandEnvironmentVariables(entry.Target);
                // A shared folder that's offline would hold up the window.
                if (path.Contains("://") || path.StartsWith(@"\\") || !File.Exists(path)) return null;
                using (Icon icon = Icon.ExtractAssociatedIcon(path)) return icon?.ToBitmap();
            }
            catch (Exception e) when (e is ArgumentException || e is IOException || e is UnauthorizedAccessException ||
                e is System.ComponentModel.Win32Exception || e is NotSupportedException)
            {
                return null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _icon?.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>The left side: the programs, a place for one more, and the main button.</summary>
    internal sealed class Sidebar : Pane
    {
        private readonly List<ProgramRow> _rows = new List<ProgramRow>();
        private readonly Label _heading = new Words { Text = "Programs", AutoSize = true, ForeColor = Theme.Ink, Font = Theme.Strong(12) };

        public Sidebar()
        {
            BackColor = Theme.Side;
            Width = Theme.S(284);
            List = new Pane { AutoScroll = true, BackColor = Theme.Side };
            List.Controls.Add(Add);
            Controls.AddRange(new Control[] { _heading, Presets, List, NewVersion, Schedule, Settings, Main, Stop });
            List.Layout += (s, e) => LayoutList();
        }

        public Panel List { get; }
        public AppButton Presets { get; } = new AppButton("Presets", ButtonLook.Quiet, Glyph.Down) { GlyphLast = true };
        public AppButton Add { get; } = new AppButton("Add program", ButtonLook.Slot, Glyph.Plus);
        /// <summary>Only there when a newer version is ready.</summary>
        public AppButton NewVersion { get; } = new AppButton("", ButtonLook.Plain, Glyph.Hide) { Visible = false };
        public AppButton Schedule { get; } = new AppButton("Schedule", ButtonLook.Quiet, Glyph.Clock);
        public AppButton Settings { get; } = new AppButton("Settings", ButtonLook.Quiet, Glyph.Sliders);
        public AppButton Main { get; } = new AppButton("Start", ButtonLook.Main, Glyph.Play);
        public AppButton Stop { get; } = new AppButton("Stop", ButtonLook.Plain, Glyph.Stop) { Visible = false, Font = Theme.Strong(10.5f) };

        // Visible is false for everything while the window itself is hidden, so it can't be asked during layout.
        private bool HasUpdate { get; set; }

        /// <summary>Shows the button with this text, or takes it away.</summary>
        public void ShowUpdate(string text, bool canPress)
        {
            HasUpdate = NewVersion.Visible = text != null;
            NewVersion.Enabled = canPress;
            if (text != null && NewVersion.Text != text) NewVersion.Text = text;
        }

        public event Action<ProgramRow> RowClicked;

        public void Fill(IEnumerable<ProgramEntry> entries)
        {
            List.SuspendLayout();
            foreach (ProgramRow row in _rows)
            {
                List.Controls.Remove(row);
                row.Dispose();
            }
            _rows.Clear();
            int tab = 0;
            foreach (ProgramEntry entry in entries)
            {
                var row = new ProgramRow(entry) { TabIndex = tab++ };
                row.Click += (s, e) => RowClicked?.Invoke(row);
                _rows.Add(row);
                List.Controls.Add(row);
            }
            Add.TabIndex = tab;
            List.ResumeLayout();
            List.PerformLayout();
        }

        public void Show(Func<string, ProgramStatus> statusOf)
        {
            foreach (ProgramRow row in _rows) row.Show(statusOf(row.Entry.Id));
            if (_rows.Any(r => r.Height != r.FittingHeight)) List.PerformLayout();
        }

        private void LayoutList()
        {
            int side = Theme.S(14), width = List.ClientSize.Width - 2 * side, y = List.AutoScrollPosition.Y + Theme.S(2);
            foreach (ProgramRow row in _rows)
            {
                row.SetBounds(side, y, width, row.FittingHeight);
                y = row.Bottom + Theme.S(8);
            }
            Add.SetBounds(side, y, width, Theme.S(44));
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Stop == null || List == null) return;
            int side = Theme.S(14), wide = Width - 2 * side - 1, top = Theme.S(52);
            _heading.Location = new Point(side - Theme.S(1), (top - _heading.Height) / 2);
            int room = wide - _heading.Width - Theme.S(8), presets = Math.Min(room, Presets.FittingWidth);
            Presets.SetBounds(side + wide - presets, (top - Theme.S(32)) / 2, presets, Theme.S(32));

            var main = new Rectangle(side, Height - Theme.S(16 + 46), wide, Theme.S(46));
            Main.Bounds = Stop.Bounds = main;
            int half = (wide - Theme.S(8)) / 2, y = main.Top - Theme.S(8 + 36);
            Schedule.SetBounds(side, y, half, Theme.S(36));
            Settings.SetBounds(side + wide - half, y, half, Theme.S(36));
            if (HasUpdate)
            {
                y -= Theme.S(8 + 38);
                NewVersion.SetBounds(side, y, wide, Theme.S(38));
            }
            List.SetBounds(0, top, Width - 1, Math.Max(0, y - Theme.S(8) - top));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Line)) e.Graphics.DrawLine(pen, Width - 1, 0, Width - 1, Height);
        }
    }
}
