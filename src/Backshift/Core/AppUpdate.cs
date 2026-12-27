using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;

namespace Backshift.Core
{
    /// <summary>A newer version of the app, as listed on GitHub.</summary>
    internal sealed class AppUpdate
    {
        public const string Feed = "https://api.github.com/repos/Rydenb/Backshift/releases?per_page=20";
        public const string ReleasesPage = "https://github.com/Rydenb/Backshift/releases";
        private const string Downloads = ReleasesPage + "/download/";
        private const string FileName = "Backshift.exe";

        public Version Version { get; private set; }
        public string Url { get; private set; }

        /// <summary>The checksum GitHub worked out for the file, in lowercase.</summary>
        public string Sha256 { get; private set; }

        /// <summary>
        /// The newest release after the current version, or null. One without the app in it doesn't count,
        /// because GitHub needs a few minutes to build it. Returns null as well when the list can't be read.
        /// </summary>
        public static AppUpdate Newest(string releases, Version current) =>
            (Json.Read<List<Release>>(releases) ?? new List<Release>())
                .Select(From).Where(u => u != null && u.Version > current).OrderByDescending(u => u.Version).FirstOrDefault();

        private static AppUpdate From(Release release)
        {
            if (release == null || release.IsDraft) return null;
            Match tag = Regex.Match(release.Tag ?? "", @"^v(\d{1,5}\.\d{1,5}\.\d{1,5})$");
            Asset file = release.Assets?.FirstOrDefault(a => a?.Name == FileName);
            Match digest = Regex.Match(file?.Digest ?? "", "^sha256:([0-9a-f]{64})$", RegexOptions.IgnoreCase);
            if (!tag.Success || !digest.Success || file.Url?.StartsWith(Downloads, StringComparison.OrdinalIgnoreCase) != true) return null;
            return new AppUpdate { Version = new Version(tag.Groups[1].Value), Url = file.Url, Sha256 = digest.Groups[1].Value.ToLowerInvariant() };
        }

        [DataContract]
        private sealed class Release
        {
            [DataMember(Name = "tag_name")] public string Tag { get; set; }
            [DataMember(Name = "draft")] public bool IsDraft { get; set; }
            [DataMember(Name = "assets")] public List<Asset> Assets { get; set; }
        }

        [DataContract]
        private sealed class Asset
        {
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "digest")] public string Digest { get; set; }
            [DataMember(Name = "browser_download_url")] public string Url { get; set; }
        }
    }
}
