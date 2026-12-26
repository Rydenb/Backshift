using System.Collections.Generic;
using System.Linq;

namespace Backshift.Core
{
    /// <summary>Finds out which programs just stopped without being asked to.</summary>
    internal static class Alerts
    {
        public static string About(IEnumerable<ProgramEntry> entries, IReadOnlyList<ProgramStatus> before, IReadOnlyList<ProgramStatus> after)
        {
            string[] stopped = entries
                .Where(e => IsTrouble(after, e.Id) && !IsTrouble(before, e.Id))
                .Select(e =>
                {
                    string note = after.First(s => s.Id == e.Id).Note;
                    return e.Name + (note == null ? " closed." : ": " + note + ".");
                }).ToArray();
            return stopped.Length == 0 ? null : string.Join("\n", stopped);
        }

        private static bool IsTrouble(IEnumerable<ProgramStatus> statuses, string id) =>
            statuses.Any(s => s.Id == id && (s.State == ProgramState.Closed || s.State == ProgramState.Failed));
    }
}
