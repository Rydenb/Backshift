using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Backshift.Core;
using Backshift.Windows;

namespace Backshift.App
{
    /// <summary>Shared layout for the small windows: one column on card stock, buttons at the bottom.</summary>
    internal abstract class CardDialog : Form
    {
        protected const int Column = 400;
        private readonly TableLayoutPanel _rows;

        protected CardDialog(string title)
        {
            Text = title;
            BackColor = Theme.Card;
            ForeColor = Theme.Ink;
            Font = Theme.Text(9.75f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _rows = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Padding = new Padding(Theme.S(24), Theme.S(18), Theme.S(24), Theme.S(18))
            };
            Controls.Add(_rows);
        }

        protected T Row<T>(T control, int above = 4) where T : Control
        {
            // Labels start their text a little to the right of their edge. This lines the rest up with them.
            control.Margin = new Padding(control is Label ? 0 : Theme.S(4), Theme.S(above), 0, 0);
            _rows.Controls.Add(control);
            return control;
        }

        protected Label Caption(string text) =>
            Row(new Label { Text = text, AutoSize = true, Font = Theme.Text(9.75f, FontStyle.Bold) }, 14);

        protected Label Hint(string text) =>
            Row(new Label { Text = text, AutoSize = true, ForeColor = Theme.InkSoft, MaximumSize = new Size(Theme.S(Column), 0) });

        protected TextBox Box(string text) => Row(new TextBox { Text = text, Width = Theme.S(Column) });

        protected CheckBox Check(string text, bool value, int above = 14) =>
            Row(new CheckBox { Text = text, Checked = value, AutoSize = true, FlatStyle = FlatStyle.System }, above);

        protected static Label Word(string text) => new Label { Text = text, AutoSize = true, Margin = new Padding(0, Theme.S(5), Theme.S(6), 0) };

        /// <summary>Several controls next to each other.</summary>
        protected void Line(params Control[] controls)
        {
            var line = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(Theme.S(Column + 40), 0) };
            foreach (Control control in controls)
            {
                if (!(control is Label)) control.Margin = new Padding(0, 0, Theme.S(control is CheckBox ? 2 : 8), 0);
                line.Controls.Add(control);
            }
            Row(line, 8);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // On a small screen with large text the buttons would end up below the edge.
            Rectangle area = Screen.FromControl(this).WorkingArea;
            if (Height > area.Height)
            {
                int width = Width + SystemInformation.VerticalScrollBarWidth;
                AutoSize = false;
                AutoScroll = true;
                Size = new Size(width, area.Height);
            }
            Top = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
        }

        protected static Button Plain(string text, DialogResult result = DialogResult.None) => new Button
        {
            Text = text,
            DialogResult = result,
            AutoSize = true,
            MinimumSize = new Size(Theme.S(92), Theme.S(32)),
            UseVisualStyleBackColor = true,
            ForeColor = SystemColors.ControlText
        };

        protected void Buttons(params Button[] buttons)
        {
            var row = new FlowLayoutPanel
            {
                AutoSize = true,
                Anchor = AnchorStyles.Right,
                WrapContents = false
            };
            foreach (Button button in buttons)
            {
                button.Margin = new Padding(Theme.S(8), 0, 0, 0);
                row.Controls.Add(button);
            }
            Row(row, 22);
        }
    }

    internal sealed class ProgramDialog : CardDialog
    {
        private readonly ProgramEntry _entry;
        private readonly TextBox _target, _name, _arguments, _watch;
        private const string NoKey = "None";
        private readonly NumericUpDown _delay, _startKeyDelay;
        private readonly CheckBox _keepOpen, _restartAlong;
        private readonly ComboBox _startKey;
        private readonly bool _isNew;
        private readonly Label _revolution;
        private string _suggestedName = "", _setUpFor = "";

        public ProgramDialog(ProgramEntry entry, bool isNew) : base(isNew ? "Add a program" : "Edit program")
        {
            _entry = entry;
            _isNew = isNew;

            Caption("What should open?");
            _target = Box(entry.Target);
            Hint("Your macro's file, a Roblox game page, a private server link or a place ID.");
            Button browse = Row(Plain("Choose a file"), 8);
            browse.Click += (s, e) => Browse();
            _revolution = Hint("This is Revolution Macro. It opens Roblox and rejoins by itself, so it doesn't need the game on this list. " +
                "Put your private server link in its own settings, under Game > Join.");
            _revolution.ForeColor = Theme.Ink;
            _revolution.Visible = Revolution.IsIt(entry.Target);

            Caption("Name");
            _name = Box(entry.Name);

            Caption("Seconds to wait before starting it");
            _delay = Row(new NumericUpDown { Maximum = 600, Value = Math.Min(600, entry.DelaySeconds), Width = Theme.S(92) });
            Hint("Counted from the program before it. Give the game time to load before the macro starts.");

            _keepOpen = Check("Open it again if it closes", entry.KeepOpen);

            _restartAlong = Check("Restart it when a program before it was reopened", entry.RestartAlong, 6);

            Caption("Key to press once it's open");
            _startKey = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(110), AccessibleName = "Key" };
            _startKey.Items.Add(NoKey);
            foreach (string key in StartKey.Names) _startKey.Items.Add(key);
            _startKey.SelectedItem = entry.StartKey.Length == 0 ? NoKey : entry.StartKey;
            if (_startKey.SelectedIndex < 0) _startKey.SelectedIndex = 0;
            _startKeyDelay = new NumericUpDown
            {
                Maximum = 600, Value = Math.Min(600, entry.StartKeyDelaySeconds), Width = Theme.S(70),
                AccessibleName = "Seconds to wait before pressing the key"
            };
            Line(_startKey, Word("after"), _startKeyDelay, Word("seconds"));
            Hint("Choose your macro's own start key, and it starts by itself.");
            _startKey.SelectedIndexChanged += (s, e) => _startKeyDelay.Enabled = _startKey.SelectedIndex > 0;
            _startKeyDelay.Enabled = _startKey.SelectedIndex > 0;

            Caption("Arguments (optional)");
            _arguments = Box(entry.Arguments);

            Caption("Process to watch (optional)");
            _watch = Box(entry.Watch);
            Hint("Only needed when the file hands over to a program Backshift can't follow. For Roblox it's " + RobloxLink.PlayerProcess + ".");

            Button save = Plain(isNew ? "Add" : "Save"), cancel = Plain("Cancel", DialogResult.Cancel);
            save.Click += (s, e) => Save();
            Buttons(save, cancel);
            AcceptButton = save;
            CancelButton = cancel;
            _target.Leave += (s, e) => Suggest();
        }

        private void Browse()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "Choose your macro",
                Filter = "Programs and scripts|*.exe;*.bat;*.cmd;*.ahk;*.lnk;*.py;*.ps1|All files|*.*"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                _target.Text = dialog.FileName;
                Suggest();
            }
        }

        /// <summary>Fills in what can be known from the target, without touching what was typed.</summary>
        private void Suggest()
        {
            string link = RobloxLink.From(_target.Text);
            if (link != null) _target.Text = link;

            bool isRevolution = link == null && Revolution.IsIt(Target());
            _revolution.Visible = isRevolution;
            if (isRevolution && _isNew && _setUpFor != Target()) SetUpRevolution();

            string name = isRevolution ? Revolution.Name : link != null ? (RobloxLink.IsBeeSwarm(link) ? "Bee Swarm Simulator" : "Roblox") : NameFromPath(Target());
            if (_name.Text.Length == 0 || _name.Text == _suggestedName) _name.Text = name;
            _suggestedName = name;
            if (link != null && _watch.Text.Length == 0) _watch.Text = RobloxLink.PlayerProcess;
        }

        /// <summary>Fills in the settings it needs, once per file, so changes made after that stay.</summary>
        private void SetUpRevolution()
        {
            _setUpFor = Target();
            var ready = new ProgramEntry { Target = Target() };
            Revolution.SetUp(ready);
            _startKey.SelectedItem = ready.StartKey;
            _startKeyDelay.Value = ready.StartKeyDelaySeconds;
            _delay.Value = ready.DelaySeconds;
            _keepOpen.Checked = ready.KeepOpen;
            _restartAlong.Checked = ready.RestartAlong;
            _watch.Text = ready.Watch;
        }

        // "Copy as path" in Explorer adds quotes.
        private string Target() => _target.Text.Trim().Trim('"');

        private static string NameFromPath(string path)
        {
            try
            {
                string name = Path.GetFileNameWithoutExtension(path);
                // START.bat says nothing, but its folder usually carries the macro's name.
                bool vague = new[] { "start", "run", "main", "launch", "launcher" }.Contains(name.ToLowerInvariant());
                string folder = vague ? Path.GetFileName(Path.GetDirectoryName(path)) : null;
                return string.IsNullOrEmpty(folder) ? name : folder;
            }
            catch (ArgumentException)
            {
                return "";
            }
        }

        private void Save()
        {
            Suggest();
            string target = Target();
            string problem = target.Length == 0 ? "Choose a file or paste a link first."
                : !target.Contains("://") && !File.Exists(Environment.ExpandEnvironmentVariables(target)) ? "There's no file at that path. Check it, or use Choose a file."
                : null;
            if (problem != null)
            {
                MessageBox.Show(this, problem, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                _target.Focus();
                return;
            }
            if (Revolution.IsIt(target) && Revolution.IsBadPlace(target) && MessageBox.Show(this,
                    "Revolution can't save its settings when it runs from Downloads or a temporary folder. Close it, move it to a folder of its own, " +
                    "such as C:\\RevolutionMacro, and choose it there.\n\nUse it from here anyway?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            _entry.Target = target;
            _entry.Name = _name.Text.Trim().Length > 0 ? _name.Text.Trim() : "Program";
            _entry.Arguments = _arguments.Text.Trim();
            _entry.Watch = _watch.Text.Trim();
            _entry.DelaySeconds = (int)_delay.Value;
            _entry.KeepOpen = _keepOpen.Checked;
            _entry.RestartAlong = _restartAlong.Checked;
            _entry.StartKey = _startKey.SelectedIndex > 0 ? (string)_startKey.SelectedItem : "";
            _entry.StartKeyDelaySeconds = (int)_startKeyDelay.Value;
            DialogResult = DialogResult.OK;
        }
    }

    internal sealed class SettingsDialog : CardDialog
    {
        private static readonly Size[] Sizes =
        {
            new Size(1280, 720), new Size(1366, 768), new Size(1600, 900), new Size(1920, 1080), new Size(2560, 1440)
        };

        public SettingsDialog(Settings settings, bool isOff, bool preview) : base("Settings")
        {
            Caption("Size of the second desktop");
            ComboBox size = Row(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(180) });
            Size current = new Size(settings.Width, settings.Height);
            foreach (Size option in Sizes.Contains(current) ? Sizes : Sizes.Concat(new[] { current }))
                size.Items.Add(option.Width + " x " + option.Height);
            size.SelectedItem = current.Width + " x " + current.Height;
            Hint("Most macros expect 1920 x 1080. A smaller one is lighter on your PC.");

            CheckBox sound = Check("Play its sound on this PC", settings.Sound, 18);
            CheckBox awake = Check("Keep this PC awake while it's running", settings.KeepAwake, 6);
            if (!isOff) Hint("Changes to these count from the next start.");

            CheckBox alerts = Check("Notify me when something stops by itself", settings.Alerts, 18);

            Caption("Colors");
            ComboBox look = Row(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(180) });
            foreach (Palette palette in Palette.All) look.Items.Add(palette.Name);
            look.SelectedItem = Palette.Named(settings.Look).Name;

            Caption("Windows");
            Hint("If you stop using Backshift, you can turn second desktops off again. Other apps that use them would stop working too.");
            Button undo = Row(Plain("Turn off second desktops"), 8);
            undo.Enabled = isOff && !preview;
            undo.Click += (s, e) => TurnOff();

            Button log = Plain("Open log folder"), save = Plain("Save"), cancel = Plain("Cancel", DialogResult.Cancel);
            log.Click += (s, e) => Process.Start(new ProcessStartInfo(Log.Folder) { UseShellExecute = true });
            save.Click += (s, e) =>
            {
                string[] parts = ((string)size.SelectedItem).Split('x');
                settings.Width = int.Parse(parts[0]);
                settings.Height = int.Parse(parts[1]);
                settings.Sound = sound.Checked;
                settings.KeepAwake = awake.Checked;
                settings.Alerts = alerts.Checked;
                settings.Look = (string)look.SelectedItem;
                DialogResult = DialogResult.OK;
            };
            Buttons(log, save, cancel);
            AcceptButton = save;
            CancelButton = cancel;
        }

        private void TurnOff()
        {
            string problem = ChildSession.AskAdministrator(false);
            if (problem == null)
            {
                RemoteDesktopView.KeepDrawingWhenMinimized(false);
                InsideLauncher.ForgetStartRequest();
            }
            MessageBox.Show(this, problem ?? "Second desktops are off in Windows now.", Text,
                MessageBoxButtons.OK, problem == null ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            if (problem == null) DialogResult = DialogResult.Cancel;
        }
    }

    internal enum CloseChoice { Cancel, Hide, Stop }

    internal sealed class CloseDialog : CardDialog
    {
        public CloseDialog(bool waits) : base("Close Backshift?")
        {
            Row(new Label
            {
                Text = waits ? "Your schedule only works while Backshift is open."
                    : "Your second desktop is still running. Closing Backshift closes the programs in it too.",
                AutoSize = true,
                MaximumSize = new Size(Theme.S(Column), 0)
            }, 6);
            Button stop = Plain(waits ? "Close" : "Stop and close"), hide = Plain(waits ? "Hide and wait" : "Hide and keep running"), cancel = Plain("Cancel", DialogResult.Cancel);
            stop.Click += (s, e) => Choose(CloseChoice.Stop);
            hide.Click += (s, e) => Choose(CloseChoice.Hide);
            Buttons(stop, hide, cancel);
            AcceptButton = hide;
            CancelButton = cancel;
            ActiveControl = hide;
        }

        public CloseChoice Choice { get; private set; }

        private void Choose(CloseChoice choice)
        {
            Choice = choice;
            DialogResult = DialogResult.OK;
        }
    }
}
