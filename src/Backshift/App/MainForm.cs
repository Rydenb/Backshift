using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Backshift.Core;
using Backshift.Windows;
using Timer = System.Windows.Forms.Timer;

namespace Backshift.App
{
    internal sealed class MainForm : Form
    {
        private static readonly IntPtr TopMostWindow = (IntPtr)(-1), TopWindow = IntPtr.Zero;
        // Far outside any screen, but not a spot Windows itself uses for minimized windows.
        private const int OffScreen = -30000;

        private readonly SettingsFile _file;
        private readonly bool _preview;
        private readonly LinkHost _link;
        private readonly SecondDesktop _desktop;

        private readonly Panel _header = new Pane { Dock = DockStyle.Top, BackColor = Theme.Stage };
        private readonly Label _state = new Words { AutoSize = true, ForeColor = Theme.Ink, Font = Theme.Strong(11.25f) };
        private readonly Label _hint = new Words { AutoEllipsis = true, ForeColor = Theme.Soft, Font = Theme.Text(9.75f) };
        private readonly AppButton _toCorner = new AppButton("Corner", ButtonLook.Quiet, Glyph.Corner);
        private readonly AppButton _hide = new AppButton("Hide", ButtonLook.Quiet, Glyph.Hide);
        private readonly AppButton _edit = new AppButton("Revolution settings", ButtonLook.Quiet, Glyph.Sliders);
        private string _editing;
        // Kept apart from the button, which also counts as hidden while the header around it is.
        private bool _canEdit;
        // The shift was settled when Stop was pressed. Another one can begin while things close.
        private bool _settled;
        private readonly Stage _stage = new Stage { Dock = DockStyle.Fill };
        private readonly Sidebar _side = new Sidebar { Dock = DockStyle.Left };

        private readonly Panel _strip = new Pane { Dock = DockStyle.Bottom, BackColor = Theme.Side, Visible = false };
        private readonly Label _counter = new Words { AutoSize = true, ForeColor = Theme.Ink, Font = Theme.Strong(10.5f) };
        private readonly AppButton _openFull = new AppButton("Open", ButtonLook.Quiet, Glyph.Open);
        private readonly AppButton _hideCorner = new AppButton("Hide", ButtonLook.Quiet, Glyph.Hide);

        private readonly NotifyIcon _tray = new NotifyIcon();
        private readonly Timer _focusCheck = new Timer { Interval = 200 };
        private readonly Timer _timeCheck = new Timer { Interval = 1000 };
        private readonly ShiftKeeper _keeper = new ShiftKeeper();
        private AfterStop _afterStop = AfterStop.Nothing;
        private bool _hasNews;
        private string _leftover;
        // Said no to these once, so they aren't brought up again until something changes.
        private string _acceptedProblems = "";
        private string _advice;
        private Action _stageSecond;
        private static readonly TimeSpan UpdateBreak = TimeSpan.FromHours(12);
        private DateTime _nextLook = DateTime.MinValue;
        private AppUpdate _update;
        private bool _updating;

        private bool _corner, _parked, _parking, _saidWhereItWent, _controlTaken, _quitWhenOff, _askingWindows;
        private Phase _shownPhase = Phase.Off;
        private Rectangle _fullBounds;
        private bool _fullMaximized;
        private Native.RECT _parkedFrom;

        public MainForm(SettingsFile file, bool preview)
        {
            _file = file;
            _preview = preview;

            Text = preview ? "Backshift (preview, no second desktop)" : "Backshift";
            Icon = new Icon(typeof(MainForm).Assembly.GetManifestResourceStream("Backshift.ico"));
            BackColor = Theme.Stage;
            Font = Theme.Text(9.75f);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Theme.S(284 + 960 + 32), Theme.S(52 + 540 + 20));
            MinimumSize = new Size(Theme.S(780), Theme.S(500));
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            DoubleBuffered = true;

            _header.Height = Theme.S(52);
            _header.Controls.AddRange(new Control[] { _state, _hint, _edit, _toCorner, _hide });
            _header.Paint += (s, e) => Theme.Dot(e.Graphics, StateColor, Theme.S(21), _header.Height / 2f, Theme.S(4));
            _header.Layout += (s, e) => LayoutHeader();
            _strip.Height = Theme.S(38);
            _strip.Controls.AddRange(new Control[] { _counter, _openFull, _hideCorner });
            _strip.Layout += (s, e) => LayoutStrip();
            _strip.Paint += (s, e) => Theme.Dot(e.Graphics, StateColor, Theme.S(16), _strip.Height / 2f, Theme.S(4));
            Controls.AddRange(new Control[] { _stage, _strip, _header, _side });

            // The window's own context exists from here on, so other threads can hand work to it.
            _link = new LinkHost(SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext(), preview);
            _link.ShowRequested += BringBack;
            _desktop = new SecondDesktop(file, _link, preview);
            _desktop.Changed += Refresh;
            _desktop.Trouble += Notify;

            _side.Presets.Click += (s, e) => ShowPresetMenu();
            _side.Schedule.Click += (s, e) => ShowSchedule();
            _edit.Click += (s, e) => EditRevolution();
            _toCorner.Click += (s, e) => GoToCorner();
            _openFull.Click += (s, e) => LeaveCorner();
            _hide.Click += (s, e) => Park();
            _hideCorner.Click += (s, e) => Park();
            _side.Settings.Click += (s, e) => ShowSettings();
            _side.Main.Click += (s, e) => StartByHand();
            _side.Stop.Click += (s, e) => StopByHand();
            _side.NewVersion.Click += (s, e) => InstallUpdate();
            _side.Add.Click += (s, e) => EditProgram(new ProgramEntry { KeepOpen = true, DelaySeconds = 20 }, true);
            _side.RowClicked += ShowProgramMenu;
            _stage.Action.Click += (s, e) => StageAction();
            _stage.Second.Click += (s, e) => _stageSecond?.Invoke();
            _stage.MouseDown += OnStageMouseDown;
            _stage.MouseDoubleClick += (s, e) => { if (_corner) LeaveCorner(); };
            foreach (Control outside in new Control[] { _header, _state, _hint, _side, _side.List })
                outside.MouseDown += (s, e) => ReleaseControl();
            Deactivate += (s, e) => ReleaseControl();
            _focusCheck.Tick += (s, e) => CheckFocus();
            _timeCheck.Tick += (s, e) => CheckTimes();

            SetUpTray();
            _side.Fill(_file.Settings.Programs);
            _stage.Shape = new Size(_file.Settings.Width, _file.Settings.Height);
        }

        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(BackColor);

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Theme.PaintTitleBar(this);
            Rectangle area = Screen.FromControl(this).WorkingArea;
            if (Width > area.Width || Height > area.Height) Bounds = Rectangle.Intersect(area, Bounds);
            _desktop.Attach(_preview ? (IDesktopView)new PreviewView(_stage.Picture) : new RemoteDesktopView(_stage.Picture));
            _link.Listen();
            FindLeftover();
            Refresh();
            _timeCheck.Start();
            (_side.Main.Enabled ? _side.Main : _stage.Action).Select();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!_preview && !_file.Settings.StaysLoose && Installer.IsUseful) BeginInvoke((Action)OfferInstall);
        }

        private void OfferInstall()
        {
            bool isUpdate = Installer.Installed != null;
            DialogResult answer = MessageBox.Show(this, isUpdate ? "An older Backshift is in your Start menu. Replace it with this one?"
                : "Add Backshift to your Start menu? Then you can find it by typing its name in Windows search.\n\n" +
                  "It gets its own folder, so you can delete this download afterwards. Your settings stay.",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer == DialogResult.Yes) InstallApp();
            else if (!isUpdate)
            {
                _file.Settings.StaysLoose = true;
                _file.Save();
            }
        }

        /// <summary>Goes on as the installed copy.</summary>
        private void InstallApp()
        {
            // The schedule may have started something while the question was open.
            if (_desktop.Phase != Phase.Off || _updating) return;
            string problem = Installer.Install(Application.ExecutablePath);
            if (problem == null)
            {
                if (Updater.OpenNew(false, Installer.App))
                {
                    _quitWhenOff = true;
                    Close();
                    return;
                }
                problem = "Backshift is in your Start menu now. Close this one and open it from there.";
            }
            MessageBox.Show(this, problem, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---- What the window shows ----

        private new void Refresh()
        {
            if (IsDisposed) return;
            Phase phase = _desktop.Phase;
            bool on = phase == Phase.Opening || phase == Phase.Running;
            bool canStart = _preview || (!ChildSession.IsHomeEdition && ChildSession.IsAllowed);

            bool turnedOff = phase == Phase.Off && _shownPhase != Phase.Off;
            if (turnedOff)
            {
                // Signed out or stopped on purpose. After a failure the schedule may try again.
                if (!_desktop.IsProblem && !_settled) _keeper.Settle(DateTime.Now, _file.Settings.Schedule);
                FindLeftover();
            }

            _side.Main.Enabled = canStart && !_updating && _file.Settings.Programs.Any(p => !p.IsOff);
            _side.Stop.Enabled = on;
            _side.Main.Visible = phase == Phase.Off;
            _side.Stop.Visible = phase != Phase.Off;
            if (phase != _shownPhase && ContainsFocus && (phase == Phase.Off || phase == Phase.Opening))
            {
                // The two buttons share a place, so the keyboard focus moves along when they swap.
                (phase == Phase.Off ? _side.Main : _side.Stop).Select();
            }
            _shownPhase = phase;
            _side.Show(_desktop.StatusOf);
            _toCorner.Visible = _hide.Visible = phase == Phase.Running;
            _edit.Visible = _canEdit = phase == Phase.Running && _desktop.HasPicture && RunningRevolution != null;
            if (_editing != null && (phase != Phase.Running || _desktop.StatusOf(_editing)?.State != ProgramState.Running)) _editing = null;
            if (_focusCheck.Enabled && !_desktop.TakesInput) ReleaseControl(false);
            SetText(_edit, _editing == null ? "Revolution settings" : "Done, start macro");

            TimeSpan time = _desktop.RunningSince == null ? TimeSpan.Zero : DateTime.UtcNow - _desktop.RunningSince.Value;
            SetText(_state, phase == Phase.Off ? (canStart ? "Ready" : "Not set up yet") : phase == Phase.Opening ? "Opening" : phase == Phase.Closing ? "Closing"
                : "Running for " + Say.Duration(time));
            SetText(_side.Presets, _file.Settings.Presets.Count == 0 ? "Presets" : _file.Settings.CurrentPreset);
            _side.Presets.AccessibleName = "Presets" + (_file.Settings.Presets.Count == 0 ? "" : ", current: " + _file.Settings.CurrentPreset);
            // Installing closes the app, so it waits until nothing is running.
            _side.ShowUpdate(_update == null || phase != Phase.Off ? null : _updating ? "Updating" : "Update to " + _update.Version, !_updating);
            _side.PerformLayout();
            SetText(_counter, Say.Counter(time));
            SetText(_hint, phase == Phase.Off ? NextStart()
                : !_desktop.HasPicture ? ""
                : _desktop.Title != null ? _desktop.Title + (_desktop.Detail == null ? "" : ". " + _desktop.Detail)
                : _editing != null ? "The macro is paused. Change its settings in the picture."
                : _desktop.TakesInput ? "You're in the second desktop. Click outside the picture to leave it."
                : _advice != null && time < TimeSpan.FromMinutes(3) ? _advice
                : StopsIn(time) ?? "Click the picture to use it.");
            _header.PerformLayout();
            _header.Invalidate();
            _hint.ForeColor = _desktop.IsProblem ? Theme.Bad : Theme.Soft;
            _tray.Text = phase == Phase.Running ? "Backshift, running for " + Say.Duration(time) : "Backshift";
            _tray.Visible = StaysUp || _parked || _hasNews;

            if (_desktop.HasPicture) _stage.ShowPicture();
            else ShowStageMessage(phase, canStart);

            if (phase == Phase.Off)
            {
                if (_corner && !_parked) LeaveCorner();
                if (_quitWhenOff) BeginInvoke((Action)Close);
                else if (turnedOff && _afterStop != AfterStop.Nothing) BeginInvoke((Action)RestPc);
            }
        }

        private Color StateColor => _desktop.IsProblem ? Theme.Bad : _desktop.Phase == Phase.Running ? Theme.Good
            : _desktop.Phase == Phase.Off ? Theme.Soft : Theme.Accent;

        /// <summary>True while minimizing would get in the way of something that's running or about to.</summary>
        private bool StaysUp => _desktop.Phase != Phase.Off || _file.Settings.Schedule.On;

        private string NextStart()
        {
            DateTime now = DateTime.Now;
            DateTime? next = _file.Settings.Schedule.NextStart(now);
            return next == null ? "" : "Starts " + Say.Moment(next.Value, now);
        }

        private string StopsIn(TimeSpan running)
        {
            int minutes = _file.Settings.StopAfterMinutes;
            return minutes == 0 || _desktop.Phase != Phase.Running ? null
                : "Stops in " + Say.Duration(TimeSpan.FromMinutes(minutes) - running) + ". Click the picture to use it.";
        }

        /// <summary>Looks for a second desktop that stayed open without this window, and what's in it.</summary>
        private void FindLeftover()
        {
            int? session = _preview ? null : ChildSession.Id;
            _leftover = session == null ? null : string.Join(", ", ChildSession.ProgramsIn(session.Value));
        }

        private static void OpenLogFolder() => System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(Log.Folder) { UseShellExecute = true });

        private void ShowStageMessage(Phase phase, bool canStart)
        {
            _stageSecond = OpenLogFolder;
            if (phase != Phase.Off || _desktop.Title != null)
            {
                bool retry = phase == Phase.Off && _desktop.IsProblem;
                _stage.ShowMessage(_desktop.Title, _desktop.Detail, _desktop.IsProblem, retry ? "Try again" : null, _desktop.IsProblem ? "Open log folder" : null);
            }
            else if (!_preview && ChildSession.IsHomeEdition)
                _stage.ShowMessage("Windows Home can't open a second desktop",
                    "Microsoft leaves that part out of the Home edition. Windows Pro, Education and Enterprise have it.", true, null, null);
            else if (!canStart)
                _stage.ShowMessage("Allow the second desktop first",
                    "Windows keeps this off until an administrator turns it on. You only need to do this once.", false,
                    _askingWindows ? null : "Allow second desktop", null);
            else if (!string.IsNullOrEmpty(_leftover) && ChildSession.Id != null)
            {
                _stageSecond = _desktop.CloseLeftover;
                _stage.ShowMessage("Your second desktop is still open",
                    "Open in there: " + _leftover + ". Press Start to see it again.", false, null, "Close it");
            }
            else if (_file.Settings.Programs.Count == 0)
                _stage.ShowMessage("Add your macro to begin", "It opens in a second desktop with its own mouse and keyboard, so you keep yours.", false, null, null);
            else if (_file.Settings.Programs.All(p => p.IsOff))
                _stage.ShowMessage("Every program is switched off", "Click a program on the left and choose Open it on Start.", false, null, null);
            else
            {
                ProgramEntry revolution = _file.Settings.Programs.FirstOrDefault(p => !p.IsOff && Revolution.IsIt(p.Target));
                if (revolution != null) _stageSecond = () => OpenRevolution(revolution);
                _stage.ShowMessage("Your macro works here. You keep your mouse.",
                    "Start opens a second desktop with the programs on the left." + (revolution != null ? "" : " Add your macro first if it isn't there yet."),
                    false, null, revolution != null ? "Change Revolution's settings" : null);
            }
        }

        private static void SetText(Control control, string text)
        {
            if (control.Text != text) control.Text = text;
        }

        private void LayoutHeader()
        {
            int middle = _header.Height / 2, x = Theme.S(32);
            _state.Location = new Point(x, middle - _state.Height / 2);
            int hintLeft = x + _state.Width + Theme.S(12);
            x = _header.Width - Theme.S(12);
            foreach (AppButton button in new[] { _hide, _toCorner, _edit })
            {
                if (button == _edit && !_canEdit) continue;
                button.Size = new Size(button.FittingWidth, Theme.S(32));
                x -= button.Width;
                button.Location = new Point(x, middle - button.Height / 2);
                x -= Theme.S(2);
            }
            int hintHeight = TextRenderer.MeasureText("X", _hint.Font).Height;
            _hint.SetBounds(hintLeft, middle - hintHeight / 2 + 1, Math.Max(0, x - hintLeft - Theme.S(8)), hintHeight);
        }

        private void LayoutStrip()
        {
            int middle = _strip.Height / 2;
            _counter.Location = new Point(Theme.S(25), middle - _counter.Height / 2);
            int x = _strip.Width - Theme.S(6);
            foreach (AppButton button in new[] { _hideCorner, _openFull })
            {
                button.Size = new Size(button.FittingWidth, Theme.S(28));
                x -= button.Width;
                button.Location = new Point(x, middle - button.Height / 2);
            }
        }

        // ---- Actions ----

        private void StartByHand()
        {
            if (_updating) return;
            OfferRevolutionFix();
            if (_file.Settings.Programs.Any(p => !p.IsOff) && CloseRevolutionHere()) Start();
        }

        /// <summary>Points out settings that would get in Revolution Macro's way, and offers to change them.</summary>
        private void OfferRevolutionFix()
        {
            Settings settings = _file.Settings;
            string problems = string.Join("\n\n", Revolution.Problems(settings));
            if (problems.Length == 0 || problems == _acceptedProblems) return;
            if (MessageBox.Show(this, "Revolution Macro works better with this changed:\n\n" + problems + "\n\nChange it now?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                _acceptedProblems = problems;
                return;
            }
            Revolution.Fix(settings);
            _stage.Shape = new Size(settings.Width, settings.Height);
            SaveList();
        }

        /// <summary>Revolution's documentation asks for no Roblox left over on the other desktop. It may also be there on purpose.</summary>
        private string FindAdvice()
        {
            if (_preview) return null;
            ProgramEntry macro = _file.Settings.Programs.FirstOrDefault(p => !p.IsOff && Revolution.IsIt(p.Target));
            if (macro == null) return null;
            if (ChildSession.IsOpenHere(Revolution.ProcessName(macro.Target)))
                return "Revolution is open on your own desktop, too. Close it there, because both use the same settings.";
            return ChildSession.IsOpenHere(RobloxLink.PlayerProcess)
                ? "Roblox is open on your own desktop, too. If the game won't load in here, close that one." : null;
        }

        private void Start()
        {
            _advice = FindAdvice();
            _afterStop = AfterStop.Nothing;
            _settled = false;
            _stage.Shape = new Size(_file.Settings.Width, _file.Settings.Height);
            _desktop.Open();
        }

        private void StopByHand()
        {
            _afterStop = AfterStop.Nothing;
            Settle();
            _desktop.Close();
        }

        private void StopAtSetTime(string reason)
        {
            // Already being stopped by hand, so the PC should stay on.
            if (_desktop.Phase == Phase.Closing) return;
            Log.Write(reason);
            Settle();
            _desktop.Close();
            _afterStop = _file.Settings.AfterStop;
        }

        private void Settle()
        {
            _keeper.Settle(DateTime.Now, _file.Settings.Schedule);
            _settled = _desktop.Phase != Phase.Off;
        }

        /// <summary>Once a second: is it time to start or stop?</summary>
        private void CheckTimes()
        {
            Settings settings = _file.Settings;
            Schedule schedule = settings.Schedule;
            if (_updating) return;
            if (settings.Updates && DateTime.UtcNow >= _nextLook) LookForUpdate();
            _desktop.Standby = schedule.On && settings.KeepAwake;

            bool switches = schedule.Preset.Length > 0 && settings.HasPreset(schedule.Preset) && schedule.Preset != settings.CurrentPreset;
            // An open dialog is editing the current preset, so don't swap it from under them.
            bool canStart = (_preview || (!ChildSession.IsHomeEdition && ChildSession.IsAllowed)) && (!switches || CanFocus);
            if (_desktop.Phase != Phase.Off || canStart)
            {
                Order order = _keeper.Decide(DateTime.Now, schedule, _desktop.Phase == Phase.Off);
                if (order == Order.Stop) StopAtSetTime("The schedule ends here");
                if (order == Order.Start)
                {
                    Log.Write("The schedule starts here");
                    if (switches) SwitchPreset(schedule.Preset);
                    if (settings.Programs.Any(p => !p.IsOff)) Start();
                }
            }

            if (_desktop.Phase == Phase.Running && settings.StopAfterMinutes > 0 && _desktop.RunningSince != null &&
                DateTime.UtcNow - _desktop.RunningSince.Value >= TimeSpan.FromMinutes(settings.StopAfterMinutes))
                StopAtSetTime("Time's up after " + settings.StopAfterMinutes + " minutes");

            if (_desktop.Phase == Phase.Off) Refresh();
        }

        private void RestPc()
        {
            AfterStop what = _afterStop;
            _afterStop = AfterStop.Nothing;
            using (var dialog = new CountdownDialog(what))
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
            }
            // Started again in the meantime, by hand or by the schedule.
            if (_desktop.Phase != Phase.Off) return;
            Log.Write("After stopping: " + what);
            if (what == AfterStop.Sleep) Application.SetSuspendState(PowerState.Suspend, false, false);
            // Without a delay, because Windows only forces open programs to close when there is one.
            else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown.exe", "/s /t 0") { UseShellExecute = false, CreateNoWindow = true });
        }

        /// <summary>Shows a Windows notification, unless the person is looking at this window already.</summary>
        private void Notify(string title, string text)
        {
            if (!_file.Settings.Alerts || (Form.ActiveForm != null && !_parked)) return;
            _hasNews = true;
            _tray.Visible = true;
            _tray.ShowBalloonTip(10000, title, string.IsNullOrEmpty(text) ? "Click to open Backshift." : text, ToolTipIcon.Warning);
        }

        private void ShowSchedule()
        {
            using (var dialog = new ScheduleDialog(_file.Settings))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK) _file.Save();
            }
            Refresh();
        }

        private void ShowPresetMenu()
        {
            Settings settings = _file.Settings;
            bool isOff = _desktop.Phase == Phase.Off;
            var menu = new AppMenu();
            foreach (Preset preset in settings.Presets)
            {
                string name = preset.Name;
                var item = new ToolStripMenuItem(name.Replace("&", "&&"), null, (s, e) => SwitchPreset(name));
                item.Checked = name == settings.CurrentPreset;
                item.Enabled = isOff;
                menu.Items.Add(item);
            }
            if (settings.Presets.Count > 0) menu.Items.Add(new ToolStripSeparator());
            if (!isOff) menu.Items.Add("Press Stop first to change presets").Enabled = false;
            menu.Items.Add("New preset from this one", null, (s, e) => NamePreset(true)).Enabled = isOff;
            if (settings.Presets.Count > 0)
            {
                menu.Items.Add("Rename this one", null, (s, e) => NamePreset(false)).Enabled = isOff;
                menu.Items.Add("Delete this one", null, (s, e) => DeletePreset()).Enabled = isOff && settings.Presets.Count > 1;
            }
            menu.Closed += (s, e) => BeginInvoke((Action)menu.Dispose);
            menu.Show(_side.Presets, new Point(0, _side.Presets.Height));
        }

        private void SwitchPreset(string name)
        {
            if (_desktop.Phase == Phase.Off && _file.Settings.SwitchTo(name)) ShowPreset();
        }

        private void NamePreset(bool isNew)
        {
            Settings settings = _file.Settings;
            using (var dialog = new NameDialog(isNew ? "New preset" : "Rename preset",
                isNew ? "It starts as a copy. Each preset has its own programs, size, sound and stop time." : null,
                isNew ? "" : settings.CurrentPreset, settings.HasPreset))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK || _desktop.Phase != Phase.Off) return;
                if (isNew) settings.AddPreset(dialog.Value);
                else settings.RenamePreset(dialog.Value);
            }
            ShowPreset();
        }

        private void DeletePreset()
        {
            string name = _file.Settings.CurrentPreset;
            if (MessageBox.Show(this, "Delete the preset \"" + name + "\" and its list of programs?", Text,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            if (_desktop.Phase != Phase.Off || _file.Settings.CurrentPreset != name) return;
            _file.Settings.RemovePreset();
            ShowPreset();
        }

        private void ShowPreset()
        {
            _stage.Shape = new Size(_file.Settings.Width, _file.Settings.Height);
            SaveList();
        }

        private async void StageAction()
        {
            if (_desktop.IsProblem)
            {
                StartByHand();
                return;
            }
            _askingWindows = true;
            Refresh();
            string problem = await Task.Run(() => ChildSession.AskAdministrator(true));
            _askingWindows = false;
            if (problem != null) MessageBox.Show(this, problem, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Refresh();
        }

        private string StartupChoice() => _file.Settings.BlockStartup + "\n" + string.Join("\n", _file.Settings.StartupExceptions) + "\n\n" + string.Join("\n", _file.Settings.StartupExtras);

        private void ShowSettings()
        {
            bool install;
            string before = StartupChoice();
            using (var dialog = new SettingsDialog(_file.Settings, _desktop.Phase == Phase.Off, _preview))
            {
                dialog.ShowDialog(this);
                // Startup apps have their own Save button, so there can be something new even after Cancel.
                _file.Save();
                if (StartupChoice() != before) _desktop.CloseStartupApps();
                _update = dialog.Found ?? _update;
                install = dialog.WantsInstall;
            }
            Theme.Use(Palette.Named(_file.Settings.Look), this);
            Refresh();
            if (install)
            {
                InstallApp();
                return;
            }
            if (_desktop.Phase == Phase.Off) OfferRevolutionFix();
        }

        /// <summary>Quietly. Without internet there's nothing to tell, and it tries again later.</summary>
        private async void LookForUpdate()
        {
            _nextLook = DateTime.UtcNow + UpdateBreak;
            try
            {
                AppUpdate found = await Task.Run(() => Updater.Find());
                if (_updating || IsDisposed) return;
                _update = found ?? _update;
                Refresh();
            }
            catch (Exception ex) when (ex is System.Net.WebException || ex is System.IO.IOException)
            {
                Log.Write("Couldn't look for updates: " + ex.Message);
            }
        }

        private async void InstallUpdate()
        {
            if (_updating || _update == null || _desktop.Phase != Phase.Off) return;
            _updating = true;
            Refresh();
            AppUpdate update = _update;
            string problem = await Task.Run(() => Updater.Install(update));
            if (problem == null)
            {
                _update = null;
                if (Updater.OpenNew(_preview))
                {
                    _quitWhenOff = true;
                    Close();
                    return;
                }
                problem = "The update is in place. Close Backshift and open it again to use it.";
            }
            _updating = false;
            Refresh();
            MessageBox.Show(this, problem, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void EditProgram(ProgramEntry entry, bool isNew)
        {
            using (var dialog = new ProgramDialog(entry, isNew))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
            }
            if (isNew) _file.Settings.Programs.Add(entry);
            SaveList();
            if (_desktop.Phase == Phase.Off) OfferRevolutionFix();
        }

        private void SaveList()
        {
            _file.Save();
            _side.Fill(_file.Settings.Programs);
            _desktop.ListChanged();
            Refresh();
        }

        private void ShowProgramMenu(ProgramRow row)
        {
            ProgramEntry entry = row.Entry;
            var list = _file.Settings.Programs;
            int place = list.IndexOf(entry);
            var menu = new AppMenu();
            if (_desktop.Phase == Phase.Running)
            {
                if (row.IsUp) menu.Items.Add("Close it", null, (s, e) => _desktop.CloseProgram(entry.Id));
                else menu.Items.Add("Start it now", null, (s, e) => _desktop.StartProgram(entry.Id));
                menu.Items.Add(new ToolStripSeparator());
            }
            menu.Items.Add("Edit", null, (s, e) => EditProgram(entry, false));
            if (Revolution.IsIt(entry.Target)) menu.Items.Add("Change Revolution's settings", null, (s, e) => OpenRevolution(entry));
            var opens = new ToolStripMenuItem("Open it on Start", null, (s, e) =>
            {
                entry.IsOff = !entry.IsOff;
                SaveList();
            });
            opens.Checked = !entry.IsOff;
            menu.Items.Add(opens);
            menu.Items.Add("Start it earlier", null, (s, e) => MoveProgram(place, -1)).Enabled = place > 0;
            menu.Items.Add("Start it later", null, (s, e) => MoveProgram(place, 1)).Enabled = place < list.Count - 1;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Remove from the list", null, (s, e) =>
            {
                list.Remove(entry);
                SaveList();
            });
            menu.Closed += (s, e) => BeginInvoke((Action)menu.Dispose);
            menu.Show(row, new Point(0, row.Height + Theme.S(2)));
        }

        private ProgramEntry RunningRevolution => _file.Settings.Programs.FirstOrDefault(p => Revolution.IsIt(p.Target) && _desktop.StatusOf(p.Id)?.State == ProgramState.Running);

        /// <summary>Changes its settings where it runs. It's paused meanwhile, because it moves the same mouse.</summary>
        private void EditRevolution()
        {
            if (_editing != null)
            {
                ReleaseControl();
                FinishEditing();
                Refresh();
                return;
            }
            ProgramEntry entry = RunningRevolution;
            if (entry == null) return;
            _editing = entry.Id;
            // The larger the picture, the easier it is to read.
            WindowState = FormWindowState.Maximized;
            _desktop.EditProgramInside(entry.Id);
            TakeControl();
        }

        /// <summary>The macro goes on. Also for when the picture gets too small to change anything in it.</summary>
        private void FinishEditing()
        {
            if (_editing == null) return;
            _desktop.FinishEditing(_editing);
            _editing = null;
        }

        /// <summary>
        /// Opens it on the person's own desktop, where it's easy to set up. It keeps its settings in files,
        /// and both desktops use the same ones. How those files work isn't documented, so nothing else touches them.
        /// </summary>
        private void OpenRevolution(ProgramEntry entry)
        {
            string file = Environment.ExpandEnvironmentVariables(entry.Target);
            string problem = null;
            if (_canEdit)
            {
                if (_editing == null) EditRevolution();
                return;
            }
            if (_desktop.Phase != Phase.Off)
                problem = "Revolution is running in the second desktop. Click the picture and change its settings there, or press Stop first.";
            else if (!System.IO.File.Exists(file)) problem = "There's no file at " + file + ". Click Revolution in the list, then Edit, and choose it again.";
            else if (!ChildSession.IsOpenHere(Revolution.ProcessName(file)))
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file)
                    {
                        UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(file)
                    })?.Dispose();
                }
                catch (System.ComponentModel.Win32Exception e)
                {
                    problem = "Windows couldn't open it: " + e.Message;
                }
            }
            MessageBox.Show(this, problem ?? "Revolution opens on your own desktop. Change what you like, then close it. " +
                "It uses the same settings in the second desktop, from the next Start.\n\nDon't start the macro here, or it takes over your mouse.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>Two copies would overwrite each other's settings. Returns false when starting has to wait.</summary>
        private bool CloseRevolutionHere()
        {
            ProgramEntry macro = _preview ? null : _file.Settings.Programs.FirstOrDefault(p => !p.IsOff && Revolution.IsIt(p.Target));
            string name = macro == null ? null : Revolution.ProcessName(macro.Target);
            if (name == null || !ChildSession.IsOpenHere(name)) return true;
            DialogResult answer = MessageBox.Show(this, "Revolution is still open on your own desktop. Two copies would overwrite each other's settings.\n\nClose that one and start?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return false;
            if (ChildSession.CloseHere(name)) return true;
            MessageBox.Show(this, "Revolution didn't close. Close it yourself, then press Start.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        private void MoveProgram(int from, int by)
        {
            var list = _file.Settings.Programs;
            ProgramEntry entry = list[from];
            list.RemoveAt(from);
            list.Insert(from + by, entry);
            SaveList();
        }

        // ---- Using the second desktop by hand ----

        private void OnStageMouseDown(object sender, MouseEventArgs e)
        {
            if (!_desktop.HasPicture) return;
            if (_corner)
            {
                // Lets the small window be dragged by its picture.
                if (e.Button != MouseButtons.Left || e.Clicks > 1) return;
                Native.ReleaseCapture();
                Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, (IntPtr)Native.HTCAPTION, IntPtr.Zero);
                return;
            }
            Point spot = _stage.PointToClient(Cursor.Position);
            if (_stage.Picture.Bounds.Contains(spot)) TakeControl();
            else ReleaseControl();
        }

        private void TakeControl()
        {
            _controlTaken = false;
            _desktop.TakesInput = true;
            _stage.Controlling = true;
            _focusCheck.Start();
            Refresh();
        }

        /// <param name="moveFocus">False when the person is clicking something else already, which would lose that click.</param>
        private void ReleaseControl(bool moveFocus = true)
        {
            if (!_focusCheck.Enabled) return;
            _focusCheck.Stop();
            _desktop.TakesInput = false;
            _stage.Controlling = false;
            if (moveFocus && ContainsFocus) _side.Stop.Select();
            Refresh();
        }

        private void CheckFocus()
        {
            // The control needs a moment to take the focus. Once it had it, losing it means the person moved on.
            if (_desktop.HasFocus) _controlTaken = true;
            else if (_controlTaken) ReleaseControl(false);
        }

        // ---- Corner and hiding ----

        private void GoToCorner()
        {
            ReleaseControl();
            FinishEditing();
            _fullMaximized = WindowState == FormWindowState.Maximized;
            WindowState = FormWindowState.Normal;
            _fullBounds = Bounds;
            _corner = true;

            MinimumSize = Size.Empty;
            _header.Visible = _side.Visible = false;
            _strip.Visible = true;
            _stage.IsBare = true;
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            Rectangle area = Screen.FromRectangle(_fullBounds).WorkingArea;
            int width = Theme.S(400);
            int height = width * _desktop.Size.Height / _desktop.Size.Width + _strip.Height;
            Bounds = new Rectangle(area.Right - width - Theme.S(16), area.Bottom - height - Theme.S(16), width, height);
            _openFull.Select();
        }

        private void LeaveCorner()
        {
            _corner = false;
            TopMost = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            _strip.Visible = false;
            _header.Visible = _side.Visible = true;
            _stage.IsBare = false;
            // The screen it was on may be gone.
            if (!Screen.GetWorkingArea(_fullBounds).IntersectsWith(_fullBounds)) _fullBounds.Location = Screen.PrimaryScreen.WorkingArea.Location;
            Bounds = _fullBounds;
            MinimumSize = new Size(Theme.S(780), Theme.S(500));
            if (_fullMaximized) WindowState = FormWindowState.Maximized;
            _stage.PerformLayout();
        }

        /// <summary>
        /// Hides the window by moving it off the screen instead of minimizing it. Windows stops
        /// drawing the second desktop for a minimized window, and then the macro sees a frozen game.
        /// </summary>
        private void Park()
        {
            if (_parked) return;
            ReleaseControl();
            FinishEditing();
            Native.GetWindowRect(Handle, out _parkedFrom);
            _parking = _parked = true;
            GiveFocusAway();
            Native.SetWindowPos(Handle, Native.HWND_BOTTOM, OffScreen, OffScreen, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            _parking = false;
            _tray.Visible = true;
            if (_saidWhereItWent) return;
            _saidWhereItWent = true;
            _tray.ShowBalloonTip(5000, _desktop.Phase == Phase.Off ? "Waiting for the schedule" : "Still running", "Click here or on Backshift in the taskbar to see it again.", ToolTipIcon.None);
        }

        private void BringBack()
        {
            // Unlike the window state, this brings back a maximized one as it was.
            if (WindowState == FormWindowState.Minimized) Native.ShowWindow(Handle, Native.SW_RESTORE);
            if (_parked)
            {
                _parked = false;
                var spot = Rectangle.FromLTRB(_parkedFrom.Left, _parkedFrom.Top, _parkedFrom.Right, _parkedFrom.Bottom);
                // The screen it was on may be gone.
                if (!Screen.GetWorkingArea(spot).IntersectsWith(spot)) spot.Location = Screen.PrimaryScreen.WorkingArea.Location;
                Native.SetWindowPos(Handle, _corner ? TopMostWindow : TopWindow, spot.X, spot.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_SHOWWINDOW);
            }
            _hasNews = false;
            Activate();
            Refresh();
        }

        private void GiveFocusAway()
        {
            IntPtr next = Handle;
            for (int i = 0; i < 500 && (next = Native.GetWindow(next, Native.GW_HWNDNEXT)) != IntPtr.Zero; i++)
            {
                if (!Native.IsWindowVisible(next) || Native.IsIconic(next) || Native.GetWindowTextLength(next) == 0) continue;
                Native.SetForegroundWindow(next);
                return;
            }
            Native.SetForegroundWindow(Native.GetShellWindow());
        }

        protected override void WndProc(ref Message m)
        {
            bool isUp = _desktop != null && StaysUp;
            if (m.Msg == Native.WM_SYSCOMMAND && isUp)
            {
                int command = (int)m.WParam.ToInt64() & 0xFFF0;
                if (command == Native.SC_MINIMIZE || (command == Native.SC_RESTORE && _parked))
                {
                    // The taskbar asks an active window to minimize. If it's hidden already, the click meant "come back".
                    if (_parked) BringBack();
                    else Park();
                    return;
                }
            }
            base.WndProc(ref m);
            // Clicking the taskbar button or Alt+Tab brings a hidden window back.
            if (m.Msg == Native.WM_ACTIVATE && _parked && !_parking && ((int)m.WParam.ToInt64() & 0xFFFF) != 0)
                BeginInvoke((Action)BringBack);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            _hasNews = false;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            // "Show desktop" minimizes without asking the window. Undo that and hide the safe way.
            if (WindowState != FormWindowState.Minimized || _desktop == null || !StaysUp) return;
            BeginInvoke((Action)(() =>
            {
                Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
                Park();
            }));
        }

        // ---- Tray and closing ----

        private void SetUpTray()
        {
            _tray.Icon = new Icon(Icon, SystemInformation.SmallIconSize);
            var menu = new AppMenu();
            menu.Items.Add("Show Backshift", null, (s, e) => BringBack());
            menu.Items.Add("Stop second desktop", null, (s, e) => StopByHand());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Close Backshift", null, (s, e) =>
            {
                BringBack();
                Close();
            });
            _tray.ContextMenuStrip = menu;
            _tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) BringBack(); };
            _tray.BalloonTipClicked += (s, e) => BringBack();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel || !StaysUp || _quitWhenOff && _desktop.Phase == Phase.Off || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            if (_desktop.Phase == Phase.Closing)
            {
                _quitWhenOff = true;
                return;
            }
            using (var dialog = new CloseDialog(_desktop.Phase == Phase.Off))
            {
                dialog.ShowDialog(this);
                if (dialog.Choice == CloseChoice.Hide) Park();
                if (dialog.Choice != CloseChoice.Stop) return;
            }
            _quitWhenOff = true;
            if (_desktop.Phase == Phase.Off) e.Cancel = false;
            else StopByHand();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tray.Visible = false;
                _tray.Dispose();
                _focusCheck.Dispose();
                _timeCheck.Dispose();
                _desktop.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
