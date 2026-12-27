using System.Text.RegularExpressions;

namespace Backshift.Core
{
    /// <summary>
    /// Turns what people have at hand (a game page, a private server link, a place ID)
    /// into a link that opens the Roblox app directly.
    /// Format: https://create.roblox.com/docs/production/promotion/deeplinks
    /// </summary>
    internal static class RobloxLink
    {
        public const string PlayerProcess = "RobloxPlayerBeta";
        public const string BeeSwarmPlace = "1537690962";

        private static readonly Regex GamePage = new Regex(
            @"^(?:https?://)?(?:www\.|web\.)?roblox\.com/(?:[a-z]{2}(?:-[a-z]{2})?/)?games/(?<place>\d+)",
            RegexOptions.IgnoreCase);

        private static readonly Regex ServerCode = new Regex(
            @"[?&]privateServerLinkCode=(?<code>[A-Za-z0-9_-]+)", RegexOptions.IgnoreCase);

        // What Roblox's own Share button gives for a private server. It names no place, only a code.
        private static readonly Regex SharePage = new Regex(
            @"^(?:https?://)?(?:www\.|web\.)?roblox\.com/(?:[a-z]{2}(?:-[a-z]{2})?/)?share(?:-links)?/?\?", RegexOptions.IgnoreCase);

        private static readonly Regex ShareCode = new Regex(@"[?&]code=(?<code>[A-Za-z0-9_-]+)", RegexOptions.IgnoreCase);

        public static string ForPlace(string place, string serverCode = null) =>
            "roblox://placeId=" + place + (serverCode == null ? "" : "&linkCode=" + serverCode);

        /// <summary>Returns null when the text isn't about a Roblox game.</summary>
        public static string From(string text)
        {
            text = (text ?? "").Trim();
            if (Regex.IsMatch(text, @"^\d{4,20}$")) return ForPlace(text);
            if (Regex.IsMatch(text, "^roblox:", RegexOptions.IgnoreCase)) return text;

            if (SharePage.IsMatch(text) && Regex.IsMatch(text, @"[?&]type=Server(?![A-Za-z])", RegexOptions.IgnoreCase))
            {
                Match share = ShareCode.Match(text);
                return share.Success ? "roblox://navigation/share_links?code=" + share.Groups["code"].Value + "&type=Server" : null;
            }

            Match page = GamePage.Match(text);
            if (!page.Success) return null;
            Match code = ServerCode.Match(text);
            return ForPlace(page.Groups["place"].Value, code.Success ? code.Groups["code"].Value : null);
        }

        public static bool IsBeeSwarm(string link) =>
            link != null && Regex.IsMatch(link, "placeId=" + BeeSwarmPlace + @"(?!\d)", RegexOptions.IgnoreCase);
    }
}
