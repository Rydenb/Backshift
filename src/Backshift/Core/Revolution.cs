using System;
using System.Collections.Generic;
using System.Linq;

namespace Backshift.Core
{
    /// <summary>
    /// What Revolution Macro needs, from its own documentation: https://revolutionmacro.com/docs/
    /// The big difference from other macros is that it opens Roblox, rejoins and changes servers by itself.
    /// </summary>
    internal static class Revolution
    {
        public const string Name = "Revolution Macro";
        public const string DefaultStartKey = "F1";
        public const string PauseKey = "F2";
        // From the moment its window is up. It loads its settings and AI models first.
        public const int StartKeyDelay = 15;
        private const int LeastWidth = 1366, LeastHeight = 768;

        public static bool IsIt(string target)
        {
            string file = FileName(target).Replace(" ", "").ToLowerInvariant();
            return file.StartsWith("revolution") && file.EndsWith(".exe") && !file.Contains("updater") && !file.Contains("studio");
        }

        /// <summary>The settings that get it going without help. Only for a program that's new to the list.</summary>
        public static void SetUp(ProgramEntry entry)
        {
            entry.StartKey = DefaultStartKey;
            entry.StartKeyDelaySeconds = StartKeyDelay;
            entry.DelaySeconds = 0;
            entry.KeepOpen = true;
            entry.RestartAlong = false;
            entry.Watch = ProcessName(entry.Target);
        }

        /// <summary>It restarts itself for an update, so it's followed by name instead of by what was started.</summary>
        public static string ProcessName(string target)
        {
            string file = FileName(target);
            return file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file.Substring(0, file.Length - 4) : file;
        }

        /// <summary>It saves its settings next to itself, which its documentation says fails in these places.</summary>
        public static bool IsBadPlace(string target)
        {
            string path = target.Replace('/', '\\');
            return new[] { @"\Downloads\", @"\Temp\" }.Any(p => path.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static bool IsUsedIn(Settings settings) => settings.Programs.Any(p => !p.IsOff && IsIt(p.Target));

        /// <summary>What in these settings would get in its way. Empty when it isn't used.</summary>
        public static List<string> Problems(Settings settings)
        {
            var problems = new List<string>();
            if (!IsUsedIn(settings)) return problems;
            string games = string.Join(", ", Games(settings).Select(p => p.Name));
            if (games.Length > 0) problems.Add("Switch off " + games + " here. Revolution opens Roblox itself, and two would get in each other's way.");
            if (IsTooSmall(settings)) problems.Add("Make the second desktop 1920 x 1080. Revolution needs at least 1366 x 768.");
            return problems;
        }

        public static void Fix(Settings settings)
        {
            if (!IsUsedIn(settings)) return;
            foreach (ProgramEntry game in Games(settings)) game.IsOff = true;
            if (!IsTooSmall(settings)) return;
            settings.Width = 1920;
            settings.Height = 1080;
        }

        private static bool IsTooSmall(Settings settings) => settings.Width < LeastWidth || settings.Height < LeastHeight;

        private static IEnumerable<ProgramEntry> Games(Settings settings) =>
            settings.Programs.Where(p => !p.IsOff && p.Target.StartsWith("roblox", StringComparison.OrdinalIgnoreCase) && p.IsLink);

        // Not Path.GetFileName, which only knows backslashes on Windows, where the tests don't always run.
        private static string FileName(string target)
        {
            target = (target ?? "").Trim().Trim('"');
            return target.Substring(target.LastIndexOfAny(new[] { '\\', '/' }) + 1);
        }
    }
}
