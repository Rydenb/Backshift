using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Backshift.Core;

namespace Backshift.Windows
{
    /// <summary>
    /// The copy of the app that runs inside the second desktop. It has no window. It starts the
    /// programs there, watches them, and signs the second desktop out at the end.
    /// </summary>
    internal sealed class Helper
    {
        private static readonly TimeSpan GiveUpFindingApp = TimeSpan.FromMinutes(1);
        // Without the app's window nothing draws this desktop, so macros can't see the game anyway.
        private static readonly TimeSpan LeaveWithoutApp = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan LongestShellWait = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan LongestClose = TimeSpan.FromSeconds(8);

        private readonly ConcurrentQueue<LinkMessage> _inbox = new ConcurrentQueue<LinkMessage>();
        private readonly ProgramStarter _starter = new ProgramStarter();
        private List<ProgramRunner> _runners = new List<ProgramRunner>();
        // Taken off the list while running. They still need their ticks until they've closed.
        private readonly List<ProgramRunner> _removed = new List<ProgramRunner>();
        private volatile LinkEnd _link;
        private DateTime _nextConnect;
        private int _child = -1;
        private bool _misplaced;
        private bool _preview;
        private DateTime? _endBy;
        private bool _startAll;
        private StartupCloser _closer;
        private readonly MacroWindow _macro;
        private string _lastReport = "";
        private DateTime _lastReportAt;

        private Helper() => _macro = new MacroWindow(_starter);

        public static int Run()
        {
            Log.Open("second-desktop");
            using (var only = new Mutex(false, @"Local\Backshift.Helper"))
            {
                bool mine;
                try
                {
                    mine = only.WaitOne(0);
                }
                catch (AbandonedMutexException)
                {
                    mine = true;
                }
                if (!mine) return 0;
                try
                {
                    Log.Write("Helper started in session " + ChildSession.Current);
                    InsideLauncher.ForgetStartRequest();
                    new Helper().Loop();
                }
                catch (Exception ex)
                {
                    Log.Write("Helper stopped: " + ex);
                    return 1;
                }
                finally
                {
                    only.ReleaseMutex();
                }
            }
            return 0;
        }

        private void Loop()
        {
            DateTime started = DateTime.UtcNow;
            DateTime lastContact = started;
            while (true)
            {
                DateTime now = DateTime.UtcNow;
                if (_link == null && now >= _nextConnect)
                {
                    Connect();
                    _nextConnect = DateTime.UtcNow.AddSeconds(2);
                }
                if (_link != null) lastContact = now;
                if (_misplaced)
                {
                    Log.Write("This isn't the second desktop, so there's nothing to do here");
                    return;
                }

                bool everMet = _child >= 0;
                if (!everMet && now - started > GiveUpFindingApp)
                {
                    Log.Write("Backshift isn't running, so there's nothing to do");
                    return;
                }
                if (everMet && _endBy == null && now - lastContact > LeaveWithoutApp)
                {
                    Log.Write("Backshift has been gone for a while");
                    End(now);
                }

                while (_inbox.TryDequeue(out LinkMessage message)) Handle(message, now);

                bool desktopReady = Native.GetShellWindow() != IntPtr.Zero || now - started > LongestShellWait;
                if (desktopReady)
                {
                    // Only now, so the waits between programs count from when they can really start.
                    if (_startAll) StartAll(now);
                    ProgramRunner.TickAll(_runners, now);
                    if (_endBy == null) _closer?.Tick(now);
                }
                foreach (ProgramRunner runner in _removed) runner.Tick(now);
                _removed.RemoveAll(r => !r.IsClosing);
                Report(now);

                if (_endBy != null && (now >= _endBy || _runners.Concat(_removed).All(r => !r.IsClosing)))
                {
                    SignOut();
                    return;
                }
                Thread.Sleep(250);
            }
        }

        private void Connect()
        {
            LinkEnd link = Link.Connect(300, out LinkMessage welcome);
            if (link == null) return;
            if (!welcome.Preview && welcome.Child != ChildSession.Current)
            {
                // 0 means the app can't see the second desktop yet, so ask again.
                _misplaced = welcome.Child != 0 || welcome.Session == ChildSession.Current;
                link.Dispose();
                return;
            }
            _child = welcome.Child;
            _preview = welcome.Preview;
            if (!link.Send(new LinkMessage { Type = LinkMessage.Hello, Session = ChildSession.Current }))
            {
                link.Dispose();
                return;
            }
            _lastReport = "";
            _link = link;
            new Thread(() =>
            {
                LinkMessage message;
                while ((message = link.Receive()) != null) _inbox.Enqueue(message);
                link.Dispose();
                _link = null;
            }) { IsBackground = true, Name = "Link" }.Start();
        }

        private void Handle(LinkMessage message, DateTime now)
        {
            switch (message.Type)
            {
                case LinkMessage.Programs:
                    bool isFirst = _runners.Count == 0;
                    ReplaceList(message.List ?? new List<ProgramEntry>(), now);
                    _startAll |= message.StartAll;
                    // An earlier helper is gone, and what it opened still needs watching.
                    if (isFirst && !message.StartAll) foreach (ProgramRunner runner in _runners.Where(r => !r.Entry.IsOff)) runner.Adopt(now);
                    _closer?.Update(message.List ?? new List<ProgramEntry>());
                    // Only in the second desktop. On the person's own one these apps are theirs.
                    if (message.StartAll) CloseStartupApps(message, now);
                    break;
                case LinkMessage.StartOne:
                    _runners.FirstOrDefault(r => r.Entry.Id == message.Id)?.StartAt(now);
                    break;
                case LinkMessage.CloseOne:
                    _runners.FirstOrDefault(r => r.Entry.Id == message.Id)?.Close(now);
                    break;
                case LinkMessage.CloseStartup:
                    CloseStartupApps(message, now);
                    break;
                case LinkMessage.EditOne:
                    ProgramRunner paused = _runners.FirstOrDefault(r => r.Entry.Id == message.Id);
                    if (paused == null || !paused.Pause()) break;
                    ProgramEntry edit = paused.Entry;
                    _macro.Open(edit.Watch.Length > 0 ? StartupApp.ProcessNameOf(edit.Watch) : Revolution.ProcessName(edit.Target), Revolution.PauseKey);
                    break;
                case LinkMessage.EditDone:
                    ProgramRunner resumed = _runners.FirstOrDefault(r => r.Entry.Id == message.Id);
                    if (resumed == null) break;
                    resumed.Resume();
                    ProgramEntry done = resumed.Entry;
                    _macro.Close(done.StartKey.Length > 0 ? done.StartKey : Revolution.DefaultStartKey);
                    break;
                case LinkMessage.End:
                    End(now);
                    break;
            }
        }

        private void CloseStartupApps(LinkMessage message, DateTime now)
        {
            _closer = null;
            if (!message.BlockStartup || _preview || ChildSession.Current != _child) return;
            _closer = new StartupCloser(new Settings
            {
                Programs = message.List ?? new List<ProgramEntry>(), BlockStartup = true,
                StartupExceptions = message.StartupExceptions ?? new List<string>(), StartupExtras = message.StartupExtras ?? new List<string>()
            }, now);
        }

        private void ReplaceList(List<ProgramEntry> entries, DateTime now)
        {
            List<ProgramRunner> old = _runners;
            _runners = entries.Select(entry =>
            {
                ProgramRunner runner = old.FirstOrDefault(r => r.Entry.Id == entry.Id);
                if (runner == null) return new ProgramRunner(entry, _starter);
                runner.Entry = entry;
                return runner;
            }).ToList();
            foreach (ProgramRunner removed in old.Except(_runners))
            {
                removed.Close(now);
                _removed.Add(removed);
            }
        }

        private void StartAll(DateTime now)
        {
            _startAll = false;
            DateTime when = now;
            foreach (ProgramRunner runner in _runners.Where(r => !r.Entry.IsOff))
            {
                // In a second desktop that stayed open, starting these again would make two.
                if (runner.Status.State == ProgramState.Opened || runner.Adopt(now)) continue;
                when = when.AddSeconds(runner.Entry.DelaySeconds);
                runner.StartAt(when);
            }
        }

        private void End(DateTime now)
        {
            _startAll = false;
            foreach (ProgramRunner runner in _runners) runner.Close(now);
            _endBy = now + LongestClose;
        }

        private void Report(DateTime now)
        {
            LinkEnd link = _link;
            if (link == null) return;
            string report = Json.Write(new LinkMessage { Type = LinkMessage.StatusReport, Status = _runners.Select(r => r.Status).ToList() });
            if (report == _lastReport && now - _lastReportAt < TimeSpan.FromSeconds(5)) return;
            _lastReport = report;
            _lastReportAt = now;
            link.SendLine(report);
        }

        private void SignOut()
        {
            // The one mistake that must never happen: signing out the person's own desktop.
            if (_preview || _child <= 0 || ChildSession.Current != _child)
            {
                Log.Write("Helper finished without signing out");
                return;
            }
            Log.Write("Signing out the second desktop");
            Native.ExitWindowsEx(Native.EWX_LOGOFF | Native.EWX_FORCEIFHUNG, 0);
        }
    }
}
