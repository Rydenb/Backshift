using System;
using System.Drawing;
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

        private readonly Panel _header = new Panel { Dock = DockStyle.Top, BackColor = Theme.Case };
        private readonly Label _state = new Label { AutoSize = true, ForeColor = Theme.Light, Font = Theme.Stamp(13) };
        private readonly Label _hint = new Label { AutoSize = true, ForeColor = Theme.Steel, Font = Theme.Text(9.75f) };
        private readonly ClockButton _toCorner = new ClockButton("Corner", ButtonLook.Quiet);
        private readonly ClockButton _hide = new ClockButton("Hide", ButtonLook.Quiet);
        private readonly ClockButton _settings = new ClockButton("Settings", ButtonLook.Quiet);
        private readonly Stage _stage = new Stage { Dock = DockStyle.Fill };
        private readonly Rack _rack = new Rack { Dock = DockStyle.Bottom };

        private readonly Panel _strip = new Panel { Dock = DockStyle.Bottom, BackColor = Theme.Case, Visible = false };
        private readonly Label _counter = new Label { AutoSize = true, ForeColor = Theme.Light, Font = Theme.Stamp(11) };
        private readonly ClockButton _openFull = new ClockButton("Open", ButtonLook.Quiet);
        private readonly ClockButton _hideCorner = new ClockButton("Hide", ButtonLook.Quiet);

        private readonly NotifyIcon _tray = new NotifyIcon();
        private readonly Timer _focusCheck = new Timer { Interval = 200 };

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
            BackColor = Theme.Case;
            Font = Theme.Text(9.75f);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Theme.S(1120), Theme.S(48 + 630 + 8 + 108));
            MinimumSize = new Size(Theme.S(720), Theme.S(480));
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            _header.Height = Theme.S(48);
            _header.Controls.AddRange(new Control[] { _state, _hint, _toCorner, _hide, _settings });
            _header.Layout += (s, e) => LayoutHeader();
            _strip.Height = Theme.S(34);
            _strip.Controls.AddRange(new Control[] { _counter, _openFull, _hideCorner });
            _strip.Layout += (s, e) => LayoutStrip();
            Controls.AddRange(new Control[] { _stage, _strip, _rack, _header });

            // The window's own context exists from here on, so other threads can hand work to it.
            _link = new LinkHost(SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext(), preview);
            _link.ShowRequested += BringBack;
            _desktop = new SecondDesktop(file, _link, preview);
            _desktop.Changed += Refresh;

            _toCorner.Click += (s, e) => GoToCorner();
            _openFull.Click += (s, e) => LeaveCorner();
            _hide.Click += (s, e) => Park();
            _hideCorner.Click += (s, e) => Park();
            _settings.Click += (s, e) => ShowSettings();
            _rack.Main.Click += (s, e) => Start();
            _rack.Stop.Click += (s, e) => _desktop.Close();
            _rack.Add.Click += (s, e) => EditProgram(new ProgramEntry { KeepOpen = true, DelaySeconds = 20 }, true);
            _rack.CardClicked += ShowCardMenu;
            _stage.Action.Click += (s, e) => StageAction();
            _stage.Second.Click += (s, e) => System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(Log.Folder) { UseShellExecute = true });
            _stage.MouseDown += OnStageMouseDown;
            _stage.MouseDoubleClick += (s, e) => { if (_corner) LeaveCorner(); };
            foreach (Control outside in new Control[] { _header, _state, _hint, _rack })
                outside.MouseDown += (s, e) => ReleaseControl();
            Deactivate += (s, e) => ReleaseControl();
            _focusCheck.Tick += (s, e) => CheckFocus();

            SetUpTray();
            _rack.Fill(_file.Settings.Programs);
            _stage.Shape = new Size(_file.Settings.Width, _file.Settings.Height);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _desktop.Attach(_preview ? (IDesktopView)new PreviewView(_stage.Picture) : new RemoteDesktopView(_stage.Picture));
            _link.Listen();
            Refresh();
            (_rack.Main.Enabled ? _rack.Main : _stage.Action).Select();
        }

        // ---- What the window shows ----

        private new void Refresh()
        {
            if (IsDisposed) return;
            Phase phase = _desktop.Phase;
            bool on = phase == Phase.Opening || phase == Phase.Running;
            bool canStart = _preview || (!ChildSession.IsHomeEdition && ChildSession.IsAllowed);

            _rack.Main.Enabled = canStart && _file.Settings.Programs.Count > 0;
            _rack.Stop.Enabled = on;
            _rack.Main.Visible = phase == Phase.Off;
            _rack.Stop.Visible = phase != Phase.Off;
            if (phase != _shownPhase && ContainsFocus && (phase == Phase.Off || phase == Phase.Opening))
            {
                // The two buttons share a place, so the keyboard focus moves along when they swap.
                (phase == Phase.Off ? _rack.Main : _rack.Stop).Select();
            }
            _shownPhase = phase;
            _rack.Show(_desktop.StatusOf);
            _toCorner.Enabled = _hide.Enabled = phase == Phase.Running;

            TimeSpan time = _desktop.RunningSince == null ? TimeSpan.Zero : DateTime.UtcNow - _desktop.RunningSince.Value;
            SetText(_state, phase == Phase.Off ? "Off" : phase == Phase.Opening ? "Opening" : phase == Phase.Closing ? "Closing"
                : "Running for " + Say.Duration(time));
            SetText(_counter, Say.Counter(time));
            SetText(_hint, !_desktop.HasPicture ? ""
                : _desktop.Title != null ? _desktop.Title + (_desktop.Detail == null ? "" : ". " + _desktop.Detail)
                : _desktop.TakesInput ? "Your mouse and keyboard are in the second desktop. Click outside the picture to take them back."
                : "Click the picture to use it.");
            _hint.ForeColor = _desktop.IsProblem ? Theme.RedOnCase : Theme.Steel;
            _tray.Text = phase == Phase.Running ? "Backshift, running for " + Say.Duration(time) : "Backshift";
            _tray.Visible = phase != Phase.Off || _parked;

            if (_desktop.HasPicture) _stage.ShowPicture();
            else ShowStageMessage(phase, canStart);

            if (phase == Phase.Off)
            {
                if (_corner) LeaveCorner();
                if (_quitWhenOff) BeginInvoke((Action)Close);
            }
        }

        private void ShowStageMessage(Phase phase, bool canStart)
        {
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
            else if (!_preview && ChildSession.Id != null)
                _stage.ShowMessage("Your second desktop is still open", "Press Start to see it again.", false, null, null);
            else if (_file.Settings.Programs.Count == 0)
                _stage.ShowMessage("Add your macro to begin", "It opens in a second desktop with its own mouse and keyboard, so you keep yours.", false, null, null);
            else
                _stage.ShowMessage("Your macro works here. You keep your mouse.",
                    "Start opens a second desktop with the programs below. Add your macro first if it isn't there yet.", false, null, null);
        }

        private static void SetText(Control control, string text)
        {
            if (control.Text != text) control.Text = text;
        }

        private void LayoutHeader()
        {
            int middle = _header.Height / 2, x = Theme.S(20);
            _state.Location = new Point(x, middle - _state.Height / 2);
            _hint.Location = new Point(x + _state.Width + Theme.S(12), middle - _hint.Height / 2 + 1);
            x = _header.Width - Theme.S(12);
            foreach (ClockButton button in new[] { _settings, _hide, _toCorner })
            {
                button.Size = new Size(TextRenderer.MeasureText(button.Text, button.Font).Width + Theme.S(24), Theme.S(32));
                x -= button.Width;
                button.Location = new Point(x, middle - button.Height / 2);
                x -= Theme.S(2);
            }
        }

        private void LayoutStrip()
        {
            int middle = _strip.Height / 2;
            _counter.Location = new Point(Theme.S(10), middle - _counter.Height / 2);
            int x = _strip.Width - Theme.S(6);
            foreach (ClockButton button in new[] { _hideCorner, _openFull })
            {
                button.Size = new Size(TextRenderer.MeasureText(button.Text, button.Font).Width + Theme.S(16), Theme.S(26));
                x -= button.Width;
                button.Location = new Point(x, middle - button.Height / 2);
            }
        }

        // ---- Actions ----

        private void Start()
        {
            _stage.Shape = new Size(_file.Settings.Width, _file.Settings.Height);
            _desktop.Open();
        }

        private async void StageAction()
        {
            if (_desktop.IsProblem)
            {
                Start();
                return;
            }
            _askingWindows = true;
            Refresh();
            string problem = await Task.Run(() => ChildSession.AskAdministrator(true));
            _askingWindows = false;
            if (problem != null) MessageBox.Show(this, problem, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Refresh();
        }

        private void ShowSettings()
        {
            using (var dialog = new SettingsDialog(_file.Settings, _desktop.Phase == Phase.Off, _preview))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK) _file.Save();
            }
            Refresh();
        }

        private void EditProgram(ProgramEntry entry, bool isNew)
        {
            using (var dialog = new ProgramDialog(entry, isNew))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
            }
            if (isNew) _file.Settings.Programs.Add(entry);
            SaveList();
        }

        private void SaveList()
        {
            _file.Save();
            _rack.Fill(_file.Settings.Programs);
            _desktop.ListChanged();
            Refresh();
        }

        private void ShowCardMenu(ProgramCard card)
        {
            ProgramEntry entry = card.Entry;
            var list = _file.Settings.Programs;
            int place = list.IndexOf(entry);
            var menu = new ContextMenuStrip();
            if (_desktop.Phase == Phase.Running)
            {
                if (card.IsUp) menu.Items.Add("Close it", null, (s, e) => _desktop.CloseProgram(entry.Id));
                else menu.Items.Add("Start it now", null, (s, e) => _desktop.StartProgram(entry.Id));
                menu.Items.Add(new ToolStripSeparator());
            }
            menu.Items.Add("Edit", null, (s, e) => EditProgram(entry, false));
            menu.Items.Add("Start it earlier", null, (s, e) => MoveProgram(place, -1)).Enabled = place > 0;
            menu.Items.Add("Start it later", null, (s, e) => MoveProgram(place, 1)).Enabled = place < list.Count - 1;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Remove from the list", null, (s, e) =>
            {
                list.Remove(entry);
                SaveList();
            });
            menu.Closed += (s, e) => BeginInvoke((Action)menu.Dispose);
            menu.Show(card, new Point(0, 0), ToolStripDropDownDirection.AboveRight);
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

        private void ReleaseControl()
        {
            if (!_desktop.TakesInput) return;
            _focusCheck.Stop();
            _desktop.TakesInput = false;
            _stage.Controlling = false;
            if (ContainsFocus) _rack.Stop.Select();
            Refresh();
        }

        private void CheckFocus()
        {
            // The control needs a moment to take the focus. Once it had it, losing it means the person moved on.
            if (_desktop.HasFocus) _controlTaken = true;
            else if (_controlTaken) ReleaseControl();
        }

        // ---- Corner and hiding ----

        private void GoToCorner()
        {
            ReleaseControl();
            _fullMaximized = WindowState == FormWindowState.Maximized;
            WindowState = FormWindowState.Normal;
            _fullBounds = Bounds;
            _corner = true;

            MinimumSize = Size.Empty;
            _header.Visible = _rack.Visible = false;
            _strip.Visible = true;
            _stage.IsBare = true;
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            Rectangle area = Screen.FromRectangle(_fullBounds).WorkingArea;
            int width = Theme.S(400);
            int height = width * _file.Settings.Height / _file.Settings.Width + _strip.Height;
            Bounds = new Rectangle(area.Right - width - Theme.S(16), area.Bottom - height - Theme.S(16), width, height);
            _openFull.Select();
        }

        private void LeaveCorner()
        {
            _corner = false;
            TopMost = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            _strip.Visible = false;
            _header.Visible = _rack.Visible = true;
            _stage.IsBare = false;
            Bounds = _fullBounds;
            MinimumSize = new Size(Theme.S(720), Theme.S(480));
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
            Native.GetWindowRect(Handle, out _parkedFrom);
            _parking = _parked = true;
            GiveFocusAway();
            Native.SetWindowPos(Handle, Native.HWND_BOTTOM, OffScreen, OffScreen, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            _parking = false;
            _tray.Visible = true;
            if (_saidWhereItWent) return;
            _saidWhereItWent = true;
            _tray.ShowBalloonTip(5000, "Still running", "Click here or on Backshift in the taskbar to see it again.", ToolTipIcon.None);
        }

        private void BringBack()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (_parked)
            {
                _parked = false;
                var spot = Rectangle.FromLTRB(_parkedFrom.Left, _parkedFrom.Top, _parkedFrom.Right, _parkedFrom.Bottom);
                // The screen it was on may be gone.
                if (!Screen.GetWorkingArea(spot).IntersectsWith(spot)) spot.Location = Screen.PrimaryScreen.WorkingArea.Location;
                Native.SetWindowPos(Handle, _corner ? TopMostWindow : TopWindow, spot.X, spot.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_SHOWWINDOW);
            }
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
            bool isUp = _desktop != null && _desktop.Phase != Phase.Off;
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            // "Show desktop" minimizes without asking the window. Undo that and hide the safe way.
            if (WindowState != FormWindowState.Minimized || _desktop == null || _desktop.Phase == Phase.Off) return;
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
            var menu = new ContextMenuStrip();
            menu.Items.Add("Show Backshift", null, (s, e) => BringBack());
            menu.Items.Add("Stop second desktop", null, (s, e) => _desktop.Close());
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
            if (e.Cancel || _desktop.Phase == Phase.Off || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            if (_desktop.Phase == Phase.Closing)
            {
                _quitWhenOff = true;
                return;
            }
            using (var dialog = new CloseDialog())
            {
                dialog.ShowDialog(this);
                if (dialog.Choice == CloseChoice.Hide) Park();
                if (dialog.Choice != CloseChoice.Stop) return;
            }
            _quitWhenOff = true;
            _desktop.Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tray.Visible = false;
                _tray.Dispose();
                _focusCheck.Dispose();
                _desktop.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
