using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Backshift.Core;
using Backshift.Windows;

namespace Backshift.App
{
    /// <summary>Shared layout for the small windows: one column, buttons at the bottom.</summary>
    internal abstract class AppDialog : Form
    {
        protected const int Column = 400;
        private readonly TableLayoutPanel _rows;

        protected AppDialog(string title)
        {
            Text = title;
            BackColor = Theme.Side;
            ForeColor = Theme.Ink;
            Font = Theme.Text(9.75f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            AutoSize = true;
            DoubleBuffered = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _rows = new Rows
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Padding = new Padding(Theme.S(24), Theme.S(12), Theme.S(24), Theme.S(20))
            };
            Controls.Add(_rows);
        }

        protected T Row<T>(T control, int above = 6) where T : Control
        {
            // Labels start their text a little to the right of their edge. This lines the rest up with them.
            control.Margin = new Padding(control is Label ? 0 : Theme.S(3), Theme.S(above), 0, 0);
            _rows.Controls.Add(control);
            return control;
        }

        protected Label Caption(string text) => Row(new Words { Text = text, AutoSize = true, Font = Theme.Strong(9.75f) }, 16);

        protected Label Hint(string text) =>
            Row(new Words { Text = text, AutoSize = true, ForeColor = Theme.Soft, MaximumSize = new Size(Theme.S(Column), 0) });

        protected Toggle Check(string text, bool value, int above = 14) => Row(new Toggle(text, value, Column), above);

        protected static Label Word(string text) => new Words { Text = text, AutoSize = true, Margin = new Padding(0, Theme.S(8), Theme.S(6), 0) };

        /// <summary>Several controls next to each other. Without any, it's a place for ones that wrap.</summary>
        protected FlowLayoutPanel Line(params Control[] controls)
        {
            var line = new Flow { AutoSize = true, MaximumSize = new Size(Theme.S(Column + 12), 0), WrapContents = controls.Length == 0 };
            foreach (Control control in controls)
            {
                if (!(control is Label)) control.Margin = new Padding(0, 0, control == controls[controls.Length - 1] ? 0 : Theme.S(8), 0);
                line.Controls.Add(control);
            }
            return Row(line, 8);
        }

        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(BackColor);

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Theme.PaintTitleBar(this);
            FitScreen();
        }

        /// <summary>On a small screen with large text the buttons would end up below the edge.</summary>
        protected void FitScreen()
        {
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

        protected static AppButton Plain(string text, DialogResult result = DialogResult.None) => Make(text, ButtonLook.Plain, result);

        /// <summary>The button that Enter presses.</summary>
        protected static AppButton Primary(string text, DialogResult result = DialogResult.None) => Make(text, ButtonLook.Main, result);

        private static AppButton Make(string text, ButtonLook look, DialogResult result)
        {
            var button = new AppButton(text, look) { DialogResult = result };
            if (look == ButtonLook.Main) button.Font = Theme.Strong(9.75f);
            button.Size = new Size(Math.Max(Theme.S(88), button.FittingWidth), Theme.S(TextField.FieldHeight));
            return button;
        }

        protected void Buttons(params AppButton[] buttons)
        {
            var row = new Flow { AutoSize = true, Anchor = AnchorStyles.Right, WrapContents = false };
            foreach (AppButton button in buttons)
            {
                button.Margin = new Padding(Theme.S(8), 0, 0, 0);
                row.Controls.Add(button);
            }
            Row(row, 24);
        }
    }

    internal sealed class ProgramDialog : AppDialog
    {
        private readonly ProgramEntry _entry;
        private readonly TextField _target, _name, _arguments, _watch;
        private const string NoKey = "None";
        private readonly NumberField _delay, _startKeyDelay;
        private readonly Toggle _keepOpen, _restartAlong;
        private readonly Picker _startKey;
        private readonly bool _isNew;
        private readonly Label _revolution;
        private string _suggestedName = "", _setUpFor = "";
        private bool _wasRoblox;

        public ProgramDialog(ProgramEntry entry, bool isNew) : base(isNew ? "Add a program" : "Edit program")
        {
            _entry = entry;
            _isNew = isNew;
            _wasRoblox = RobloxLink.From(entry.Target) != null;

            Caption("What should open?");
            AppButton browse = Plain("Browse");
            _target = new TextField("What should open", entry.Target, Column) { Width = Theme.S(Column - 8) - browse.Width };
            Line(_target, browse);
            Hint("Your macro's file, a Roblox game page, a private server link or a place ID.");
            browse.Click += (s, e) => Browse();
            _revolution = Hint("This is Revolution Macro. It opens Roblox and rejoins by itself, so it doesn't need the game on this list. " +
                "Put your private server link in its own settings, under Game > Join.");
            _revolution.ForeColor = Theme.Ink;
            _revolution.Visible = Revolution.IsIt(entry.Target);

            Caption("Name");
            _name = Row(new TextField("Name", entry.Name, Column));

            Caption("Wait before starting it");
            _delay = new NumberField("Seconds to wait before starting it", entry.DelaySeconds, 0, 600);
            Line(_delay, Word("seconds"));
            Hint("Counted from the program before it. Give the game time to load before the macro starts.");

            _keepOpen = Check("Open it again if it closes", entry.KeepOpen);

            _restartAlong = Check("Restart it when a program before it was reopened", entry.RestartAlong, 6);

            Caption("Key to press once it's open");
            _startKey = new Picker("Key", new[] { NoKey }.Concat(StartKey.Names), 0, 124);
            if (StartKey.Names.Contains(entry.StartKey)) _startKey.Choice = entry.StartKey;
            _startKeyDelay = new NumberField("Seconds to wait before pressing the key", entry.StartKeyDelaySeconds, 0, 600);
            Line(_startKey, Word("after"), _startKeyDelay, Word("seconds"));
            Hint("Choose your macro's own start key, and it starts by itself.");
            _startKey.Changed += () => _startKeyDelay.Enabled = _startKey.Index > 0;
            _startKeyDelay.Enabled = _startKey.Index > 0;

            AppButton more = Plain("More options");
            Row(more, 18);
            var extra = new Control[]
            {
                Caption("Arguments"),
                _arguments = Row(new TextField("Arguments", entry.Arguments, Column)),
                Caption("Process to watch"),
                _watch = Row(new TextField("Process to watch", entry.Watch, Column)),
                Hint("Only needed when the file hands over to a program Backshift can't follow. For Roblox it's " + RobloxLink.PlayerProcess + ".")
            };
            foreach (Control control in extra) control.Visible = false;
            more.Click += (s, e) =>
            {
                more.Visible = false;
                foreach (Control control in extra) control.Visible = true;
                _arguments.Input.Focus();
                PerformLayout();
                FitScreen();
            };

            AppButton save = Primary(isNew ? "Add" : "Save"), cancel = Plain("Cancel", DialogResult.Cancel);
            save.Click += (s, e) => Save();
            Buttons(save, cancel);
            AcceptButton = save;
            CancelButton = cancel;
            _target.Input.Leave += (s, e) => Suggest();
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
                _target.Value = dialog.FileName;
                Suggest();
            }
        }

        /// <summary>Fills in what can be known from the target, without touching what was typed.</summary>
        private void Suggest()
        {
            string link = RobloxLink.From(_target.Value);
            if (link != null) _target.Value = link;

            bool isRevolution = link == null && Revolution.IsIt(Target());
            _revolution.Visible = isRevolution;
            if (isRevolution && _isNew && _setUpFor != Target()) SetUpRevolution();

            string name = isRevolution ? Revolution.Name : link != null ? (RobloxLink.IsBeeSwarm(link) ? "Bee Swarm Simulator" : "Roblox") : NameFromPath(Target());
            if (_name.Value.Length == 0 || _name.Value == _suggestedName) _name.Value = name;
            _suggestedName = name;
            if (link != null && _watch.Value.Length == 0) _watch.Value = RobloxLink.PlayerProcess;
            // It came with the link. A macro that's put in its place isn't the game.
            if (link == null && _wasRoblox && Target().Length > 0 && string.Equals(StartupApp.ProcessNameOf(_watch.Value.Trim()), RobloxLink.PlayerProcess, StringComparison.OrdinalIgnoreCase)) _watch.Value = "";
            if (Target().Length > 0) _wasRoblox = link != null;
        }

        /// <summary>Fills in the settings it needs, once per file, so changes made after that stay.</summary>
        private void SetUpRevolution()
        {
            _setUpFor = Target();
            var ready = new ProgramEntry { Target = Target() };
            Revolution.SetUp(ready);
            _startKey.Choice = ready.StartKey;
            _startKeyDelay.Number = ready.StartKeyDelaySeconds;
            _delay.Number = ready.DelaySeconds;
            _keepOpen.Checked = ready.KeepOpen;
            _restartAlong.Checked = ready.RestartAlong;
            _watch.Value = ready.Watch;
        }

        // "Copy as path" in Explorer adds quotes.
        private string Target() => _target.Value.Trim().Trim('"');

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
                : !target.Contains("://") && !File.Exists(Environment.ExpandEnvironmentVariables(target)) ? "There's no file at that path. Check it, or use Browse."
                : null;
            if (problem != null)
            {
                MessageBox.Show(this, problem, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                _target.Input.Focus();
                return;
            }
            if (Revolution.IsIt(target) && Revolution.IsBadPlace(target) && MessageBox.Show(this,
                    "Revolution can't save its settings when it runs from Downloads or a temporary folder. Close it, move it to a folder of its own, " +
                    "such as C:\\RevolutionMacro, and choose it there.\n\nUse it from here anyway?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            _entry.Target = target;
            _entry.Name = _name.Value.Trim().Length > 0 ? _name.Value.Trim() : "Program";
            _entry.Arguments = _arguments.Value.Trim();
            _entry.Watch = StartupApp.ProcessNameOf(_watch.Value.Trim());
            _entry.DelaySeconds = (int)_delay.Number;
            _entry.KeepOpen = _keepOpen.Checked;
            _entry.RestartAlong = _restartAlong.Checked;
            _entry.StartKey = _startKey.Index > 0 ? _startKey.Choice : "";
            _entry.StartKeyDelaySeconds = (int)_startKeyDelay.Number;
            DialogResult = DialogResult.OK;
        }
    }

    internal sealed class SettingsDialog : AppDialog
    {
        private static readonly Size[] Sizes =
        {
            new Size(1280, 720), new Size(1366, 768), new Size(1600, 900), new Size(1920, 1080), new Size(2560, 1440)
        };

        /// <summary>The app has to close for it, so the window does it after this one is gone.</summary>
        public bool WantsInstall { get; private set; }

        public SettingsDialog(Settings settings, bool isOff, bool preview) : base("Settings")
        {
            Caption("Size of the second desktop");
            Size current = new Size(settings.Width, settings.Height);
            Size[] sizes = Sizes.Contains(current) ? Sizes : Sizes.Concat(new[] { current }).ToArray();
            Picker size = Row(new Picker("Size of the second desktop", sizes.Select(s => s.Width + " x " + s.Height), Array.IndexOf(sizes, current), 180));
            Hint("Most macros expect 1920 x 1080. A smaller one is lighter on your PC.");

            Toggle sound = Check("Play its sound on this PC", settings.Sound, 18);
            Toggle awake = Check("Keep this PC awake while it's running", settings.KeepAwake, 6);
            if (!isOff) Hint("Changes to these count from the next start.");

            Toggle alerts = Check("Notify me when something stops by itself", settings.Alerts, 18);

            Caption("Colors");
            Swatch[] looks = Palette.All.Select(p => new Swatch(p, p == Palette.Named(settings.Look))).ToArray();
            for (int i = 0; i < looks.Length; i++) looks[i].Margin = new Padding(0, 0, i % 4 == 3 ? 0 : Theme.S(8), Theme.S(6));
            FlowLayoutPanel swatches = Line();
            swatches.Controls.AddRange(looks);

            Caption("Updates");
            Toggle updates = Check("Look for updates by itself", settings.Updates, 8);
            AppButton look = Plain("Check now");
            Label found = Word("This is version " + Updater.Current + ".");
            Line(look, found);
            look.Click += async (s, e) =>
            {
                look.Enabled = false;
                found.Text = "Looking...";
                string answer;
                try
                {
                    Found = await Task.Run(() => Updater.Find());
                    answer = Found == null ? "You have the newest version, " + Updater.Current + "."
                        : Found.Version + " is ready. Close this to install it.";
                }
                catch (Exception ex) when (ex is System.Net.WebException || ex is IOException)
                {
                    Log.Write("Couldn't look for updates: " + ex.Message);
                    answer = "Couldn't reach the updates on GitHub.";
                }
                if (IsDisposed) return;
                found.Text = answer;
                look.Enabled = true;
            };

            Caption("Windows");
            Hint("If you stop using Backshift, you can turn second desktops off again. Other apps that use them would stop working too.");
            AppButton undo = Plain("Turn off second desktops"), startup = Plain("Startup apps");
            Line(startup, undo);
            if (Installer.IsUseful && !preview)
            {
                AppButton install = Plain("Add to the Start menu");
                Row(install);
                install.Enabled = isOff;
                install.Click += (s, e) =>
                {
                    WantsInstall = true;
                    DialogResult = DialogResult.Cancel;
                };
            }
            startup.Click += (s, e) =>
            {
                using (var dialog = new StartupDialog(settings)) dialog.ShowDialog(this);
            };
            undo.Enabled = isOff && !preview;
            undo.Click += (s, e) => TurnOff();

            AppButton log = Plain("Open log folder"), save = Primary("Save"), cancel = Plain("Cancel", DialogResult.Cancel);
            log.Click += (s, e) => Process.Start(new ProcessStartInfo(Log.Folder) { UseShellExecute = true });
            save.Click += (s, e) =>
            {
                settings.Width = sizes[size.Index].Width;
                settings.Height = sizes[size.Index].Height;
                settings.Sound = sound.Checked;
                settings.KeepAwake = awake.Checked;
                settings.Alerts = alerts.Checked;
                settings.Updates = updates.Checked;
                settings.Look = looks.First(l => l.Checked).Palette.Name;
                DialogResult = DialogResult.OK;
            };
            Buttons(log, save, cancel);
            AcceptButton = save;
            CancelButton = cancel;
        }

        /// <summary>A newer version, if "Check now" found one.</summary>
        public AppUpdate Found { get; private set; }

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

    /// <summary>Which of the apps that open with Windows stay out of the second desktop.</summary>
    internal sealed class StartupDialog : AppDialog
    {
        public StartupDialog(Settings settings) : base("Startup apps")
        {
            Toggle block = Check("Keep startup apps out of the second desktop", settings.BlockStartup, 6);
            Hint("Windows would open these in there too. Backshift stops most of them from opening and asks the others to quit normally. " +
                "It never forces one, so they won't think they crashed. On your own desktop nothing changes.");

            List<StartupApp> apps = StartupApps.List();
            Caption(apps.Count == 0 ? "No apps open with Windows on this PC" : "Keep out");
            var picks = apps.Select(a => Check(a.Name, !settings.StartupExceptions.Contains(a.Name, StringComparer.OrdinalIgnoreCase), 4)).ToArray();
            // Whatever else is open in there now, such as a tool that Windows starts in a way this can't see.
            int? session = Environment.OSVersion.Platform == PlatformID.Win32NT ? ChildSession.Id : null;
            List<string> open = session == null || session == ChildSession.Current ? new List<string>() : ChildSession.ProgramsIn(session.Value);
            List<string> others = settings.StartupExtras.Concat(StartupApp.Others(open, settings.Programs, apps))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (others.Count > 0) Caption("Also close these when they open in there");
            var extras = others.Select(n => Check(n, settings.StartupExtras.Contains(n, StringComparer.OrdinalIgnoreCase), 4)).ToArray();
            Hint("Something missing? Come back here while it's open in the second desktop.");
            void Match()
            {
                foreach (Toggle pick in picks.Concat(extras)) pick.Enabled = block.Checked;
            }
            block.CheckedChanged += (s, e) => Match();
            Match();

            AppButton save = Primary("Save"), cancel = Plain("Cancel", DialogResult.Cancel);
            save.Click += (s, e) =>
            {
                settings.BlockStartup = block.Checked;
                settings.StartupExtras = extras.Where(x => x.Checked).Select(x => x.Text).ToList();
                // Keeps the choice for apps that aren't on the list right now.
                settings.StartupExceptions = settings.StartupExceptions.Where(n => !apps.Any(a => string.Equals(a.Name, n, StringComparison.OrdinalIgnoreCase)))
                    .Concat(picks.Where(p => !p.Checked).Select(p => p.Text)).ToList();
                DialogResult = DialogResult.OK;
            };
            Buttons(save, cancel);
            AcceptButton = save;
            CancelButton = cancel;
        }
    }

    internal enum CloseChoice { Cancel, Hide, Stop }

    internal sealed class CloseDialog : AppDialog
    {
        public CloseDialog(bool waits) : base("Close Backshift?")
        {
            Row(new Words
            {
                Text = waits ? "Your schedule only works while Backshift is open."
                    : "Your second desktop is still running. Closing Backshift closes the programs in it too.",
                AutoSize = true,
                MaximumSize = new Size(Theme.S(Column), 0)
            }, 6);
            AppButton stop = Plain(waits ? "Close" : "Stop and close"), hide = Primary(waits ? "Hide and wait" : "Hide and keep running"), cancel = Plain("Cancel", DialogResult.Cancel);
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
