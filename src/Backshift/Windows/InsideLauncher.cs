using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Backshift.Windows
{
    /// <summary>
    /// Gets a second copy of this app running inside the second desktop, where it can
    /// start programs. A normal process start always stays in the current desktop.
    /// </summary>
    internal static class InsideLauncher
    {
        public const string InsideArgument = "--inside";

        private const string RunOnceKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
        private const string RunOnceName = "Backshift";

        private static string CommandLine => "\"" + Application.ExecutablePath + "\" " + InsideArgument;

        /// <summary>
        /// The usual way. Windows lets a process name another one as its parent, and then it takes
        /// over the parent's session. Explorer in the second desktop belongs to the same person,
        /// so this needs no administrator rights and leaves nothing behind.
        /// Returns false when Explorer isn't there yet.
        /// </summary>
        public static bool Start(int session)
        {
            int? explorer = FindExplorer(session);
            if (explorer == null) return false;
            int id = StartUnder(explorer.Value);
            Log.Write("Started helper " + id + " in session " + session);
            return true;
        }

        /// <summary>
        /// The other way, used only after the first one failed: ask Windows to run the app once
        /// when the second desktop signs in. Windows removes the entry before running it.
        /// </summary>
        public static void AskWindowsToStartIt()
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunOnceKey))
            {
                key.SetValue(RunOnceName, CommandLine);
            }
        }

        public static void ForgetStartRequest()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunOnceKey, true))
            {
                key?.DeleteValue(RunOnceName, false);
            }
        }

        /// <summary>True once that session is signed in and has its desktop.</summary>
        public static bool IsReady(int session) => FindExplorer(session) != null;

        private static int? FindExplorer(int session)
        {
            int? found = null;
            foreach (Process process in Process.GetProcessesByName("explorer"))
            {
                using (process)
                {
                    if (process.SessionId == session) found = process.Id;
                }
            }
            return found;
        }

        internal static int StartUnder(int parentId)
        {
            IntPtr parent = Native.OpenProcess(Native.PROCESS_CREATE_PROCESS, false, parentId);
            if (parent == IntPtr.Zero) throw new Win32Exception();

            IntPtr list = IntPtr.Zero;
            IntPtr parentValue = Marshal.AllocHGlobal(IntPtr.Size);
            bool listReady = false;
            try
            {
                // The first call only reports how much room the list needs.
                IntPtr size = IntPtr.Zero;
                Native.InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
                list = Marshal.AllocHGlobal(size);
                listReady = Native.InitializeProcThreadAttributeList(list, 1, 0, ref size);
                if (!listReady) throw new Win32Exception();

                // The list keeps a pointer to this value, so it has to outlive CreateProcess.
                Marshal.WriteIntPtr(parentValue, parent);
                if (!Native.UpdateProcThreadAttribute(list, 0, Native.PROC_THREAD_ATTRIBUTE_PARENT_PROCESS,
                        parentValue, (IntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
                    throw new Win32Exception();

                var startup = new Native.STARTUPINFOEX { lpAttributeList = list };
                startup.StartupInfo.cb = Marshal.SizeOf(typeof(Native.STARTUPINFOEX));
                startup.StartupInfo.lpDesktop = @"winsta0\default";

                if (!Native.CreateProcess(null, new StringBuilder(CommandLine), IntPtr.Zero, IntPtr.Zero, false,
                        Native.EXTENDED_STARTUPINFO_PRESENT, IntPtr.Zero, Path.GetDirectoryName(Application.ExecutablePath),
                        ref startup, out Native.PROCESS_INFORMATION started))
                    throw new Win32Exception();

                Native.CloseHandle(started.hThread);
                Native.CloseHandle(started.hProcess);
                return started.dwProcessId;
            }
            finally
            {
                if (listReady) Native.DeleteProcThreadAttributeList(list);
                if (list != IntPtr.Zero) Marshal.FreeHGlobal(list);
                Marshal.FreeHGlobal(parentValue);
                Native.CloseHandle(parent);
            }
        }
    }
}
