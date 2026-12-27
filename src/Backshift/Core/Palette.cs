using System.Linq;

namespace Backshift.Core
{
    /// <summary>The colors of one look, as RGB numbers. The tests check that all text on them is readable.</summary>
    internal sealed class Palette
    {
        public string Name;
        /// <summary>Surfaces, from the back to the front.</summary>
        public int Stage, Side, Raised, Hover, Line;
        public int Text, Soft, Good, Bad;
        public int Accent, AccentHover, OnAccent = 0xFFFFFF;

        /// <summary>
        /// In a fixed order, so one palette can be swapped for another color by color.
        /// Without OnAccent, which is only used while drawing.
        /// </summary>
        public int[] Colors => new[] { Stage, Side, Raised, Hover, Line, Text, Soft, Good, Bad, Accent, AccentHover };

        public bool IsDark => ((Side >> 8) & 0xFF) < 0x80;

        public static Palette Named(string name) => All.FirstOrDefault(p => p.Name == name) ?? All[0];

        public static readonly Palette[] All =
        {
            new Palette
            {
                Name = "Graphite",
                Stage = 0x141416, Side = 0x1C1C1F, Raised = 0x28282C, Hover = 0x34343A, Line = 0x3D3D44,
                Text = 0xF4F4F6, Soft = 0xA9A9B4, Good = 0x5FD08A, Bad = 0xFF8F85, Accent = 0x5B5FE0, AccentHover = 0x6A4FD8
            },
            new Palette
            {
                Name = "Daylight",
                Stage = 0xF1F1F4, Side = 0xFFFFFF, Raised = 0xF6F6F9, Hover = 0xE8E8EE, Line = 0xD2D2DB,
                Text = 0x1B1B20, Soft = 0x5C5C69, Good = 0x11703A, Bad = 0xB3261E, Accent = 0x4F52D3, AccentHover = 0x4144B8
            },
            new Palette
            {
                Name = "Night shift",
                Stage = 0x000000, Side = 0x0C0C0E, Raised = 0x19191C, Hover = 0x26262B, Line = 0x313137,
                Text = 0xF2F2F4, Soft = 0xA0A0AB, Good = 0x5CCB86, Bad = 0xFF8A80, Accent = 0x2F6FDB, AccentHover = 0x2861C2
            },
            new Palette
            {
                Name = "Harbor",
                Stage = 0x0B1B28, Side = 0x102636, Raised = 0x1A3548, Hover = 0x25455B, Line = 0x31546C,
                Text = 0xEEF6FB, Soft = 0xA6C1D2, Good = 0x62D3A0, Bad = 0xFF9C8C, Accent = 0x12789F, AccentHover = 0x0F698B
            },
            new Palette
            {
                Name = "Orchard",
                Stage = 0x111A12, Side = 0x18241A, Raised = 0x243426, Hover = 0x304433, Line = 0x3D5441,
                Text = 0xF1F6EE, Soft = 0xADBFAC, Good = 0x7FD67F, Bad = 0xFF9A8B, Accent = 0x2F7F45, AccentHover = 0x286E3B
            },
            new Palette
            {
                Name = "Honey",
                Stage = 0x1B1408, Side = 0x261C0C, Raised = 0x372A14, Hover = 0x47371D, Line = 0x594626,
                Text = 0xFFF6E3, Soft = 0xD0BA91, Good = 0x9BD27A, Bad = 0xFF9D85, Accent = 0xF2B134, AccentHover = 0xFFC24D, OnAccent = 0x2A1D05
            },
            new Palette
            {
                Name = "Plum",
                Stage = 0x180F1D, Side = 0x23172A, Raised = 0x33233C, Hover = 0x43304E, Line = 0x543E60,
                Text = 0xF8F1FA, Soft = 0xC2ADCA, Good = 0x74D39B, Bad = 0xFF96A0, Accent = 0x9A45C0, AccentHover = 0x873AAA
            },
            new Palette
            {
                Name = "Brick",
                Stage = 0x1D110E, Side = 0x291915, Raised = 0x3B2620, Hover = 0x4C332B, Line = 0x5F4238,
                Text = 0xFDF3EF, Soft = 0xCFB3A9, Good = 0x84D08E, Bad = 0xFF9E93, Accent = 0xC2452D, AccentHover = 0xAB3B26
            }
        };
    }
}
