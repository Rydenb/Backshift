using System.Linq;

namespace Backshift.Core
{
    /// <summary>
    /// The colors of one look, as RGB numbers. Cards have to stay light in all of them, because
    /// Windows draws black checkbox text on the small windows. The tests check that and the contrast.
    /// </summary>
    internal sealed class Palette
    {
        public string Name;
        public int Case, CaseDark, CaseLight, Floor, Light, Steel;
        public int Card, CardLine, Ink, InkSoft, Red, RedOnCase, Ribbon, RibbonDark;

        /// <summary>In a fixed order, so one palette can be swapped for another color by color.</summary>
        public int[] Colors => new[] { Case, CaseDark, CaseLight, Floor, Light, Steel, Card, CardLine, Ink, InkSoft, Red, RedOnCase, Ribbon, RibbonDark };

        public static Palette Named(string name) => All.FirstOrDefault(p => p.Name == name) ?? All[0];

        public static readonly Palette[] All =
        {
            new Palette
            {
                Name = "Time clock",
                Case = 0x2F3F3D, CaseDark = 0x243230, CaseLight = 0x4A5F5B, Floor = 0x172020, Light = 0xF3F7F5, Steel = 0xC2CFCA,
                Card = 0xE3EBE6, CardLine = 0xB7C6BF, Ink = 0x2A2E78, InkSoft = 0x535889, Red = 0xAE2219, RedOnCase = 0xFFB5A9,
                Ribbon = 0x5560D9, RibbonDark = 0x434DBE
            },
            new Palette
            {
                Name = "Night shift",
                Case = 0x1B1D22, CaseDark = 0x131519, CaseLight = 0x3A3E48, Floor = 0x0B0C0F, Light = 0xF1F3F7, Steel = 0xB4BAC6,
                Card = 0xDDE1E8, CardLine = 0xB0B7C4, Ink = 0x1F2A44, InkSoft = 0x4A5470, Red = 0xA61E22, RedOnCase = 0xFFAAA6,
                Ribbon = 0x3568C9, RibbonDark = 0x2855AB
            },
            new Palette
            {
                Name = "Harbor",
                Case = 0x173A52, CaseDark = 0x102C40, CaseLight = 0x34607D, Floor = 0x0A1E2D, Light = 0xF0F8FC, Steel = 0xB5D0DF,
                Card = 0xE2EDF2, CardLine = 0xAFC6D1, Ink = 0x0F3F5C, InkSoft = 0x3E6076, Red = 0xA8281C, RedOnCase = 0xFFB9A3,
                Ribbon = 0xB9481F, RibbonDark = 0x9A3A17
            },
            new Palette
            {
                Name = "Orchard",
                Case = 0x2C4428, CaseDark = 0x21351E, CaseLight = 0x4C6A46, Floor = 0x152312, Light = 0xF6F9EE, Steel = 0xC6D4B9,
                Card = 0xEEF0DF, CardLine = 0xC6CBAE, Ink = 0x2B4A1F, InkSoft = 0x53653F, Red = 0xA62A1B, RedOnCase = 0xFFBBA6,
                Ribbon = 0xB03A48, RibbonDark = 0x932D3A
            },
            new Palette
            {
                Name = "Honey",
                Case = 0x4A3216, CaseDark = 0x38250F, CaseLight = 0x6F4F29, Floor = 0x241708, Light = 0xFFF7E6, Steel = 0xE3CDA6,
                Card = 0xFBEFD2, CardLine = 0xDCC698, Ink = 0x5A3508, InkSoft = 0x76562B, Red = 0xA3261A, RedOnCase = 0xFFBCA8,
                Ribbon = 0xA85C00, RibbonDark = 0x8C4B00
            },
            new Palette
            {
                Name = "Plum",
                Case = 0x3D2746, CaseDark = 0x2F1D37, CaseLight = 0x614469, Floor = 0x1E1124, Light = 0xFAF3FB, Steel = 0xD6C2DB,
                Card = 0xF0E6F1, CardLine = 0xCDB9D0, Ink = 0x4C1F5C, InkSoft = 0x6D4D78, Red = 0xAB1F35, RedOnCase = 0xFFB3BC,
                Ribbon = 0x8A3FB0, RibbonDark = 0x733294
            },
            new Palette
            {
                Name = "Brick",
                Case = 0x552A22, CaseDark = 0x422019, CaseLight = 0x7D473C, Floor = 0x2A130E, Light = 0xFFF5F0, Steel = 0xE8C8BC,
                Card = 0xF6E9E2, CardLine = 0xD7BDB1, Ink = 0x1F4A50, InkSoft = 0x45666A, Red = 0xB01F17, RedOnCase = 0xFFC2B0,
                Ribbon = 0x1F7A80, RibbonDark = 0x18646A
            },
            new Palette
            {
                Name = "Daylight",
                Case = 0xDCE3E8, CaseDark = 0xCBD5DC, CaseLight = 0xB3C2CC, Floor = 0xEDF1F4, Light = 0x14212B, Steel = 0x3A4B58,
                Card = 0xFAFBFC, CardLine = 0xC3CED6, Ink = 0x1D3D8F, InkSoft = 0x4B5C8A, Red = 0xB3211B, RedOnCase = 0x9C1B16,
                Ribbon = 0x8DB4F5, RibbonDark = 0x79A4EC
            }
        };
    }
}
