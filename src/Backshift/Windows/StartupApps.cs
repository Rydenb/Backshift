using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Windows.Forms;
using Backshift.Core;
using Microsoft.Win32;

namespace Backshift.Windows
{
    /// <summary>
    /// Keeps the apps that open with Windows out of the second desktop. Windows reads the same switches there
    /// as Task Manager shows under Startup apps, so they're turned off while it opens and put back right after.
    /// </summary>
    internal static class StartupApps
    {
        private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        private const string Packages = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";
        private const int StoreOff = 1, StoreOn = 2;

        // Written before anything changes. If the PC loses power in between, the next start puts it all back.
        private static string Journal => Path.Combine(Log.Folder, "startup-apps.json");

        private sealed class Found
        {
            public StartupApp App;
            /// <summary>Its switch. Null when only an administrator can change it.</summary>
            public string Key;
            public string Value;
        }

        /// <summary>The apps by name, without what belongs to Windows itself.</summary>
        public static List<StartupApp> List() => Find().Select(f => f.App).GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First()).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        /// <summary>The ones to keep out: not an exception, and not on the list of programs.</summary>
        public static List<StartupApp> Unwanted(Settings settings) => Unwanted(Find(), settings).Select(f => f.App)
            .Concat(settings.BlockStartup ? settings.StartupExtras.Select(n => new StartupApp { Name = n, Process = n }) : new StartupApp[0]).ToList();

        private static IEnumerable<Found> Unwanted(IEnumerable<Found> all, Settings settings) => !settings.BlockStartup ? Enumerable.Empty<Found>()
            : all.Where(f => !settings.StartupExceptions.Contains(f.App.Name, StringComparer.OrdinalIgnoreCase) && !f.App.IsNeeded(settings.Programs));

        /// <summary>Folders that hold more than one app, so being in there says nothing.</summary>
        public static string[] SharedFolders { get; } = new[]
            {
                Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonProgramFiles,
                Environment.SpecialFolder.CommonProgramFilesX86, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.MyDocuments
            }.Select(Environment.GetFolderPath)
            .Concat(new[] { "Downloads", @"AppData\Local\Programs" }.Select(f => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), f)))
            .Where(f => f.Length > 0).ToArray();

        /// <summary>Turns them off. Always followed by <see cref="Release"/>.</summary>
        public static void Hold(Settings settings)
        {
            Release();
            // Some couldn't be put back. A new list would forget what they were.
            if (File.Exists(Journal)) return;
            try
            {
                var held = new List<HeldSwitch>();
                foreach (Found found in Unwanted(Find(), settings).Where(f => f.Key != null))
                {
                    bool isStore = found.App.Package.Length > 0;
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(found.Key))
                    {
                        object now = key?.GetValue(found.Value);
                        if (isStore ? !(now is int) : now != null && !(now is byte[])) continue;
                        var off = new byte[12];
                        off[0] = 3;
                        BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(off, 4);
                        held.Add(new HeldSwitch
                        {
                            Key = found.Key, Name = found.Value, IsNumber = isStore, Before = AsText(now),
                            During = isStore ? AsText(StoreOff) : AsText(off)
                        });
                    }
                }
                if (held.Count == 0) return;
                Directory.CreateDirectory(Log.Folder);
                WriteJournal(held);
                foreach (HeldSwitch one in held) Write(one, one.During);
                Log.Write("Keeping " + held.Count + " startup apps out of the second desktop");
            }
            catch (Exception e) when (IsExpected(e))
            {
                Log.Write("Couldn't keep startup apps out: " + e.Message);
                Release();
            }
        }

        /// <summary>Puts every switch back, except ones that somebody else changed in the meantime.</summary>
        public static void Release()
        {
            try
            {
                if (!File.Exists(Journal)) return;
                List<HeldSwitch> held = Json.Read<List<HeldSwitch>>(File.ReadAllText(Journal));
                if (held == null)
                {
                    File.Delete(Journal + ".unreadable");
                    File.Move(Journal, Journal + ".unreadable");
                    Log.Write("The list of switched off startup apps can't be read. Task Manager can turn them on again, under Startup apps");
                    return;
                }
                bool all = true;
                foreach (HeldSwitch one in held)
                {
                    try
                    {
                        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(one.Key))
                            if (AsText(key?.GetValue(one.Name)) != one.During) continue;
                        Write(one, one.Before);
                    }
                    catch (Exception e) when (IsExpected(e))
                    {
                        all = false;
                        Log.Write("Couldn't put " + one.Name + " back yet: " + e.Message);
                    }
                }
                if (!all) return;
                File.Delete(Journal);
                Log.Write("Startup apps are back to how they were");
            }
            catch (Exception e) when (IsExpected(e))
            {
                Log.Write("Couldn't put the startup apps back yet: " + e.Message);
            }
        }

        /// <summary>On the disk before any switch changes, and never half of it.</summary>
        private static void WriteJournal(List<HeldSwitch> held)
        {
            string draft = Journal + ".new";
            using (FileStream file = File.Create(draft))
            {
                byte[] text = System.Text.Encoding.UTF8.GetBytes(Json.Write(held));
                file.Write(text, 0, text.Length);
                file.Flush(true);
            }
            File.Move(draft, Journal);
        }

        private static List<HeldSwitch> ReadJournal()
        {
            try
            {
                if (File.Exists(Journal)) return Json.Read<List<HeldSwitch>>(File.ReadAllText(Journal)) ?? new List<HeldSwitch>();
            }
            catch (Exception e) when (IsExpected(e))
            {
                Log.Write("Couldn't read which startup apps are switched off: " + e.Message);
            }
            return new List<HeldSwitch>();
        }

        /// <summary>What the switch says apart from being held by this app.</summary>
        private static string Setting(RegistryKey key, string path, string name, List<HeldSwitch> held)
        {
            string now = AsText(key?.GetValue(name));
            HeldSwitch ours = held.FirstOrDefault(h => string.Equals(h.Key, path, StringComparison.OrdinalIgnoreCase) && string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase));
            return ours != null && ours.During == now ? ours.Before : now;
        }

        /// <summary>Turned off by the person, for example in Task Manager. Windows writes an odd number first for that.</summary>
        private static bool IsOff(RegistryKey root, string path, string name, List<HeldSwitch> held)
        {
            using (RegistryKey key = root.OpenSubKey(path))
            {
                if (!(key?.GetValue(name) is byte[])) return false;
                string setting = Setting(key, path, name, root == Registry.CurrentUser ? held : new List<HeldSwitch>());
                return setting != null && (Convert.FromBase64String(setting).FirstOrDefault() & 1) == 1;
            }
        }

        private static void Write(HeldSwitch one, string value)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(one.Key))
            {
                if (value == null) key.DeleteValue(one.Name, false);
                else if (one.IsNumber) key.SetValue(one.Name, int.Parse(value), RegistryValueKind.DWord);
                else key.SetValue(one.Name, Convert.FromBase64String(value), RegistryValueKind.Binary);
            }
        }

        private static string AsText(object value) => value is byte[] bytes ? Convert.ToBase64String(bytes) : value is int number ? number.ToString() : null;

        private static List<Found> Find()
        {
            var found = new List<Found>();
            List<HeldSwitch> held = ReadJournal();
            Try(() => FindIn(found, Registry.CurrentUser, Run, "Run", held));
            // Their switches are for every account on this PC, so those need an administrator.
            Try(() => FindIn(found, Registry.LocalMachine, Run, "Run", held));
            Try(() => FindIn(found, Registry.LocalMachine, Run32, "Run32", held));
            Try(() => FindShortcuts(found, Environment.SpecialFolder.Startup, Registry.CurrentUser, held));
            Try(() => FindShortcuts(found, Environment.SpecialFolder.CommonStartup, Registry.LocalMachine, held));
            Try(() => FindStoreApps(found, held));
            Try(() => FindTasks(found));

            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return found.Where(f => f.App.Package.Length > 0 || f.App.Path.Length > 0 && !StartupApp.IsIn(f.App.Path, windows) &&
                !string.Equals(f.App.Path, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        private static void FindIn(List<Found> found, RegistryKey root, string path, string approved, List<HeldSwitch> held)
        {
            using (RegistryKey key = root.OpenSubKey(path))
            {
                if (key == null) return;
                foreach (string name in key.GetValueNames().Where(n => n.Length > 0))
                {
                    if (IsOff(root, Approved + approved, name, held)) continue;
                    string file = Environment.ExpandEnvironmentVariables(StartupApp.FileIn(key.GetValue(name) as string));
                    found.Add(new Found { App = new StartupApp { Name = name, Path = file }, Key = root == Registry.CurrentUser ? Approved + approved : null, Value = name });
                }
            }
        }

        private static void FindShortcuts(List<Found> found, Environment.SpecialFolder where, RegistryKey root, List<HeldSwitch> held)
        {
            string folder = Environment.GetFolderPath(where);
            if (folder.Length == 0 || !Directory.Exists(folder)) return;
            foreach (string file in Directory.GetFiles(folder).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
            {
                if (IsOff(root, Approved + "StartupFolder", Path.GetFileName(file), held)) continue;
                bool isShortcut = file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
                found.Add(new Found
                {
                    App = new StartupApp { Name = Path.GetFileNameWithoutExtension(file), Path = isShortcut ? TargetOf(file) : file },
                    Key = root == Registry.CurrentUser ? Approved + "StartupFolder" : null, Value = Path.GetFileName(file)
                });
            }
        }

        private static string TargetOf(string shortcut)
        {
            Type type = Type.GetTypeFromProgID("WScript.Shell", true);
            object link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, Activator.CreateInstance(type), new object[] { shortcut });
            return link.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null) as string ?? "";
        }

        private static void FindStoreApps(List<Found> found, List<HeldSwitch> held)
        {
            using (RegistryKey all = Registry.CurrentUser.OpenSubKey(Packages))
            {
                if (all == null) return;
                foreach (string package in all.GetSubKeyNames())
                {
                    using (RegistryKey one = all.OpenSubKey(package))
                    {
                        foreach (string task in one?.GetSubKeyNames() ?? new string[0])
                        {
                            string path = Packages + "\\" + package + "\\" + task;
                            using (RegistryKey key = one.OpenSubKey(task))
                                if (Setting(key, path, "State", held) != AsText(StoreOn)) continue;
                            string name = package.Split('_')[0];
                            name = name.Substring(name.LastIndexOf('.') + 1);
                            found.Add(new Found { App = new StartupApp { Name = name, Package = package }, Key = path, Value = "State" });
                        }
                    }
                }
            }
        }

        /// <summary>Some laptop makers open theirs with a scheduled task instead. Those of administrators stay hidden.</summary>
        private static void FindTasks(List<Found> found)
        {
            const int includeHidden = 1, atLogon = 9, runsFile = 0;
            Type type = Type.GetTypeFromProgID("Schedule.Service", true);
            object service = Activator.CreateInstance(type);
            Call(service, "Connect");
            var folders = new Queue<object>();
            folders.Enqueue(Call(service, "GetFolder", "\\"));
            while (folders.Count > 0)
            {
                object folder = folders.Dequeue();
                foreach (object task in Each(Call(folder, "GetTasks", includeHidden)))
                {
                    if (!(bool)Get(task, "Enabled")) continue;
                    object definition = Get(task, "Definition");
                    if (!Each(Get(definition, "Triggers")).Any(t => (int)Get(t, "Type") == atLogon)) continue;
                    foreach (object action in Each(Get(definition, "Actions")).Where(a => (int)Get(a, "Type") == runsFile))
                    {
                        string file = Environment.ExpandEnvironmentVariables((Get(action, "Path") as string ?? "").Trim().Trim('"'));
                        found.Add(new Found { App = new StartupApp { Name = ((string)Get(task, "Name")).Split('{')[0], Path = file } });
                    }
                }
                foreach (object inner in Each(Call(folder, "GetFolders", 0)))
                    if ((string)Get(inner, "Path") != "\\Microsoft") folders.Enqueue(inner);
            }
        }

        private static object Call(object on, string name, params object[] values) => on.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, on, values);
        private static object Get(object on, string name) => on.GetType().InvokeMember(name, BindingFlags.GetProperty, null, on, null);
        private static List<object> Each(object all) => ((System.Collections.IEnumerable)all).Cast<object>().ToList();

        // One place that can't be read shouldn't hide the others.
        private static void Try(Action look)
        {
            try
            {
                look();
            }
            catch (Exception e) when (IsExpected(e) || e is System.Runtime.InteropServices.COMException || e is TargetInvocationException || e is ArgumentException)
            {
                Log.Write("Couldn't read some startup apps: " + e.Message);
            }
        }

        private static bool IsExpected(Exception e) => e is IOException || e is UnauthorizedAccessException || e is SecurityException || e is FormatException;
    }
}
