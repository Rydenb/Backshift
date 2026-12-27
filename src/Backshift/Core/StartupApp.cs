using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;

namespace Backshift.Core
{
    /// <summary>
    /// An app that Windows opens at every sign-in, so it would open in the second desktop too.
    /// Paths are compared as text, because the tests also run where backslashes mean nothing.
    /// </summary>
    internal sealed class StartupApp
    {
        /// <summary>
        /// Opened by a hidden task that only an administrator can see, and no use without a real screen.
        /// X-Rite's shows an error about the missing laptop display.
        /// </summary>
        public static readonly string[] KnownExtras = { "XRiteColorAssistant" };

        public string Name = "";

        /// <summary>For one that's only known by its process name. Empty otherwise.</summary>
        public string Process = "";

        /// <summary>The file it starts. Empty for an app from the Microsoft Store.</summary>
        public string Path = "";

        /// <summary>For an app from the Store: its package, such as SpotifyAB.SpotifyMusic_zpdnekdrzrea0.</summary>
        public string Package = "";

        /// <summary>The program in a command such as "C:\Discord\Update.exe" --processStart Discord.exe. Empty if there's none.</summary>
        public static string FileIn(string command)
        {
            Match match = Regex.Match(command ?? "", "^\\s*(?:\"(?<file>[^\"]+)\"|(?<file>.+?\\.exe)(?=\\s|,|$)|(?<file>\\S+))", RegexOptions.IgnoreCase);
            return match.Groups["file"].Value.Trim();
        }

        /// <summary>
        /// Whether a running program belongs to this app. Many start through a small updater,
        /// so everything in the updater's own folder counts, unless that folder is shared with others.
        /// </summary>
        public bool Owns(string process, IEnumerable<string> sharedFolders)
        {
            if (string.IsNullOrEmpty(process)) return false;
            if (Process.Length > 0) return string.Equals(ProcessNameOf(process), Process, StringComparison.OrdinalIgnoreCase);
            if (Package.Length > 0)
            {
                int cut = Package.LastIndexOf('_');
                return cut > 0 && Regex.IsMatch(process, @"\\WindowsApps\\" + Regex.Escape(Package.Substring(0, cut)) + @"_[^\\]*_" +
                    Regex.Escape(Package.Substring(cut + 1)) + @"\\", RegexOptions.IgnoreCase);
            }
            if (Path.Length == 0 || RunsScripts(Path)) return false;
            if (string.Equals(process, Path, StringComparison.OrdinalIgnoreCase)) return true;
            // One directly on the drive, such as C:\Tools, may hold anything.
            return FolderOf(Path).Count(c => c == '\\') >= 2 && IsBeside(process, Path, sharedFolders);
        }

        /// <summary>In the same folder or deeper, when that folder belongs to a single app.</summary>
        private static bool IsBeside(string process, string file, IEnumerable<string> sharedFolders)
        {
            string folder = FolderOf(file);
            bool isShared = folder.Count(c => c == '\\') < 1 || sharedFolders.Any(f => string.Equals(f.TrimEnd('\\'), folder, StringComparison.OrdinalIgnoreCase));
            return !isShared && IsIn(process, folder);
        }

        /// <summary>
        /// Whether a running program may be what the person came for: something on the list, a helper from its folder,
        /// the game, or a script. Those stay open even when Windows also opens them at sign-in.
        /// </summary>
        public static bool MustStay(string process, IReadOnlyCollection<ProgramEntry> programs, IReadOnlyCollection<string> sharedFolders)
        {
            string name = ProcessNameOf(process);
            if (name.IndexOf("Roblox", StringComparison.OrdinalIgnoreCase) >= 0 || RunsScripts(process)) return true;
            return programs.Any(p =>
            {
                if (string.Equals(ProcessNameOf(p.Watch.Trim()), name, StringComparison.OrdinalIgnoreCase)) return true;
                if (p.IsLink) return OpensBrowser(p) && IsBrowser(process);
                string file = FileOf(p);
                return string.Equals(file, process, StringComparison.OrdinalIgnoreCase) || IsBeside(process, file, sharedFolders);
            });
        }

        private static string FileOf(ProgramEntry program) => Environment.ExpandEnvironmentVariables(program.Target.Trim().Trim('"'));

        private static bool OpensBrowser(ProgramEntry program) => program.Target.TrimStart().StartsWith("http", StringComparison.OrdinalIgnoreCase);

        private static bool IsBrowser(string file) =>
            Regex.IsMatch(file, @"(^|\\)(chrome|msedge|firefox|opera|brave|vivaldi|librewolf|zen|arc)\.exe$", RegexOptions.IgnoreCase);

        // A macro may run through the same one, so a running copy doesn't tell whose it is.
        public static bool RunsScripts(string file) =>
            Regex.IsMatch(file, @"(^|\\)(AutoHotkey[^\\]*|pythonw?|py|pyw|javaw?|node)\.exe$", RegexOptions.IgnoreCase);

        /// <summary>Whether this is one of the programs on the list, which has to open.</summary>
        public bool IsNeeded(IEnumerable<ProgramEntry> programs) =>
            Path.Length > 0 && programs.Any(p => p.IsLink ? OpensBrowser(p) && IsBrowser(Path) : string.Equals(FileOf(p), Path, StringComparison.OrdinalIgnoreCase));

        public static bool IsIn(string file, string folder) =>
            folder.Length > 0 && file.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

        public static string ProcessNameOf(string file) => Regex.Replace(file.Substring(file.LastIndexOf('\\') + 1), @"\.exe$", "", RegexOptions.IgnoreCase);

        /// <summary>
        /// What's open in the second desktop and is neither on the list nor a startup app that's already known.
        /// Macros open Roblox and helpers of their own, so those are left out as well.
        /// </summary>
        public static List<string> Others(IEnumerable<string> open, IEnumerable<ProgramEntry> programs, IEnumerable<StartupApp> known)
        {
            var not = new HashSet<string>(programs.SelectMany(p => new[] { p.Watch, p.IsLink ? "" : ProcessNameOf(p.Target.Trim().Trim('"')) })
                .Concat(known.Select(a => ProcessNameOf(a.Path))), StringComparer.OrdinalIgnoreCase);
            return open.Where(n => !not.Contains(n) && n.IndexOf("Roblox", StringComparison.OrdinalIgnoreCase) < 0 && !RunsScripts("\\" + n + ".exe")).ToList();
        }

        public static string FolderOf(string file) => file.Substring(0, Math.Max(0, file.LastIndexOf('\\')));
    }

    /// <summary>One switch in the registry that was turned off for a moment, and what it was before.</summary>
    [DataContract]
    internal sealed class HeldSwitch
    {
        [DataMember(Name = "key")] public string Key;
        [DataMember(Name = "name")] public string Name;

        /// <summary>The value as text. Null when there wasn't one, which Windows reads as "on".</summary>
        [DataMember(Name = "before")] public string Before;
        [DataMember(Name = "during")] public string During;
        [DataMember(Name = "isNumber")] public bool IsNumber;
    }
}
