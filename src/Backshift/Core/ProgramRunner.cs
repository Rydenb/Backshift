using System;
using System.Collections.Generic;
using System.Linq;

namespace Backshift.Core
{
    /// <summary>A program that was started and may still be open.</summary>
    internal interface IStartedProgram
    {
        /// <summary>False when Windows passed the target on and left no process to follow.</summary>
        bool CanFollow { get; }
        bool IsRunning { get; }
        bool HasWindow { get; }
        void AskToClose();
        void ForceClose();
    }

    internal interface IProgramStarter
    {
        /// <summary>Throws an exception whose message can be shown to the person.</summary>
        IStartedProgram Start(ProgramEntry entry);

        /// <summary>One that's open already, or null when there's none or it can't be told.</summary>
        IStartedProgram Find(ProgramEntry entry);

        /// <summary>Presses a key the way a person would, for whichever program listens to it.</summary>
        void PressKey(string key);
    }

    /// <summary>
    /// Starts one program, notices when it closes, and reopens it if asked to.
    /// Holds no clock and touches no Windows API, so it can be tested anywhere.
    /// </summary>
    internal sealed class ProgramRunner
    {
        // Roblox can spend a while updating itself before the game process appears.
        private static readonly TimeSpan TimeToAppear = TimeSpan.FromSeconds(90);
        // A program that lasted this long is considered healthy again.
        private static readonly TimeSpan Healthy = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan TimeToClose = TimeSpan.FromSeconds(4);
        // Wait longer each time it closes early, then give up.
        private static readonly int[] ReopenAfterSeconds = { 3, 10, 30, 60, 60 };
        // Many macros close the game and join again by themselves, and some restart for an update.
        // Give them the first go.
        private const int ReopenNamedAfterSeconds = 20;
        // The wait before the start key counts from the program's window, or from here if it never shows one.
        private static readonly TimeSpan LongestWindowWait = TimeSpan.FromSeconds(60);

        private readonly IProgramStarter _starter;
        private IStartedProgram _program;
        private DateTime? _startAt;
        private DateTime? _closeBy;
        private DateTime? _restartAt;
        private DateTime? _pressAt;
        private DateTime _startedAt;
        private bool _appeared;
        private bool _keyWaitsForWindow;
        private bool _reopening;
        private bool _paused;
        private int _earlyCloses;
        private int _reopened;

        public ProgramRunner(ProgramEntry entry, IProgramStarter starter)
        {
            Entry = entry;
            _starter = starter;
            Status = new ProgramStatus { Id = entry.Id };
        }

        public ProgramEntry Entry { get; set; }
        public ProgramStatus Status { get; private set; }
        public bool IsClosing => _closeBy != null;

        /// <summary>True during the one tick in which a reopened program is back.</summary>
        public bool JustReopened { get; private set; }

        /// <summary>Ticks all of them, and restarts the ones that go along with a reopened program.</summary>
        public static void TickAll(IReadOnlyList<ProgramRunner> runners, DateTime now)
        {
            foreach (ProgramRunner runner in runners) runner.Tick(now);
            for (int i = 0; i < runners.Count; i++)
            {
                if (!runners[i].JustReopened) continue;
                DateTime when = now;
                foreach (ProgramRunner later in runners.Skip(i + 1).Where(r => !r.Entry.IsOff))
                {
                    when = when.AddSeconds(later.Entry.DelaySeconds);
                    if (later.Entry.RestartAlong && !later._paused) later.Restart(now, when);
                }
            }
        }

        public void StartAt(DateTime when)
        {
            if (Status.State == ProgramState.Starting || Status.State == ProgramState.Running) return;
            _earlyCloses = 0;
            _reopened = 0;
            _closeBy = null;
            _restartAt = null;
            _reopening = false;
            _startAt = when;
            Set(ProgramState.Waiting, when);
        }

        /// <summary>Follows a program that was open before this runner existed. It keeps going as it is, so it gets no key.</summary>
        public bool Adopt(DateTime now)
        {
            if (_closeBy != null || Status.State == ProgramState.Waiting || Status.State == ProgramState.Starting || Status.State == ProgramState.Running) return false;
            IStartedProgram open = _starter.Find(Entry);
            if (open == null) return false;
            _program = open;
            _startedAt = now;
            _appeared = true;
            _earlyCloses = 0;
            _reopened = 0;
            Set(ProgramState.Running, now);
            return true;
        }

        /// <summary>
        /// The person is in the program's window. It gets no key and isn't restarted until <see cref="Resume"/>,
        /// or until it closes. Returns false when it isn't running.
        /// </summary>
        public bool Pause()
        {
            if (Status.State != ProgramState.Running || _closeBy != null) return false;
            ForgetStartKey();
            return _paused = true;
        }

        public void Resume() => _paused = false;

        private void Restart(DateTime now, DateTime when)
        {
            if (Status.State != ProgramState.Starting && Status.State != ProgramState.Running) return;
            // Being closed for good.
            if (_closeBy != null && _restartAt == null) return;
            Close(now);
            _restartAt = when;
            if (_closeBy == null) Finish(now);
        }

        /// <summary>Asks the program to close. It's ended by force if it hasn't after a few seconds.</summary>
        public void Close(DateTime now)
        {
            _startAt = null;
            _restartAt = null;
            _paused = false;
            ForgetStartKey();
            if (_program == null || !_program.CanFollow || !_program.IsRunning)
            {
                Finish(now);
                return;
            }
            _program.AskToClose();
            _closeBy = now + TimeToClose;
        }

        public void Tick(DateTime now)
        {
            JustReopened = false;
            if (_closeBy != null)
            {
                bool running = _program.IsRunning;
                if (running && now < _closeBy) return;
                if (running) _program.ForceClose();
                Finish(now);
                return;
            }

            if (_startAt != null)
            {
                if (_reopening && _program.IsRunning) TakeOver(now);
                else if (now >= _startAt) Start(now);
                return;
            }

            if (Status.State == ProgramState.Opened) PressStartKey(now);
            if (Status.State != ProgramState.Starting && Status.State != ProgramState.Running) return;

            if (_program.IsRunning)
            {
                if (!_appeared)
                {
                    _appeared = true;
                    JustReopened = _reopening;
                    _reopening = false;
                    _keyWaitsForWindow = Entry.StartKey.Length > 0;
                }
                Set(ProgramState.Running, _startedAt);
                PressStartKey(now);
            }
            else if (_appeared || now - _startedAt >= TimeToAppear)
            {
                HandleClosed(now);
            }
        }

        private void Start(DateTime now)
        {
            _startAt = null;
            _startedAt = now;
            _appeared = false;
            try
            {
                _program = _starter.Start(Entry);
            }
            catch (Exception ex)
            {
                // A missing file won't fix itself, so this isn't retried.
                _program = null;
                Set(ProgramState.Failed, now, ex.Message);
                return;
            }
            if (!_program.CanFollow && Entry.StartKey.Length > 0) _pressAt = now.AddSeconds(Entry.StartKeyDelaySeconds);
            Set(_program.CanFollow ? ProgramState.Starting : ProgramState.Opened, now);
        }

        /// <summary>It came back before its turn, so something else reopened it. Opening it again would make two.</summary>
        private void TakeOver(DateTime now)
        {
            _startAt = null;
            _reopening = false;
            _reopened--;
            _startedAt = now;
            _appeared = true;
            // It's a fresh start for the program, whoever did it, so it needs its key again.
            _keyWaitsForWindow = Entry.StartKey.Length > 0;
            Set(ProgramState.Running, now);
        }

        private void ForgetStartKey()
        {
            _pressAt = null;
            _keyWaitsForWindow = false;
        }

        private void PressStartKey(DateTime now)
        {
            if (_keyWaitsForWindow && (_program.HasWindow || now - _startedAt >= LongestWindowWait))
            {
                _keyWaitsForWindow = false;
                _pressAt = now.AddSeconds(Entry.StartKeyDelaySeconds);
            }
            if (_pressAt == null || now < _pressAt) return;
            _pressAt = null;
            _starter.PressKey(Entry.StartKey);
        }

        private void HandleClosed(DateTime now)
        {
            _paused = false;
            ForgetStartKey();
            bool wasHealthy = _appeared && now - _startedAt >= Healthy;
            _earlyCloses = wasHealthy ? 0 : _earlyCloses + 1;

            if (!Entry.KeepOpen)
            {
                Set(ProgramState.Closed, now, _appeared ? null : "Never appeared");
                return;
            }
            if (_earlyCloses > ReopenAfterSeconds.Length)
            {
                Set(ProgramState.Failed, now, "Keeps closing at once");
                return;
            }
            _reopened++;
            _reopening = true;
            int wait = ReopenAfterSeconds[Math.Max(0, _earlyCloses - 1)];
            _startAt = now.AddSeconds(Entry.IsLink || Entry.Watch.Length > 0 ? Math.Max(ReopenNamedAfterSeconds, wait) : wait);
            Set(ProgramState.Waiting, _startAt.Value);
        }

        private void Finish(DateTime now)
        {
            _closeBy = null;
            _program = null;
            _reopening = false;
            if (_restartAt == null)
            {
                Set(ProgramState.Off, now);
                return;
            }
            _startAt = _restartAt;
            _restartAt = null;
            Set(ProgramState.Waiting, _startAt.Value);
        }

        private void Set(ProgramState state, DateTime at, string note = null)
        {
            Status = new ProgramStatus
            {
                Id = Entry.Id,
                State = state,
                At = Say.ToUnix(at),
                Reopened = _reopened,
                Note = note
            };
        }
    }
}
