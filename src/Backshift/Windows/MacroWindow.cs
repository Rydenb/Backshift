using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Backshift.Core;

namespace Backshift.Windows
{
    /// <summary>
    /// Runs in the second desktop. Pauses the macro and puts its own window in front and large, so its settings
    /// can be changed there, and undoes both afterwards.
    /// </summary>
    internal sealed class MacroWindow
    {
        private readonly IProgramStarter _keys;
        private IntPtr _window;
        private Native.WINDOWPLACEMENT _before;

        public MacroWindow(IProgramStarter keys) => _keys = keys;

        public void Open(string processName, string pauseKey)
        {
            // First, or the macro would keep moving the mouse and taking the front for its game.
            _keys.PressKey(pauseKey);
            IntPtr window = Find(processName);
            if (window == IntPtr.Zero)
            {
                Log.Write(processName + " has no window to show");
                return;
            }
            if (window != _window)
            {
                _window = window;
                _before = new Native.WINDOWPLACEMENT { length = Marshal.SizeOf(typeof(Native.WINDOWPLACEMENT)) };
                Native.GetWindowPlacement(window, ref _before);
            }
            bool canGrow = (Native.GetWindowLong(window, Native.GWL_STYLE) & Native.WS_MAXIMIZEBOX) != 0;
            Native.ShowWindow(window, canGrow ? Native.SW_MAXIMIZE : Native.SW_RESTORE);
            // Windows only lets the program that got the last key press choose what's in front.
            _keys.PressKey("");
            bool inFront = Native.SetForegroundWindow(window);
            Log.Write("Showing the settings of " + processName + (inFront ? "" : ", but Windows kept it in the back"));
        }

        public void Close(string startKey)
        {
            if (_window != IntPtr.Zero) Native.SetWindowPlacement(_window, ref _before);
            _window = IntPtr.Zero;
            _keys.PressKey(startKey);
        }

        private static IntPtr Find(string processName)
        {
            IntPtr found = IntPtr.Zero;
            foreach (Process process in Process.GetProcessesByName(processName))
            {
                using (process)
                {
                    try
                    {
                        if (found == IntPtr.Zero && process.SessionId == ChildSession.Current) found = process.MainWindowHandle;
                    }
                    catch (InvalidOperationException)
                    {
                        // Just closed.
                    }
                }
            }
            return found;
        }
    }
}
