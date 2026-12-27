using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using Backshift.Core;
using Backshift.Windows;

namespace Backshift.App
{
    internal enum Phase { Off, Opening, Running, Closing }

    /// <summary>
    /// Opens the second desktop, gets the helper running in it, keeps the connection up and closes
    /// it all again. The window only shows what this says.
    /// </summary>
    internal sealed class SecondDesktop : IDisposable
    {
        private static readonly TimeSpan HelperPatience = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan SlowSignIn = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan PoliteClose = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan LongestClose = TimeSpan.FromSeconds(25);
        private static readonly TimeSpan LongestClearing = TimeSpan.FromSeconds(20);
        private const int MostReconnects = 5;
        // Windows waits a while before it opens the last startup apps.
        private static readonly TimeSpan StartupHold = TimeSpan.FromSeconds(90);
        private DateTime? _releaseAt;

        private readonly SettingsFile _file;
        private readonly LinkHost _link;
        private readonly bool _preview;
        private readonly Timer _timer = new Timer { Interval = 500 };
        private IDesktopView _view;
        private DateTime _phaseSince;
        private DateTime _connectedAt;
        private DateTime? _signedInAt;
        private DateTime? _helperStartedAt;
        private DateTime? _reconnectAt;
        private int _helperStarts;
        private int _reconnects;
        private DateTime? _clearBy;
        private bool _standby;
        private bool _viewLost;
        private bool _triedRunOnce;
        private bool _isLeftover;
        // What it was opened with. Changes to these wait for the next start, even when the picture has to reconnect.
        private Settings _opened;

        public SecondDesktop(SettingsFile file, LinkHost link, bool preview)
        {
            _file = file;
            _link = link;
            _preview = preview;
            _link.HelperArrived += OnHelperArrived;
            _link.Received += OnReceived;
            _timer.Tick += (s, e) => Tick(DateTime.UtcNow);
        }

        /// <summary>Something the window shows has changed.</summary>
        public event Action Changed;

        /// <summary>Something stopped or got stuck without the person asking for it.</summary>
        public event Action<string, string> Trouble;

        public Phase Phase { get; private set; }

        /// <summary>What's happening right now, or what went wrong last time.</summary>
        public string Title { get; private set; }
        public string Detail { get; private set; }
        public bool IsProblem { get; private set; }
        public DateTime? RunningSince { get; private set; }

        /// <summary>The size of the one that's open, or was last.</summary>
        public System.Drawing.Size Size => _opened == null ? new System.Drawing.Size(_file.Settings.Width, _file.Settings.Height)
            : new System.Drawing.Size(_opened.Width, _opened.Height);

        private IReadOnlyList<ProgramStatus> Statuses { get; set; } = new ProgramStatus[0];

        public ProgramStatus StatusOf(string id) => Statuses.FirstOrDefault(s => s.Id == id);

        /// <summary>The second desktop is on screen, even if the programs in it aren't started yet.</summary>
        public bool HasPicture => _signedInAt != null && !_viewLost && (Phase == Phase.Opening || Phase == Phase.Running);

        public bool TakesInput
        {
            get => _view != null && _view.TakesInput;
            set
            {
                if (_view != null) _view.TakesInput = value;
            }
        }

        public bool HasFocus => _view != null && _view.HasFocus;

        /// <summary>Keeps the PC awake while it waits for the schedule, too.</summary>
        public bool Standby
        {
            set
            {
                if (_standby == value) return;
                _standby = value;
                UpdateAwake();
            }
        }

        /// <summary>Uses this view from now on. Called once, when the window exists.</summary>
        public void Attach(IDesktopView view)
        {
            _view = view;
            _view.SignedIn += OnSignedIn;
            _view.Lost += OnViewLost;
        }

        public void Open()
        {
            if (Phase != Phase.Off) return;
            Log.Write("Start. Windows " + ChildSession.WindowsVersion);
            _signedInAt = null;
            _helperStartedAt = null;
            _helperStarts = 0;
            _reconnects = 0;
            _reconnectAt = null;
            Statuses = new ProgramStatus[0];
            _isLeftover = false;
            _opened = new Settings { Width = _file.Settings.Width, Height = _file.Settings.Height, Sound = _file.Settings.Sound };
            Enter(Phase.Opening, "Opening the second desktop",
                "If Windows asks for a password, type your account password. A PIN won't work there.");
            _clearBy = null;
            _triedRunOnce = _file.Settings.UseRunOnce && !_preview;
            if (_triedRunOnce) InsideLauncher.AskWindowsToStartIt();
            _timer.Start();
            int? leftover = _preview ? null : ChildSession.Id;
            if (leftover != null && !InsideLauncher.IsReady(leftover.Value) && ChildSession.ProgramsIn(leftover.Value).Count == 0)
            {
                // Windows can keep an empty one around, which nobody could sign in to again.
                Log.Write("Clearing away an empty second desktop first");
                ChildSession.SignOut();
                _clearBy = DateTime.UtcNow + LongestClearing;
                Say("Clearing away an old second desktop", "Nothing was open in it. A new one opens right after.");
                HoldStartupApps();
                return;
            }
            // In one that's still open they had their turn already.
            _isLeftover = leftover != null;
            if (!_isLeftover) HoldStartupApps();
            Connect();
        }

        private void HoldStartupApps()
        {
            if (_preview) return;
            StartupApps.Hold(_file.Settings);
            _releaseAt = DateTime.MaxValue;
        }

        private void ReleaseStartupApps()
        {
            if (_releaseAt == null) return;
            _releaseAt = null;
            StartupApps.Release();
        }

        /// <summary>Left behind, it would open the helper on the person's own desktop at their next sign-in.</summary>
        private void ForgetStartRequest()
        {
            if (!_triedRunOnce) return;
            _triedRunOnce = false;
            InsideLauncher.ForgetStartRequest();
        }

        /// <summary>Closes a second desktop that stayed open after the app was gone.</summary>
        public void CloseLeftover()
        {
            if (Phase != Phase.Off) return;
            Log.Write("Closing a second desktop from before");
            BeginClosing();
            _timer.Start();
        }

        public void Close()
        {
            if (Phase == Phase.Off || Phase == Phase.Closing) return;
            Log.Write("Stop");
            BeginClosing();
        }

        private void BeginClosing()
        {
            _clearBy = null;
            _view.TakesInput = false;
            Enter(Phase.Closing, "Closing the second desktop", "Your programs get a few seconds to close.");
            if (_link.HasHelper) _link.Send(new LinkMessage { Type = LinkMessage.End });
            else if (!_preview) ChildSession.SignOut();
        }

        public void StartProgram(string id) => _link.Send(new LinkMessage { Type = LinkMessage.StartOne, Id = id });
        public void CloseProgram(string id) => _link.Send(new LinkMessage { Type = LinkMessage.CloseOne, Id = id });

        /// <summary>Pauses the macro and shows its window large, and the other way around.</summary>
        public void EditProgramInside(string id) => _link.Send(new LinkMessage { Type = LinkMessage.EditOne, Id = id });
        public void FinishEditing(string id) => _link.Send(new LinkMessage { Type = LinkMessage.EditDone, Id = id });

        /// <summary>For after the choice of startup apps changed.</summary>
        public void CloseStartupApps()
        {
            if (Phase == Phase.Running) Send(LinkMessage.CloseStartup, false);
        }

        private void Send(string type, bool startAll) => _link.Send(new LinkMessage
        {
            Type = type, List = _file.Settings.Programs, StartAll = startAll,
            // In one that was open already, those that are open now were opened by hand.
            BlockStartup = _file.Settings.BlockStartup && !(startAll && _isLeftover),
            StartupExceptions = _file.Settings.StartupExceptions, StartupExtras = _file.Settings.StartupExtras
        });

        /// <summary>Tells the helper about an edited list. New programs wait to be started by hand.</summary>
        public void ListChanged() => _link.Send(new LinkMessage { Type = LinkMessage.Programs, List = _file.Settings.Programs });

        public void Dispose()
        {
            _timer.Dispose();
            ReleaseStartupApps();
            ForgetStartRequest();
            _view?.Dispose();
            _standby = false;
            UpdateAwake();
        }

        private void Connect()
        {
            _viewLost = false;
            _connectedAt = DateTime.UtcNow;
            try
            {
                _view.Open(_opened);
            }
            catch (Exception ex)
            {
                Exception cause = ex.InnerException ?? ex;
                Log.Write("Couldn't open: " + cause);
                TurnOff("The second desktop didn't open", cause.Message, true);
            }
        }

        private void OnSignedIn()
        {
            _signedInAt = DateTime.UtcNow;
            if (_releaseAt == DateTime.MaxValue) _releaseAt = DateTime.UtcNow + StartupHold;
            _reconnects = 0;
            _view.TakesInput = false;
            if (_link.HasHelper) GetToWork();
            else if (Phase == Phase.Opening) Say("Starting your programs", "This can take half a minute.");
        }

        private void OnHelperArrived()
        {
            if (Phase == Phase.Closing) _link.Send(new LinkMessage { Type = LinkMessage.End });
            // Otherwise the picture isn't up yet, and signing in continues from there. That happens when
            // the app was restarted while its second desktop stayed open.
            else if (_signedInAt != null) GetToWork();
        }

        /// <summary>Both the picture and the helper are there.</summary>
        private void GetToWork()
        {
            // The helper skips programs that are already open, so asking again never opens two.
            bool firstTime = Phase == Phase.Opening;
            Send(LinkMessage.Programs, firstTime);
            if (!firstTime)
            {
                Say(null, null);
                return;
            }
            RunningSince = DateTime.UtcNow;
            UpdateAwake();
            Enter(Phase.Running, null, null);
        }

        private void OnReceived(LinkMessage message)
        {
            if (message.Type != LinkMessage.StatusReport || message.Status == null) return;
            string stopped = Phase == Phase.Running ? Alerts.About(_file.Settings.Programs, Statuses, message.Status) : null;
            Statuses = message.Status;
            if (stopped != null) Trouble?.Invoke("Something stopped in the second desktop", stopped);
            Changed?.Invoke();
        }

        private void OnViewLost(string problem)
        {
            _viewLost = true;
            if (Phase == Phase.Off) return;
            bool stillThere = !_preview && ChildSession.Id != null;

            if (Phase == Phase.Closing)
            {
                if (!stillThere) TurnOff(null, null, false);
                return;
            }
            if (RunningSince == null && _signedInAt == null)
            {
                TurnOff("The second desktop didn't open", problem ?? "Windows closed it before it was ready.", true);
                return;
            }
            if (stillThere && _reconnects < MostReconnects)
            {
                _reconnects++;
                _reconnectAt = DateTime.UtcNow.AddSeconds(2 * _reconnects);
                Say("Reconnecting", problem);
                return;
            }
            if (problem == null) SayItsGone();
            else TurnOff("Lost the second desktop", problem, true);
        }

        private void SayItsGone()
        {
            TurnOff("The second desktop was signed out", null, false);
            Trouble?.Invoke("The second desktop was signed out", "Your programs in it are closed.");
        }

        private void Tick(DateTime now)
        {
            if (now >= _releaseAt) ReleaseStartupApps();
            if (_clearBy != null)
            {
                if (ChildSession.Id == null)
                {
                    _clearBy = null;
                    Enter(Phase.Opening, "Opening the second desktop",
                        "If Windows asks for a password, type your account password. A PIN won't work there.");
                    Connect();
                }
                else if (now >= _clearBy)
                {
                    _clearBy = null;
                    TurnOff("An old second desktop won't close", "Restart your PC, then press Start.", true);
                }
                return;
            }
            if (_reconnectAt != null && now >= _reconnectAt && Phase != Phase.Closing)
            {
                _reconnectAt = null;
                // Connecting now would open a new, empty one.
                if (!_preview && ChildSession.Id == null) SayItsGone();
                else Connect();
                return;
            }

            if (Phase == Phase.Closing) FinishClosing(now);
            else if (!_viewLost)
            {
                if (_signedInAt == null) CheckSignIn(now);
                else if (!CheckPicture(now)) return;
                else if (!_link.HasHelper) FindHelper(now);
            }
            Changed?.Invoke();
        }

        /// <summary>Notices a dead picture even if the control never reported it.</summary>
        private bool CheckPicture(DateTime now)
        {
            if (_view.IsConnected)
            {
                _connectedAt = now;
                return true;
            }
            if (now - _connectedAt < TimeSpan.FromSeconds(5)) return true;
            Log.Write("The picture is gone without a reason from Windows");
            OnViewLost("The connection stopped.");
            return false;
        }

        private void CheckSignIn(DateTime now)
        {
            // Explorer running in there is as good a sign as the control's own event. In one from before it was
            // running all along, so then the picture has to be there as well.
            int? session = _preview ? null : ChildSession.Id;
            if (session != null && InsideLauncher.IsReady(session.Value) && (!_isLeftover || _view.IsUp)) OnSignedIn();
            else if (Phase == Phase.Opening && now - _phaseSince > SlowSignIn && Title != StillOpening)
            {
                const string advice = "Look for a Windows sign-in prompt. It may be behind another window.";
                Say(StillOpening, advice);
                Trouble?.Invoke("The second desktop is still opening", advice);
            }
        }

        private const string StillOpening = "Still opening";

        private void FinishClosing(DateTime now)
        {
            bool gone = _preview ? !_link.HasHelper : ChildSession.Id == null;
            if (gone)
            {
                _view.Disconnect();
                TurnOff(null, null, false);
            }
            else if (now - _phaseSince > LongestClose)
            {
                _view.Disconnect();
                TurnOff("Windows is still closing the second desktop", "Give it a moment before you start it again.", true);
            }
            else if (now - _phaseSince > PoliteClose && !_preview)
            {
                ChildSession.SignOut();
            }
        }

        private void FindHelper(DateTime now)
        {
            if (_helperStartedAt != null && now - _helperStartedAt < HelperPatience) return;

            if (_helperStarts >= 2)
            {
                // Plan B needs to be in place before the second desktop signs in, so it's for next time.
                if (!_file.Settings.UseRunOnce && !_preview)
                {
                    _file.Settings.UseRunOnce = true;
                    _file.Save();
                }
                Say("Your programs didn't start", _triedRunOnce
                    ? "Click the picture and open Backshift inside the second desktop. That starts them."
                    : "Press Stop and then Start, and Backshift will try another way in.", true);
                return;
            }

            try
            {
                if (_preview)
                {
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath, InsideLauncher.InsideArgument) { UseShellExecute = false });
                }
                else
                {
                    int? session = ChildSession.Id;
                    if (session == null || !InsideLauncher.Start(session.Value)) return;
                }
                _helperStartedAt = now;
                _helperStarts++;
            }
            catch (Win32Exception ex)
            {
                Log.Write("Couldn't start the helper: " + ex.NativeErrorCode + " " + ex.Message);
                _helperStartedAt = now;
                _helperStarts++;
            }
        }

        private void TurnOff(string title, string detail, bool isProblem)
        {
            _timer.Stop();
            ReleaseStartupApps();
            ForgetStartRequest();
            _reconnectAt = null;
            _signedInAt = null;
            RunningSince = null;
            Statuses = new ProgramStatus[0];
            _view.TakesInput = false;
            _view.Dispose();
            UpdateAwake();
            Enter(Phase.Off, title, detail, isProblem);
        }

        private void Enter(Phase phase, string title, string detail, bool isProblem = false)
        {
            Phase = phase;
            _phaseSince = DateTime.UtcNow;
            Say(title, detail, isProblem);
        }

        private void Say(string title, string detail, bool isProblem = false)
        {
            bool isNew = isProblem && (!IsProblem || Title != title);
            Title = title;
            Detail = detail;
            IsProblem = isProblem;
            Changed?.Invoke();
            if (isNew) Trouble?.Invoke(title, detail);
        }

        private void UpdateAwake()
        {
            bool awake = _standby || (RunningSince != null && _file.Settings.KeepAwake);
            Native.SetThreadExecutionState(Native.ES_CONTINUOUS | (awake ? Native.ES_SYSTEM_REQUIRED : 0));
        }
    }
}
