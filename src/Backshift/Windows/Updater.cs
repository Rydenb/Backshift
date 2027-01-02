using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;
using Backshift.Core;

namespace Backshift.Windows
{
    /// <summary>Looks for a newer version on GitHub and puts it in the place of this one.</summary>
    internal static class Updater
    {
        /// <summary>Followed by the process the new version has to wait for.</summary>
        public const string UpdatedArgument = "--updated";
        private const int MostBytes = 50 * 1024 * 1024;

        private static string App => Application.ExecutablePath;
        // Windows doesn't let a running program be deleted, but it can be renamed.
        private static string Old => App + ".old";

        public static Version Current { get; } = ThreeParts(Assembly.GetExecutingAssembly().GetName().Version);

        private static Version ThreeParts(Version version) => new Version(version.Major, version.Minor, version.Build);

        /// <summary>Returns null when this is the newest version. Throws a WebException or an IOException when GitHub can't be read.</summary>
        public static AppUpdate Find() => AppUpdate.Newest(System.Text.Encoding.UTF8.GetString(Get(AppUpdate.Feed)), Current);

        /// <summary>Replaces the app's file. The running copy goes on until it's closed. Returns what went wrong, or null.</summary>
        public static string Install(AppUpdate update)
        {
            string fresh = App + ".new";
            try
            {
                byte[] file;
                try
                {
                    file = Get(update.Url);
                }
                catch (Exception e) when (e is WebException || e is IOException)
                {
                    Log.Write("Couldn't download the update: " + e.Message);
                    return "The download didn't work. Check your internet connection and try again.";
                }
                using (var sha = SHA256.Create())
                {
                    if (BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant() != update.Sha256)
                        return "The download was damaged, so nothing was changed. Try again.";
                }
                File.WriteAllBytes(fresh, file);
                File.Delete(Old);
                File.Move(App, Old);
                try
                {
                    File.Move(fresh, App);
                }
                catch
                {
                    File.Move(Old, App);
                    throw;
                }
                Log.Write("Updated from " + Current + " to " + update.Version);
                return null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Log.Write("Couldn't put the update in place: " + e.Message);
                return "Backshift couldn't replace its own file. Move it to a folder of your own, such as Documents, and try again.\n\n" + e.Message;
            }
        }

        /// <summary>Opens the new version, which waits for this one to close. Returns false when Windows won't start it.</summary>
        public static bool OpenNew(bool preview, string app = null)
        {
            try
            {
                using (Process me = Process.GetCurrentProcess())
                    Process.Start(new ProcessStartInfo(app ?? App, UpdatedArgument + " " + me.Id + (preview ? " --preview" : "")) { UseShellExecute = false })?.Dispose();
                return true;
            }
            catch (Win32Exception e)
            {
                Log.Write("Couldn't open the new version: " + e.Message);
                return false;
            }
        }

        /// <summary>Waits for the version that was replaced, if that's how this one was started, and removes what's left of it.</summary>
        public static void Finish(string[] args)
        {
            int at = Array.IndexOf(args, UpdatedArgument);
            if (at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out int id))
            {
                try
                {
                    using (Process before = Process.GetProcessById(id)) before.WaitForExit(20000);
                }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is Win32Exception)
                {
                    // Closed already.
                }
            }
            try
            {
                File.Delete(Old);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Still in use. The next start tries again.
            }
        }

        private static byte[] Get(string url)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            // GitHub refuses requests without a name.
            request.UserAgent = "Backshift";
            request.Timeout = request.ReadWriteTimeout = 20000;
            using (WebResponse response = request.GetResponse())
            using (Stream from = response.GetResponseStream())
            using (var to = new MemoryStream())
            {
                var part = new byte[81920];
                for (int read; (read = from.Read(part, 0, part.Length)) > 0;)
                {
                    to.Write(part, 0, read);
                    if (to.Length > MostBytes) throw new IOException("The answer is too large.");
                }
                return to.ToArray();
            }
        }
    }
}
