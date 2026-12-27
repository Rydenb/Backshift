using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Backshift.Windows
{
    /// <summary>
    /// A child session is Windows' own name for a second desktop that belongs to the
    /// person already signed in. It has its own screen, mouse and keyboard.
    /// https://learn.microsoft.com/windows/win32/termserv/child-sessions
    /// </summary>
    internal static class ChildSession
    {
        public const string AllowArgument = "--allow-second-desktop";
        public const string ForbidArgument = "--forbid-second-desktop";

        /// <summary>The session this process runs in.</summary>
        public static int Current { get; } = Process.GetCurrentProcess().SessionId;

        /// <summary>Windows Home has no Remote Desktop host, which child sessions need.</summary>
        public static bool IsHomeEdition =>
            (ReadVersionValue("EditionID") ?? "").StartsWith("Core", StringComparison.OrdinalIgnoreCase);

        public static string WindowsVersion =>
            ReadVersionValue("EditionID") + " " + ReadVersionValue("DisplayVersion") + " build " + ReadVersionValue("CurrentBuild");

        public static bool IsAllowed => Native.WTSIsChildSessionsEnabled(out bool allowed) && allowed;

        /// <summary>The open second desktop, or null.</summary>
        public static int? Id
        {
            get
            {
                if (!Native.WTSGetChildSessionId(out uint id)) return null;
                // With no second desktop open, Windows answers 0xFFFFFFFF. Other session calls read
                // that number as "the session I'm in", so passing it on to a sign-out would close
                // the person's own desktop. Never let it, or our own session, through.
                if (id == 0 || id == uint.MaxValue || id == (uint)Current) return null;
                return (int)id;
            }
        }

        /// <summary>Whether a program with this name is open on the person's own desktop.</summary>
        public static bool IsOpenHere(string processName)
        {
            bool found = false;
            foreach (Process process in Process.GetProcessesByName(processName))
                using (process) found |= process.SessionId == Current;
            return found;
        }

        /// <summary>Asks it to close like the X in its corner would, and waits a few seconds. True when it's gone.</summary>
        public static bool CloseHere(string processName)
        {
            foreach (Process process in Process.GetProcessesByName(processName))
            {
                using (process)
                {
                    try
                    {
                        if (process.SessionId == Current && process.CloseMainWindow()) process.WaitForExit(5000);
                    }
                    catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
                    {
                        // Closed in the meantime.
                    }
                }
            }
            return !IsOpenHere(processName);
        }

        /// <summary>
        /// The person's own programs in that session, by process name. Leaves out what belongs to Windows,
        /// and what this app isn't allowed to look at.
        /// </summary>
        public static List<string> ProgramsIn(int session)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\";
            var names = new List<string>();
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    try
                    {
                        if (process.SessionId != session) continue;
                        string path = process.MainModule.FileName;
                        bool isWindows = path.StartsWith(windows, StringComparison.OrdinalIgnoreCase) ||
                            path.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            path.IndexOf(@"\Microsoft\Edge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            string.Equals(path, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase);
                        if (!isWindows && !names.Contains(process.ProcessName)) names.Add(process.ProcessName);
                    }
                    catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
                    {
                        // Belongs to Windows or an administrator, or has just closed.
                    }
                }
            }
            return names;
        }

        /// <summary>Signs out the second desktop, ending everything in it.</summary>
        public static bool SignOut()
        {
            int? id = Id;
            if (id == null) return false;
            bool done = Native.WTSLogoffSession(IntPtr.Zero, (uint)id.Value, false);
            Log.Write("Signing out session " + id + (done ? "" : " failed: " + LastError()));
            return done;
        }

        /// <summary>Changes the Windows setting. Only works in an administrator process.</summary>
        public static bool SetAllowed(bool allowed)
        {
            bool done = Native.WTSEnableChildSessions(allowed);
            Log.Write((allowed ? "Allowing" : "Forbidding") + " child sessions " + (done ? "worked" : "failed: " + LastError()));
            return done;
        }

        /// <summary>
        /// Runs this app once more as administrator, only to change that setting.
        /// Returns null when it worked, or the reason when it didn't.
        /// </summary>
        public static string AskAdministrator(bool allow)
        {
            var start = new ProcessStartInfo(Application.ExecutablePath, allow ? AllowArgument : ForbidArgument)
            {
                UseShellExecute = true,
                Verb = "runas"
            };
            try
            {
                using (Process helper = Process.Start(start))
                {
                    helper.WaitForExit();
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                return "The administrator prompt was canceled.";
            }
            catch (Win32Exception ex)
            {
                return ex.Message;
            }
            return IsAllowed == allow ? null : "Windows didn't accept the change. The log has the details.";
        }

        private static string LastError()
        {
            int code = Marshal.GetLastWin32Error();
            return code + " " + new Win32Exception(code).Message;
        }

        private static string ReadVersionValue(string name)
        {
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                return key?.GetValue(name) as string;
            }
        }
    }
}
