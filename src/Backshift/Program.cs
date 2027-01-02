using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Backshift.App;
using Backshift.Core;
using Backshift.Windows;

namespace Backshift
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Crashed: " + e.ExceptionObject);

            // The same file plays three parts: the window, the helper inside the second desktop,
            // and a short administrator visit that changes one Windows setting.
            if (args.Contains(InsideLauncher.InsideArgument)) return Helper.Run();

            Log.Open("backshift");
            if (args.Contains(ChildSession.AllowArgument)) return ChildSession.SetAllowed(true) ? 0 : 1;
            if (args.Contains(ChildSession.ForbidArgument)) return ChildSession.SetAllowed(false) ? 0 : 1;

            if (args.Contains(Installer.UninstallArgument)) return Installer.Uninstall();

            // Before looking for another copy, because that would be the version this one replaces.
            Updater.Finish(args);
            if (AnotherOneIsRunning(out bool weAreInside)) return weAreInside ? Helper.Run() : 0;
            // Only finds something when the app was cut off while it opened a second desktop.
            StartupApps.Release();
            Installer.Refresh();
            return RunWindow(args.Contains("--preview"));
        }

        /// <summary>
        /// Opened by hand while Backshift already runs: show the existing window, unless we were opened
        /// inside the second desktop. In there, being the helper is the only useful thing to do.
        /// </summary>
        private static bool AnotherOneIsRunning(out bool weAreInside)
        {
            weAreInside = false;
            using (LinkEnd app = Link.Connect(300, out LinkMessage welcome))
            {
                if (app == null) return false;
                weAreInside = welcome.Child == ChildSession.Current;
                if (!weAreInside) app.Send(new LinkMessage { Type = LinkMessage.ShowWindow });
                return true;
            }
        }

        private static int RunWindow(bool preview)
        {
            // Switches that were turned off for the second desktop shouldn't stay that way.
            if (!preview) AppDomain.CurrentDomain.UnhandledException += (s, e) => StartupApps.Release();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                Log.Write("Unexpected: " + e.Exception);
                MessageBox.Show("Something unexpected happened:\n\n" + e.Exception.Message + "\n\nThe details are in " + Log.Folder,
                    "Backshift", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            var file = new SettingsFile();
            // Before the window exists, because its parts take their colors when they're made.
            Theme.Use(Palette.Named(file.Settings.Look));
            Application.Run(new MainForm(file, preview));
            return 0;
        }
    }
}
