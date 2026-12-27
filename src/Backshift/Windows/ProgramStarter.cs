using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Backshift.Core;

namespace Backshift.Windows
{
    /// <summary>Starts programs the way a double-click would, and keeps track of what they start.</summary>
    internal sealed class ProgramStarter : IProgramStarter
    {
        public IStartedProgram Start(ProgramEntry entry)
        {
            string target = Environment.ExpandEnvironmentVariables(entry.Target);
            bool isLink = target.Contains("://");
            if (!isLink && !File.Exists(target)) throw new FileNotFoundException("File not found");

            var info = new ProcessStartInfo(target, entry.Arguments) { UseShellExecute = true };
            if (!isLink) info.WorkingDirectory = Path.GetDirectoryName(target);

            Process process;
            try
            {
                process = Process.Start(info);
            }
            catch (Win32Exception ex)
            {
                Log.Write("Couldn't start " + target + ": " + ex.NativeErrorCode + " " + ex.Message);
                throw new InvalidOperationException(Explain(ex));
            }

            Log.Write("Started " + target);
            string watch = StartupApp.ProcessNameOf(entry.Watch.Trim());
            if (watch.Length > 0) return new WatchedByName(watch);
            if (process == null) return new CannotFollow();
            return new WatchedByJob(process);
        }

        public IStartedProgram Find(ProgramEntry entry)
        {
            string name = StartupApp.ProcessNameOf(entry.Watch.Trim()), file = null;
            if (name.Length == 0)
            {
                // Without a name to look for, only a program's own file says for sure which one it is.
                file = Environment.ExpandEnvironmentVariables(entry.Target);
                if (entry.IsLink || !file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || StartupApp.RunsScripts(file)) return null;
                name = StartupApp.ProcessNameOf(file);
            }
            bool isOpen = false;
            foreach (Process process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    try
                    {
                        isOpen |= process.SessionId == ChildSession.Current &&
                            (file == null || string.Equals(process.MainModule.FileName, file, StringComparison.OrdinalIgnoreCase));
                    }
                    catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
                    {
                        // Belongs to an administrator, or has just closed.
                    }
                }
            }
            if (isOpen) Log.Write(name + " is open already");
            return isOpen ? new WatchedByName(name) : null;
        }

        public void PressKey(string key)
        {
            if (key == "")
            {
                // Letting go of Alt does nothing by itself, but it counts as input from this program.
                Send(Native.VK_MENU, Native.KEYEVENTF_KEYUP);
                return;
            }
            ushort code = StartKey.CodeOf(key);
            if (code == 0) return;
            uint flags = StartKey.IsExtended(code) ? Native.KEYEVENTF_EXTENDEDKEY : 0;
            bool done = Send(code, flags);
            // Held for a moment, because some macros only look at the keyboard now and then.
            Thread.Sleep(80);
            done &= Send(code, flags | Native.KEYEVENTF_KEYUP);
            Log.Write("Pressed " + key + (done ? "" : ", but Windows refused it: error " + Marshal.GetLastWin32Error()));
        }

        private static bool Send(ushort code, uint flags)
        {
            var input = new Native.INPUT { type = Native.INPUT_KEYBOARD };
            input.Data.Key = new Native.KEYBDINPUT { wVk = code, wScan = (ushort)Native.MapVirtualKey(code, 0), dwFlags = flags };
            return Native.SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Native.INPUT))) == 1;
        }

        private static string Explain(Win32Exception ex)
        {
            switch (ex.NativeErrorCode)
            {
                case 1155: return "Nothing opens this file type";
                case 740:
                case 1223: return "Needs administrator rights";
                default: return ex.Message;
            }
        }

        private static bool ShowsWindow(Process process)
        {
            try
            {
                return process.MainWindowHandle != IntPtr.Zero;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static void AskToClose(Process process)
        {
            try
            {
                process.CloseMainWindow();
            }
            catch (InvalidOperationException)
            {
                // It closed in the meantime.
            }
        }

        private sealed class CannotFollow : IStartedProgram
        {
            public bool CanFollow => false;
            public bool IsRunning => false;
            public bool HasWindow => false;
            public void AskToClose() { }
            public void ForceClose() { }
        }

        /// <summary>For links and launchers: looks for a process by name, in this desktop only.</summary>
        private sealed class WatchedByName : IStartedProgram
        {
            private readonly string _name;

            public WatchedByName(string name) => _name = name;

            public bool CanFollow => true;
            public bool IsRunning => WithEach(p => { }) > 0;

            public bool HasWindow
            {
                get
                {
                    bool found = false;
                    WithEach(p => found |= ShowsWindow(p));
                    return found;
                }
            }

            public void AskToClose() => WithEach(ProgramStarter.AskToClose);

            public void ForceClose() => WithEach(p =>
            {
                try
                {
                    p.Kill();
                }
                catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
                {
                    Log.Write("Couldn't end " + _name + ": " + ex.Message);
                }
            });

            private int WithEach(Action<Process> act)
            {
                int count = 0;
                foreach (Process process in Process.GetProcessesByName(_name))
                {
                    using (process)
                    {
                        if (process.SessionId != ChildSession.Current) continue;
                        count++;
                        act(process);
                    }
                }
                return count;
            }
        }

        /// <summary>
        /// Follows the process and everything it starts, by putting them in a Windows job object.
        /// That's what makes a START.bat that opens the real macro and then closes count as running.
        /// </summary>
        private sealed class WatchedByJob : IStartedProgram
        {
            private const int MostIds = 256;
            private readonly Process _process;
            private readonly IntPtr _job;

            public WatchedByJob(Process process)
            {
                _process = process;
                _job = Native.CreateJobObject(IntPtr.Zero, null);
                if (_job != IntPtr.Zero && !Native.AssignProcessToJobObject(_job, process.Handle))
                {
                    // Happens when it has already ended or runs as administrator. Follow only the process then.
                    Log.Write("Can't follow what " + process.Id + " starts: error " + Marshal.GetLastWin32Error());
                    Native.CloseHandle(_job);
                    _job = IntPtr.Zero;
                }
            }

            public bool CanFollow => true;
            public bool HasWindow
            {
                get
                {
                    foreach (int id in RunningIds())
                    {
                        try
                        {
                            using (Process process = Process.GetProcessById(id))
                                if (ShowsWindow(process)) return true;
                        }
                        catch (ArgumentException)
                        {
                            // It closed in the meantime.
                        }
                    }
                    return false;
                }
            }

            public bool IsRunning => _job == IntPtr.Zero ? !_process.HasExited : CountRunning() > 0;

            public void AskToClose()
            {
                foreach (int id in RunningIds())
                {
                    try
                    {
                        using (Process process = Process.GetProcessById(id)) ProgramStarter.AskToClose(process);
                    }
                    catch (ArgumentException)
                    {
                        // It closed in the meantime.
                    }
                }
            }

            public void ForceClose()
            {
                if (_job != IntPtr.Zero)
                {
                    Native.TerminateJobObject(_job, 1);
                    return;
                }
                try
                {
                    _process.Kill();
                }
                catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
                {
                    Log.Write("Couldn't end process " + _process.Id + ": " + ex.Message);
                }
            }

            private uint CountRunning()
            {
                int size = Marshal.SizeOf(typeof(Native.JOBOBJECT_BASIC_ACCOUNTING_INFORMATION));
                IntPtr memory = Marshal.AllocHGlobal(size);
                try
                {
                    if (!Native.QueryInformationJobObject(_job, Native.JobObjectBasicAccountingInformation, memory, size, IntPtr.Zero)) return 0;
                    return ((Native.JOBOBJECT_BASIC_ACCOUNTING_INFORMATION)Marshal.PtrToStructure(
                        memory, typeof(Native.JOBOBJECT_BASIC_ACCOUNTING_INFORMATION))).ActiveProcesses;
                }
                finally
                {
                    Marshal.FreeHGlobal(memory);
                }
            }

            private IEnumerable<int> RunningIds()
            {
                if (_job == IntPtr.Zero) return new[] { _process.Id };

                // Two 32-bit counts, then one pointer-sized ID per process.
                int size = 8 + MostIds * IntPtr.Size;
                IntPtr memory = Marshal.AllocHGlobal(size);
                try
                {
                    if (!Native.QueryInformationJobObject(_job, Native.JobObjectBasicProcessIdList, memory, size, IntPtr.Zero)) return new int[0];
                    int count = Math.Min(MostIds, Marshal.ReadInt32(memory, 4));
                    return Enumerable.Range(0, count).Select(i => Marshal.ReadIntPtr(memory, 8 + i * IntPtr.Size).ToInt32()).ToArray();
                }
                finally
                {
                    Marshal.FreeHGlobal(memory);
                }
            }
        }
    }
}
