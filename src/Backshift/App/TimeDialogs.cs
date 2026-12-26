using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Backshift.Core;

namespace Backshift.App
{
    /// <summary>When to start and stop, and what the PC does afterwards.</summary>
    internal sealed class ScheduleDialog : CardDialog
    {
        private const string PickedOne = "The one that's picked";

        private readonly Settings _settings;
        private readonly CheckBox _on, _stopAfter;
        private readonly DateTimePicker _start, _stop;
        private readonly CheckBox[] _days;
        private readonly ComboBox _preset, _then;
        private readonly NumericUpDown _hours;

        public ScheduleDialog(Settings settings) : base("Schedule")
        {
            _settings = settings;
            Schedule schedule = settings.Schedule;

            _on = Check("Start and stop at set times", schedule.On, 6);
            _start = Time(schedule.Start, "Start time");
            _stop = Time(schedule.Stop, "Stop time");
            Line(Word("From"), _start, Word("to"), _stop);

            DateTimeFormatInfo names = CultureInfo.CurrentCulture.DateTimeFormat;
            _days = Enumerable.Range(0, 7).Select(i => (DayOfWeek)(((int)names.FirstDayOfWeek + i) % 7)).Select(day => new CheckBox
            {
                Text = names.GetAbbreviatedDayName(day),
                AccessibleName = names.GetDayName(day),
                Tag = day,
                Checked = schedule.StartsOn(day),
                AutoSize = true,
                FlatStyle = FlatStyle.System
            }).ToArray();
            Line(_days);
            Hint("These are the days it starts on. Set a start key for your macro too, or it will open and wait.");

            _preset = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(180), AccessibleName = "Preset" };
            _preset.Items.Add(PickedOne);
            foreach (Preset preset in settings.Presets) _preset.Items.Add(preset.Name);
            _preset.SelectedItem = schedule.Preset.Length == 0 ? PickedOne : schedule.Preset;
            if (_preset.SelectedIndex < 0) _preset.SelectedIndex = 0;
            if (settings.Presets.Count > 0) Line(Word("Preset"), _preset);
            Hint("Leave the PC on and Backshift open. If you save this during those hours, it starts right away. If Windows " +
                "asks for your password when the second desktop opens, nobody can type it at night, so try Start once first.");

            _stopAfter = Check("Stop after a while", settings.StopAfterMinutes > 0, 20);
            _hours = new NumericUpDown
            {
                Minimum = 0.5m, Maximum = 168, Increment = 0.5m, DecimalPlaces = 1, Width = Theme.S(80), AccessibleName = "Hours",
                Value = settings.StopAfterMinutes == 0 ? 8 : Math.Max(0.5m, Math.Min(168, settings.StopAfterMinutes / 60m))
            };
            Line(_hours, Word("hours after each start"));

            Caption("After stopping at a set time");
            _then = Row(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(180) });
            _then.Items.AddRange(new object[] { "Leave the PC on", "Put the PC to sleep", "Shut the PC down" });
            _then.SelectedIndex = Math.Max(0, Math.Min(2, (int)settings.AfterStop));
            Hint("You get a minute to cancel. A PC that's asleep or shut down can't start the next shift.");

            _on.CheckedChanged += (s, e) => ShowWhatCounts();
            _stopAfter.CheckedChanged += (s, e) => ShowWhatCounts();
            ShowWhatCounts();

            Button save = Plain("Save"), cancel = Plain("Cancel", DialogResult.Cancel);
            save.Click += (s, e) => Save();
            Buttons(save, cancel);
            AcceptButton = save;
            CancelButton = cancel;
        }

        private void ShowWhatCounts()
        {
            _start.Enabled = _stop.Enabled = _preset.Enabled = _on.Checked;
            foreach (CheckBox day in _days) day.Enabled = _on.Checked;
            _hours.Enabled = _stopAfter.Checked;
        }

        private void Save()
        {
            int start = Minutes(_start), stop = Minutes(_stop), days = _days.Where(d => d.Checked).Sum(d => 1 << (int)(DayOfWeek)d.Tag);
            string problem = !_on.Checked ? null
                : start == stop ? "The start and stop times are the same. Choose two different ones."
                : days == 0 ? "Choose at least one day."
                : null;
            if (problem != null)
            {
                MessageBox.Show(this, problem, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Schedule schedule = _settings.Schedule;
            schedule.On = _on.Checked;
            schedule.Start = start;
            schedule.Stop = stop;
            schedule.Days = days;
            schedule.Preset = _preset.SelectedIndex > 0 ? (string)_preset.SelectedItem : "";
            _settings.StopAfterMinutes = _stopAfter.Checked ? (int)(_hours.Value * 60) : 0;
            _settings.AfterStop = (AfterStop)_then.SelectedIndex;
            DialogResult = DialogResult.OK;
        }

        private static int Minutes(DateTimePicker picker) => picker.Value.Hour * 60 + picker.Value.Minute;

        private static DateTimePicker Time(int minutes, string name) => new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern,
            ShowUpDown = true,
            Width = Theme.S(100),
            Value = new DateTime(2000, 1, 1).AddMinutes(minutes),
            AccessibleName = name
        };
    }

    /// <summary>Asks for the name of a preset.</summary>
    internal sealed class NameDialog : CardDialog
    {
        public NameDialog(string title, string hint, string name, Func<string, bool> isTaken) : base(title)
        {
            Caption("Name");
            TextBox box = Box(name);
            box.MaxLength = 40;
            if (hint != null) Hint(hint);
            Button save = Plain("Save"), cancel = Plain("Cancel", DialogResult.Cancel);
            save.Click += (s, e) =>
            {
                Value = box.Text.Trim();
                bool isSame = string.Equals(Value, name, StringComparison.OrdinalIgnoreCase);
                if (Value.Length > 0 && (isSame || !isTaken(Value)))
                {
                    DialogResult = DialogResult.OK;
                    return;
                }
                MessageBox.Show(this, Value.Length == 0 ? "Type a name first." : "There's already a preset with that name.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                box.Focus();
            };
            Buttons(save, cancel);
            AcceptButton = save;
            CancelButton = cancel;
            ActiveControl = box;
        }

        public string Value { get; private set; }
    }

    /// <summary>The last minute before the PC goes to sleep or shuts down.</summary>
    internal sealed class CountdownDialog : CardDialog
    {
        private readonly Timer _timer = new Timer { Interval = 250 };

        public CountdownDialog(AfterStop what) : base("Backshift")
        {
            string action = what == AfterStop.Sleep ? "goes to sleep" : "shuts down";
            DateTime end = DateTime.UtcNow.AddMinutes(1);
            Label text = Row(new Label { AutoSize = true, Font = Theme.Text(11.25f, FontStyle.Bold), Text = "Your PC " + action + " in 60 seconds" }, 6);
            Hint("Your second desktop is closed. This is what you chose under Schedule.");
            Button now = Plain(what == AfterStop.Sleep ? "Sleep now" : "Shut down now", DialogResult.OK), cancel = Plain("Cancel", DialogResult.Cancel);
            Buttons(now, cancel);
            CancelButton = cancel;
            ActiveControl = cancel;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            _timer.Tick += (s, e) =>
            {
                int left = (int)Math.Ceiling((end - DateTime.UtcNow).TotalSeconds);
                if (left <= 0) DialogResult = DialogResult.OK;
                else text.Text = "Your PC " + action + " in " + left + (left == 1 ? " second" : " seconds");
            };
            _timer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
