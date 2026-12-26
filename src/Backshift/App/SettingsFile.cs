using System;
using System.IO;
using Backshift.Core;
using Backshift.Windows;

namespace Backshift.App
{
    /// <summary>Settings in %AppData%\Backshift\settings.json, readable and editable by hand.</summary>
    internal sealed class SettingsFile
    {
        private readonly string _path;

        public SettingsFile()
        {
            _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Backshift", "settings.json");
            Settings = Load() ?? new Settings();
        }

        public Settings Settings { get; }

        public void Save()
        {
            try
            {
                Settings.StorePreset();
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                // Written next to the old file first, so a crash halfway can't leave half a file.
                string draft = _path + ".new";
                File.WriteAllText(draft, Json.Write(Settings, true));
                if (File.Exists(_path)) File.Replace(draft, _path, null);
                else File.Move(draft, _path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Write("Couldn't save the settings: " + ex.Message);
            }
        }

        private Settings Load()
        {
            try
            {
                if (!File.Exists(_path)) return null;
                Settings settings = Json.Read<Settings>(File.ReadAllText(_path));
                if (settings != null) return settings;
                string kept = _path + ".unreadable";
                File.Copy(_path, kept, true);
                Log.Write("The settings couldn't be read. A copy is in " + kept);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Write("Couldn't load the settings: " + ex.Message);
            }
            return null;
        }
    }
}
