using System;

namespace Backshift.Core
{
    /// <summary>A program that was started and may still be open.</summary>
    internal interface IStartedProgram
    {
        /// <summary>False when Windows passed the target on and left no process to follow.</summary>
        bool CanFollow { get; }
        bool IsRunning { get; }
        void AskToClose();
        void ForceClose();
    }

    internal interface IProgramStarter
    {
        /// <summary>Throws an exception whose message can be shown to the person.</summary>
        IStartedProgram Start(ProgramEntry entry);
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

        private readonly IProgramStarter _starter;
        private IStartedProgram _program;
        private DateTime? _startAt;
        private DateTime? _closeBy;
        private DateTime _startedAt;
        private bool _appeared;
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

        public void StartAt(DateTime when)
        {
            if (Status.State == ProgramState.Starting || Status.State == ProgramState.Running) return;
            _earlyCloses = 0;
            _reopened = 0;
            _closeBy = null;
            _startAt = when;
            Set(ProgramState.Waiting, when);
        }

        /// <summary>Asks the program to close. It's ended by force if it hasn't after a few seconds.</summary>
        public void Close(DateTime now)
        {
            _startAt = null;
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
                if (now >= _startAt) Start(now);
                return;
            }

            if (Status.State != ProgramState.Starting && Status.State != ProgramState.Running) return;

            if (_program.IsRunning)
            {
                _appeared = true;
                Set(ProgramState.Running, _startedAt);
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
            Set(_program.CanFollow ? ProgramState.Starting : ProgramState.Opened, now);
        }

        private void HandleClosed(DateTime now)
        {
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
            _startAt = now.AddSeconds(ReopenAfterSeconds[Math.Max(0, _earlyCloses - 1)]);
            Set(ProgramState.Waiting, _startAt.Value);
        }

        private void Finish(DateTime now)
        {
            _closeBy = null;
            _program = null;
            Set(ProgramState.Off, now);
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
