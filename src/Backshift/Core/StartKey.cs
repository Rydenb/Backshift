using System;
using System.Collections.Generic;
using System.Linq;

namespace Backshift.Core
{
    /// <summary>The keys Backshift can press to start a macro, with Windows' numbers for them.</summary>
    internal static class StartKey
    {
        private static readonly Dictionary<string, ushort> Codes = Enumerable.Range(1, 12)
            .ToDictionary(i => "F" + i, i => (ushort)(0x6F + i), StringComparer.OrdinalIgnoreCase);

        static StartKey()
        {
            Codes["Insert"] = 0x2D;
            Codes["Delete"] = 0x2E;
            Codes["Home"] = 0x24;
            Codes["End"] = 0x23;
            Codes["Page Up"] = 0x21;
            Codes["Page Down"] = 0x22;
        }

        public static IEnumerable<string> Names => Codes.Keys;

        /// <summary>Returns 0 when there's no such key.</summary>
        public static ushort CodeOf(string name) => name != null && Codes.TryGetValue(name, out ushort code) ? code : (ushort)0;

        /// <summary>The keys above the arrows need a flag, or Windows takes them for the number pad.</summary>
        public static bool IsExtended(ushort code) => code >= 0x21 && code <= 0x2E;
    }
}
