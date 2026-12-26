using System;
using System.IO;

namespace Backshift.Windows
{
    /// <summary>A plain text log. The app and its helper each write their own file.</summary>
    internal static class Log
    {
        private const long MostBytes = 512 * 1024;
        private static readonly object Gate = new object();
        private static string _file;

        public static string Folder { get; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Backshift");

        public static void Open(string name)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string file = Path.Combine(Folder, name + ".log");
                if (File.Exists(file) && new FileInfo(file).Length > MostBytes)
                {
                    string old = Path.Combine(Folder, name + ".old.log");
                    File.Delete(old);
                    File.Move(file, old);
                }
                _file = file;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // The app works without a log.
            }
        }

        public static void Write(string line)
        {
            if (_file == null) return;
            try
            {
                lock (Gate) File.AppendAllText(_file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + line + Environment.NewLine);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Same here.
            }
        }
    }
}
