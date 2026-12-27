using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Backshift.Core;

namespace Backshift.App
{
    internal enum ButtonLook
    {
        /// <summary>The one main action.</summary>
        Main,
        /// <summary>Any other action that needs to look like a button.</summary>
        Plain,
        /// <summary>Text until the mouse is over it.</summary>
        Quiet,
        /// <summary>An empty place in the list.</summary>
        Slot
    }

    // Windows leaves transparent what a program fills the usual way. That only shows with tools that make
    // windows see-through, and then the buttons look like dark blocks. These fill everything with a solid color.

    internal class Pane : Panel
    {
        public Pane() => DoubleBuffered = true;
        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(BackColor);
    }

    internal sealed class Words : Label
    {
        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(BackColor);
    }

    internal sealed class Flow : FlowLayoutPanel
    {
        public Flow() => DoubleBuffered = true;
        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(BackColor);
    }

    internal sealed class Rows : TableLayoutPanel
    {
        public Rows() => DoubleBuffered = true;
        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(BackColor);
    }

    /// <summary>A real button for keyboard and screen readers, drawn in the app's own style.</summary>
    internal class AppButton : Button
    {
        private const TextFormatFlags OneLine = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
            TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        private readonly ButtonLook _look;

        public AppButton(string text, ButtonLook look, Glyph glyph = Glyph.None)
        {
            _look = look;
            Glyph = glyph;
            Text = text;
            Font = look == ButtonLook.Main ? Theme.Strong(10.5f) : Theme.Text(9.75f);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Cursor = Cursors.Hand;
        }

        protected Glyph Glyph { get; }
        protected bool IsHot { get; private set; }

        /// <summary>Puts the icon after the text, for buttons that open a menu.</summary>
        public bool GlyphLast { get; set; }

        /// <summary>The width its text and icon need.</summary>
        public int FittingWidth => ContentWidth + Theme.S(_look == ButtonLook.Quiet ? 20 : 32);

        private int GlyphSpace => Glyph == Glyph.None ? 0 : Theme.S(Text.Length == 0 ? 16 : 24);
        private int ContentWidth => GlyphSpace + (Text.Length == 0 ? 0 : TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), OneLine).Width);

        protected override void OnMouseEnter(EventArgs e) { IsHot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { IsHot = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Side);
            Rectangle area = ClientRectangle;
            bool hot = Enabled && IsHot;

            if (_look == ButtonLook.Main) Theme.Box(g, area, 8, !Enabled ? Theme.Raised : hot ? Theme.AccentHover : Theme.Accent);
            else if (_look == ButtonLook.Plain) Theme.Box(g, area, 8, hot ? Theme.Hover : Theme.Raised, Theme.Line);
            else if (_look == ButtonLook.Slot) Theme.Box(g, area, 8, hot ? Theme.Raised : Parent?.BackColor ?? Theme.Side, Theme.Line);
            else if (hot) Theme.Box(g, area, 8, Theme.Hover);

            Color color = !Enabled ? Theme.Faint : _look == ButtonLook.Main ? Theme.OnAccent
                : hot || _look == ButtonLook.Plain ? Theme.Ink : Theme.Soft;
            int width = Math.Min(ContentWidth, area.Width - Theme.S(12)), x = (area.Width - width) / 2, size = Theme.S(16);
            if (Glyph != Glyph.None)
                Icons.Draw(g, Glyph, color, new Rectangle(GlyphLast ? x + width - size : x, (area.Height - size) / 2, size, size));
            if (Text.Length > 0)
                TextRenderer.DrawText(g, Text, Font, new Rectangle(GlyphLast ? x : x + GlyphSpace, 0, width - GlyphSpace, area.Height), color, OneLine);
            if (Focused && ShowFocusCues) FocusRing(g, area, _look == ButtonLook.Main ? Theme.OnAccent : Theme.Accent);
        }

        public static void FocusRing(Graphics g, Rectangle area, Color color)
        {
            area.Inflate(-Theme.S(2), -Theme.S(2));
            using (var shape = Theme.Rounded(area, Theme.S(6)))
            using (var pen = new Pen(color, Theme.S(2))) g.DrawPath(pen, shape);
        }
    }

    /// <summary>A box to type in.</summary>
    internal class TextField : Panel
    {
        public const int FieldHeight = 34;

        public TextField(string name, string text, int width)
        {
            Input = new TextBox
            {
                Text = text, AccessibleName = name, BorderStyle = BorderStyle.None, Font = Theme.Text(9.75f),
                BackColor = Theme.Raised, ForeColor = Theme.Ink
            };
            DoubleBuffered = true;
            Cursor = Cursors.IBeam;
            Controls.Add(Input);
            Size = new Size(Theme.S(width), Theme.S(FieldHeight));
            Input.GotFocus += (s, e) => Invalidate();
            Input.LostFocus += (s, e) => Invalidate();
            Click += (s, e) => Input.Focus();
        }

        public TextBox Input { get; }

        public string Value
        {
            get => Input.Text;
            set => Input.Text = value;
        }

        protected virtual int RoomAtEnd => 0;

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Input == null) return;
            Input.SetBounds(Theme.S(10), (Height - Input.Height) / 2, Width - Theme.S(20) - RoomAtEnd, Input.Height);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Input.ForeColor = Enabled ? Theme.Ink : Theme.Faint;
            Invalidate(true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? Theme.Side);
            Theme.Box(e.Graphics, ClientRectangle, 8, Theme.Raised, Input.Focused ? Theme.Accent : Theme.Line, Input.Focused ? 2 : 1);
        }
    }

    /// <summary>A number with buttons to make it smaller or larger. The arrow keys work too.</summary>
    internal sealed class NumberField : TextField
    {
        private readonly decimal _least, _most, _step;
        private readonly AppButton _less = new AppButton("\u2212", ButtonLook.Quiet) { TabStop = false, AccessibleName = "Less" };
        private readonly AppButton _more = new AppButton("+", ButtonLook.Quiet) { TabStop = false, AccessibleName = "More" };
        private decimal _last;

        public NumberField(string name, decimal value, decimal least, decimal most, decimal step = 1) : base(name, "", 116)
        {
            _least = least;
            _most = most;
            _step = step;
            foreach (AppButton button in new[] { _less, _more }) button.Cursor = Cursors.Hand;
            Controls.Add(_less);
            Controls.Add(_more);
            _less.Click += (s, e) => Number -= _step;
            _more.Click += (s, e) => Number += _step;
            Input.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Up && e.KeyCode != Keys.Down) return;
                Number += e.KeyCode == Keys.Up ? _step : -_step;
                e.Handled = true;
            };
            Input.LostFocus += (s, e) => Number = Number;
            Number = value;
        }

        /// <summary>Always within the limits. Something that isn't a number counts as the last one that was.</summary>
        public decimal Number
        {
            get => decimal.TryParse(Input.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal typed) ? Fit(typed) : _last;
            set
            {
                _last = Fit(value);
                string text = _last.ToString("0.##", CultureInfo.CurrentCulture);
                if (Input.Text != text) Input.Text = text;
            }
        }

        private decimal Fit(decimal value) => Math.Max(_least, Math.Min(_most, value));

        protected override int RoomAtEnd => Theme.S(54);

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_more == null) return;
            int size = Theme.S(26), top = (Height - size) / 2;
            // Painted on the field, not on the window behind it.
            _more.SetBounds(Width - size - Theme.S(5), top, size, size);
            _less.SetBounds(_more.Left - size - Theme.S(1), top, size, size);
        }

        public override Color BackColor { get => Theme.Raised; set { } }
    }

    /// <summary>One choice from a list, opened as a menu.</summary>
    internal sealed class Picker : AppButton
    {
        private readonly string _name;
        private readonly string[] _choices;
        private int _index;

        public Picker(string name, IEnumerable<string> choices, int index, int width) : base("", ButtonLook.Plain, Glyph.Down)
        {
            _name = name;
            _choices = choices.ToArray();
            Size = new Size(Theme.S(width), Theme.S(TextField.FieldHeight));
            Index = index;
        }

        public event Action Changed;

        public int Index
        {
            get => _index;
            set
            {
                _index = Math.Max(0, Math.Min(_choices.Length - 1, value));
                AccessibleName = _name + ": " + Choice;
                Invalidate();
                Changed?.Invoke();
            }
        }

        public string Choice
        {
            get => _choices[_index];
            set => Index = Array.IndexOf(_choices, value);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            var menu = new AppMenu { MinimumSize = new Size(Width, 0) };
            for (int i = 0; i < _choices.Length; i++)
            {
                int at = i;
                menu.Items.Add(new ToolStripMenuItem(_choices[i].Replace("&", "&&"), null, (s, a) => Index = at) { Checked = i == _index });
            }
            menu.Closed += (s, a) => { if (IsHandleCreated) BeginInvoke((Action)menu.Dispose); };
            menu.Show(this, new Point(0, Height + Theme.S(2)));
        }

        protected override bool IsInputKey(Keys key) => key == Keys.Up || key == Keys.Down || base.IsInputKey(key);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                Index += e.KeyCode == Keys.Up ? -1 : 1;
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Side);
            Theme.Box(g, ClientRectangle, 8, Enabled && IsHot ? Theme.Hover : Theme.Raised, Focused ? Theme.Accent : Theme.Line, Focused ? 2 : 1);
            int size = Theme.S(16);
            TextRenderer.DrawText(g, Choice, Font, new Rectangle(Theme.S(10), 0, Width - Theme.S(40), Height), Enabled ? Theme.Ink : Theme.Faint,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            Icons.Draw(g, Glyph.Down, Enabled ? Theme.Soft : Theme.Faint, new Rectangle(Width - size - Theme.S(9), (Height - size) / 2, size, size));
        }
    }

    /// <summary>A switch with its text, or a small box to press for a day of the week.</summary>
    internal sealed class Toggle : CheckBox
    {
        private readonly bool _isChip;

        public Toggle(string text, bool value, int width, bool isChip = false)
        {
            _isChip = isChip;
            Text = text;
            Checked = value;
            AutoSize = false;
            Size = new Size(Theme.S(width), Theme.S(isChip ? TextField.FieldHeight : 28));
            Font = Theme.Text(9.75f);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Side);
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            if (_isChip)
            {
                bool on = Checked && Enabled;
                Theme.Box(g, ClientRectangle, 8, on ? Theme.Accent : Theme.Raised, on ? Theme.Accent : Theme.Line);
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, on ? Theme.OnAccent : Enabled ? Theme.Soft : Theme.Faint, flags | TextFormatFlags.HorizontalCenter);
                if (Focused && ShowFocusCues) AppButton.FocusRing(g, ClientRectangle, on ? Theme.OnAccent : Theme.Accent);
                return;
            }
            var track = new Rectangle(Width - Theme.S(40), (Height - Theme.S(22)) / 2, Theme.S(40), Theme.S(22));
            bool lit = Checked && Enabled;
            Theme.Box(g, track, 10.5, lit ? Theme.Accent : Theme.Raised, lit ? Theme.Accent : Theme.Line);
            float middle = track.Y + track.Height / 2f, knob = Theme.S(7);
            Theme.Dot(g, lit ? Theme.OnAccent : Enabled ? Theme.Soft : Theme.Faint,
                Checked ? track.Right - Theme.S(11) : track.X + Theme.S(11), middle, knob);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, track.X - Theme.S(8), Height), Enabled ? Theme.Ink : Theme.Faint, flags | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues) AppButton.FocusRing(g, Rectangle.Inflate(track, Theme.S(1), Theme.S(1)), lit ? Theme.OnAccent : Theme.Accent);
        }
    }

    /// <summary>One of the color themes, shown as a small window in its colors.</summary>
    internal sealed class Swatch : RadioButton
    {
        public Swatch(Palette palette, bool isPicked)
        {
            Palette = palette;
            Checked = isPicked;
            AutoSize = false;
            Text = palette.Name;
            Size = new Size(Theme.S(94), Theme.S(76));
            Font = Theme.Text(9);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        public Palette Palette { get; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color Rgb(int value) => Color.FromArgb(255, Color.FromArgb(value));
            Graphics g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Side);
            var window = new Rectangle(0, 0, Width, Theme.S(52));
            Theme.Box(g, window, 8, Rgb(Palette.Stage), Checked ? Theme.Accent : Theme.Line, Checked ? 2 : 1);
            Theme.Box(g, new Rectangle(Theme.S(7), Theme.S(7), Theme.S(28), Theme.S(38)), 4, Rgb(Palette.Raised));
            Theme.Box(g, new Rectangle(Theme.S(11), Theme.S(35), Theme.S(20), Theme.S(6)), 2, Rgb(Palette.Accent));
            Theme.Box(g, new Rectangle(Theme.S(11), Theme.S(12), Theme.S(14), Theme.S(4)), 1, Rgb(Palette.Text));
            Theme.Box(g, new Rectangle(Theme.S(41), Theme.S(7), Width - Theme.S(48), Theme.S(38)), 4, Rgb(Palette.Hover));
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, Theme.S(54), Width, Theme.S(20)), Checked ? Theme.Ink : Theme.Soft,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (Focused && ShowFocusCues) AppButton.FocusRing(g, window, Theme.Accent);
        }
    }
}
