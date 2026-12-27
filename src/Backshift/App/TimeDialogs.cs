using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Backshift.Core;

namespace Backshift.App
{
    /// <summary>When to start and stop, and what the PC does afterwards.</summary>
    internal sealed class ScheduleDialog : AppDialog
    {
        private const string PickedOne = "The one that's picked";

        private readonly Settings _settings;
        private readonly Toggle _on, _stopAfter;
        private readonly TextField _start, _stop;
        private readonly Toggle[] _days;
        private readonly Picker _preset, _then;
        private readonly NumberField _hours;

        public ScheduleDialog(Settings settings) : base("Schedule")
        {
            _settings = settings;
            Schedule schedule = settings.Schedule;

            _on = Check("Start and stop at set times", schedule.On, 6);
            _start = Time(schedule.Start, "Start time");
            _stop = Time(schedule.Stop, "Stop time");
            Line(Word("From"), _start, Word("to"), _stop);

            DateTimeFormatInfo names = CultureInfo.CurrentCulture.DateTimeFormat;
            _days = Enumerable.Range(0, 7).Select(i => (DayOfWeek)(((int)names.FirstDayOfWeek + i) % 7)).Select(day => new Toggle(names.GetAbbreviatedDayName(day), schedule.StartsOn(day), 50, true)
            {
                AccessibleName = names.GetDayName(day),
                Tag = day
            }).ToArray();
            Line(_days);
            Hint("These are the days it starts on. Set a start key for your macro too, or it will open and wait.");

            string[] presets = new[] { PickedOne }.Concat(settings.Presets.Select(p => p.Name)).ToArray();
            _preset = new Picker("Preset", presets, schedule.Preset.Length == 0 ? 0 : Array.IndexOf(presets, schedule.Preset, 1), 220);
            if (settings.Presets.Count > 0) Line(Word("Preset"), _preset);
            Hint("Leave the PC on and Backshift open. If you save this during those hours, it starts right away. If Windows " +
                "asks for your password when the second desktop opens, nobody can type it at night, so try Start once first.");

            _stopAfter = Check("Stop after a while", settings.StopAfterMinutes > 0, 20);
            _hours = new NumberField("Hours", settings.StopAfterMinutes == 0 ? 8 : settings.StopAfterMinutes / 60m, 0.5m, 168, 0.5m);
            Line(_hours, Word("hours after each start"));

            Caption("After stopping at a set time");
            _then = Row(new Picker("After stopping at a set time", new[] { "Leave the PC on", "Put the PC to sleep", "Shut the PC down" }, (int)settings.AfterStop, 220));
            Hint("You get a minute to cancel. A PC that's asleep or shut down can't start the next shift.");

            _on.CheckedChanged += (s, e) => ShowWhatCounts();
            _stopAfter.CheckedChanged += (s, e) => ShowWhatCounts();
            ShowWhatCounts();

            AppButton save = Primary("Save"), cancel = Plain("Cancel", DialogResult.Cancel);
            save.Click += (s, e) => Save();
            Buttons(save, cancel);
            AcceptButton = save;
            CancelButton = cancel;
        }

        private void ShowWhatCounts()
        {
            _start.Enabled = _stop.Enabled = _preset.Enabled = _on.Checked;
            foreach (Toggle day in _days) day.Enabled = _on.Checked;
            _hours.Enabled = _stopAfter.Checked;
        }

        private void Save()
        {
            int? start = Minutes(_start), stop = Minutes(_stop);
            int days = _days.Where(d => d.Checked).Sum(d => 1 << (int)(DayOfWeek)d.Tag);
            string problem = !_on.Checked ? null
                : start == null || stop == null ? "Type the times like " + Clock(8 * 60) + " or " + Clock(22 * 60 + 30) + "."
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
            schedule.Start = start ?? schedule.Start;
            schedule.Stop = stop ?? schedule.Stop;
            schedule.Days = days;
            schedule.Preset = _preset.Index > 0 ? _preset.Choice : "";
            _settings.StopAfterMinutes = _stopAfter.Checked ? (int)(_hours.Number * 60) : 0;
            _settings.AfterStop = (AfterStop)_then.Index;
            DialogResult = DialogResult.OK;
        }

        /// <summary>Minutes after midnight, or nothing when it isn't a time of day.</summary>
        private static int? Minutes(TextField field) =>
            DateTime.TryParse(field.Value, CultureInfo.CurrentCulture, DateTimeStyles.NoCurrentDateDefault, out DateTime time) && time.Date == DateTime.MinValue.Date
                ? time.Hour * 60 + time.Minute : (int?)null;

        private static string Clock(int minutes) => DateTime.MinValue.AddMinutes(minutes).ToShortTimeString();

        private static TextField Time(int minutes, string name) => new TextField(name, Clock(minutes), 100);
    }

    /// <summary>Asks for the name of a preset.</summary>
    internal sealed class NameDialog : AppDialog
    {
        public NameDialog(string title, string hint, string name, Func<string, bool> isTaken) : base(title)
        {
            Caption("Name");
            TextBox box = Row(new TextField("Name", name, Column)).Input;
            box.MaxLength = 40;
            if (hint != null) Hint(hint);
            AppButton save = Primary("Save"), cancel = Plain("Cancel", DialogResult.Cancel);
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
    internal sealed class CountdownDialog : AppDialog
    {
        private readonly Timer _timer = new Timer { Interval = 250 };

        public CountdownDialog(AfterStop what) : base("Backshift")
        {
            string action = what == AfterStop.Sleep ? "goes to sleep" : "shuts down";
            DateTime end = DateTime.UtcNow.AddMinutes(1);
            Label text = Row(new Label { AutoSize = true, Font = Theme.Strong(12), Text = "Your PC " + action + " in 60 seconds" }, 6);
            Hint("Your second desktop is closed. This is what you chose under Schedule.");
            AppButton now = Plain(what == AfterStop.Sleep ? "Sleep now" : "Shut down now", DialogResult.OK), cancel = Primary("Cancel", DialogResult.Cancel);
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
