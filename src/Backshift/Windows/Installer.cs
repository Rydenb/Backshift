using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Backshift.Windows
{
    /// <summary>
    /// Gives the app a place of its own, so Windows search finds it. It's for this Windows account only,
    /// which needs no administrator and lets the updater replace the file.
    /// </summary>
    internal static class Installer
    {
        public const string UninstallArgument = "--uninstall";
        private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Backshift";

        private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Backshift");
        public static string App => Path.Combine(Folder, "Backshift.exe");
        private static string Shortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Backshift.lnk");

        /// <summary>This is the installed copy, not one in Downloads.</summary>
        public static bool IsThisOne => string.Equals(Application.ExecutablePath, App, StringComparison.OrdinalIgnoreCase);

        /// <summary>The version that's installed, or null.</summary>
        public static Version Installed => File.Exists(App) && Version.TryParse(FileVersionInfo.GetVersionInfo(App).FileVersion, out Version version) ? version : null;

        /// <summary>Nothing is installed, or an older version than this one.</summary>
        public static bool IsUseful => !IsThisOne && (Installed == null || Installed < Assembly.GetExecutingAssembly().GetName().Version);

        /// <summary>Returns what went wrong, or null.</summary>
        public static string Install(string from)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                // Not File.Copy, which also copies the mark of a download. Windows would warn about the app again.
                string fresh = App + ".new";
                File.WriteAllBytes(fresh, File.ReadAllBytes(from));
                File.Delete(App);
                File.Move(fresh, App);
                MakeShortcut();
                Register();
                Log.Write("Installed in " + Folder);
                return null;
            }
            catch (Exception e) when (IsExpected(e))
            {
                Exception cause = e.InnerException ?? e;
                Log.Write("Couldn't install: " + cause);
                return "Backshift couldn't be added to the Start menu. You can keep using it from here.\n\n" + cause.Message;
            }
        }

        /// <summary>Keeps the version in Windows' list of apps right after an update.</summary>
        public static void Refresh()
        {
            try
            {
                if (IsThisOne) Register();
            }
            catch (Exception e) when (IsExpected(e))
            {
                Log.Write("Couldn't update the list of installed apps: " + e.Message);
            }
        }

        private static void MakeShortcut()
        {
            Type type = Type.GetTypeFromProgID("WScript.Shell", true);
            object link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, Activator.CreateInstance(type), new object[] { Shortcut });
            void Set(string name, string value) => link.GetType().InvokeMember(name, BindingFlags.SetProperty, null, link, new object[] { value });
            Set("TargetPath", App);
            Set("WorkingDirectory", Folder);
            Set("Description", "Runs your macro on its own desktop");
            link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }

        private static void Register()
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", "Backshift");
                key.SetValue("DisplayVersion", Updater.Current.ToString());
                key.SetValue("DisplayIcon", App);
                key.SetValue("Publisher", "Backshift");
                key.SetValue("InstallLocation", Folder);
                key.SetValue("UninstallString", "\"" + App + "\" " + UninstallArgument);
                key.SetValue("EstimatedSize", (int)(new FileInfo(App).Length / 1024), RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        /// <summary>Opened by Windows from its list of installed apps.</summary>
        public static int Uninstall()
        {
            if (MessageBox.Show("Remove Backshift from this PC?\n\nYour settings stay, in case you install it again.", "Backshift",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 1;
            using (LinkEnd open = Link.Connect(300, out _))
            {
                if (open != null)
                {
                    MessageBox.Show("Backshift is still open. Close it first, then uninstall it again.", "Backshift", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 1;
                }
            }
            try
            {
                StartupApps.Release();
                InsideLauncher.ForgetStartRequest();
                Remove();
                return 0;
            }
            catch (Exception e) when (IsExpected(e))
            {
                Log.Write("Couldn't uninstall: " + e);
                MessageBox.Show("Backshift couldn't be removed completely: " + e.Message, "Backshift", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
        }

        private static void Remove()
        {
            // A program can't delete its own file while it runs, so a command does that a moment later.
            // It names each file, and the folder only goes when nothing else is in it.
            string files = "\"" + App + "\" \"" + App + ".old\" \"" + App + ".new\"";
            Process.Start(new ProcessStartInfo("cmd.exe", "/d /c \"ping -n 4 127.0.0.1 >nul & del /q " + files + " & rmdir \"" + Folder + "\"\"")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory
            })?.Dispose();
            File.Delete(Shortcut);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            Log.Write("Uninstalled");
        }

        private static bool IsExpected(Exception e) => e is IOException || e is UnauthorizedAccessException || e is SecurityException ||
            e is COMException || e is TargetInvocationException || e is Win32Exception;
    }
}
