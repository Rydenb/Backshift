using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Backshift.Core;

namespace Backshift.Windows
{
    /// <summary>
    /// Runs in the second desktop and asks startup apps that opened anyway to close. It asks the way Windows
    /// does before an update, so they save and quit as usual. It never ends one by force, because then
    /// they'd say they crashed the next time they open. One that refuses stays open.
    /// </summary>
    internal sealed class StartupCloser
    {
        // Windows spreads startup apps over the first minute or so. Later ones were probably opened by hand.
        private static readonly TimeSpan Longest = TimeSpan.FromMinutes(3);
        private static readonly TimeSpan TimeToOpen = TimeSpan.FromSeconds(4);
        private const int MostTries = 3;

        private readonly List<StartupApp> _apps;
        private readonly HashSet<string> _needed;
        private readonly HashSet<string> _neededFiles;
        private readonly DateTime _end;
        private readonly Dictionary<int, int> _tries = new Dictionary<int, int>();
        private DateTime _next;
        private int _busy;

        public StartupCloser(Settings settings, DateTime now)
        {
            _apps = StartupApps.Unwanted(settings);
            _needed = new HashSet<string>(settings.Programs.Select(p => p.Watch).Concat(new[] { RobloxLink.PlayerProcess }).Where(n => n.Length > 0), StringComparer.OrdinalIgnoreCase);
            _neededFiles = new HashSet<string>(settings.Programs.Where(p => !p.IsLink).Select(p => Environment.ExpandEnvironmentVariables(p.Target))
                .Concat(new[] { System.Windows.Forms.Application.ExecutablePath }), StringComparer.OrdinalIgnoreCase);
            _end = now + Longest;
            _next = now;
        }

        public void Tick(DateTime now)
        {
            if (now >= _end || now < _next || _apps.Count == 0 || Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
            _next = now.AddSeconds(5);
            // An app may take half a minute to answer, and the macro shouldn't wait for that.
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    CloseAll();
                }
                catch (Exception e)
                {
                    Log.Write("Couldn't close startup apps: " + e.Message);
                }
                finally
                {
                    Interlocked.Exchange(ref _busy, 0);
                }
            });
        }

        private void CloseAll()
        {
            var open = new List<KeyValuePair<StartupApp, Native.RM_UNIQUE_PROCESS>>();
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    try
                    {
                        if (process.SessionId != ChildSession.Current || _needed.Contains(process.ProcessName)) continue;
                        if (DateTime.Now - process.StartTime < TimeToOpen) continue;
                        string path = process.MainModule.FileName;
                        if (_neededFiles.Contains(path)) continue;
                        StartupApp app = _apps.FirstOrDefault(a => a.Owns(path, StartupApps.SharedFolders));
                        if (app == null) continue;
                        _tries.TryGetValue(process.Id, out int tries);
                        if (tries >= MostTries) continue;
                        _tries[process.Id] = tries + 1;
                        open.Add(new KeyValuePair<StartupApp, Native.RM_UNIQUE_PROCESS>(app, Identify(process)));
                    }
                    catch (Exception e) when (e is Win32Exception || e is InvalidOperationException)
                    {
                        // Belongs to Windows or an administrator, or has just closed.
                    }
                }
            }
            // Takes an error message off the screen at once. Many apps only hide when their window closes,
            // and the request after this makes them quit.
            CloseWindows(new HashSet<int>(open.Select(o => o.Value.dwProcessId)));
            // Each on its own, because a single refusal counts for everything that was asked together, and a
            // stubborn one can take half a minute.
            Task.WaitAll(open.GroupBy(o => o.Key, o => o.Value).Select(app => Task.Run(() =>
            {
                int error = AskToClose(app.ToArray());
                Log.Write(app.Key.Name + (error == 0 ? " was closed in here, because it opens with Windows" : " stays open. Windows answered " + error));
            })).ToArray());
        }

        private static void CloseWindows(HashSet<int> processes)
        {
            if (processes.Count == 0) return;
            Native.EnumWindows((window, _) =>
            {
                Native.GetWindowThreadProcessId(window, out int process);
                if (processes.Contains(process) && Native.IsWindowVisible(window)) Native.PostMessage(window, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
        }

        private static Native.RM_UNIQUE_PROCESS Identify(Process process)
        {
            long started = process.StartTime.ToFileTimeUtc();
            return new Native.RM_UNIQUE_PROCESS
            {
                dwProcessId = process.Id,
                ProcessStartTime = new FILETIME { dwLowDateTime = (int)(started & 0xFFFFFFFF), dwHighDateTime = (int)(started >> 32) }
            };
        }

        /// <summary>Returns 0 when they closed, or a Windows error code.</summary>
        private static int AskToClose(Native.RM_UNIQUE_PROCESS[] processes)
        {
            int error = Native.RmStartSession(out uint session, 0, new StringBuilder(Native.CCH_RM_SESSION_KEY + 1));
            if (error != 0) return error;
            try
            {
                error = Native.RmRegisterResources(session, 0, null, (uint)processes.Length, processes, 0, null);
                return error != 0 ? error : Native.RmShutdown(session, 0, IntPtr.Zero);
            }
            finally
            {
                Native.RmEndSession(session);
            }
        }
    }
}
