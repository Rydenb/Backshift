using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Backshift.Core
{
    /// <summary>A named setup: which programs open, and the desktop they get.</summary>
    [DataContract]
    internal sealed class Preset
    {
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "width")] public int Width;
        [DataMember(Name = "height")] public int Height;
        [DataMember(Name = "sound")] public bool Sound;
        [DataMember(Name = "stopAfter")] public int StopAfterMinutes;
        [DataMember(Name = "programs")] public List<ProgramEntry> Programs;
    }

    internal sealed partial class Settings
    {
        public const string FirstPresetName = "Everyday";

        public bool HasPreset(string name) => Find(name) != null;

        /// <summary>Copies the current setup under a new name and switches to the copy.</summary>
        public void AddPreset(string name)
        {
            if (Presets.Count == 0)
            {
                CurrentPreset = string.Equals(name, FirstPresetName, StringComparison.OrdinalIgnoreCase) ? "Before" : FirstPresetName;
                Presets.Add(new Preset { Name = CurrentPreset });
            }
            StorePreset();
            var copy = new Preset
            {
                Name = name,
                Width = Width,
                Height = Height,
                Sound = Sound,
                StopAfterMinutes = StopAfterMinutes,
                Programs = Json.Read<List<ProgramEntry>>(Json.Write(Programs))
            };
            foreach (ProgramEntry entry in copy.Programs) entry.Id = Guid.NewGuid().ToString("N");
            Presets.Add(copy);
            Load(copy);
        }

        /// <summary>Returns false when there's no such preset.</summary>
        public bool SwitchTo(string name)
        {
            Preset preset = Find(name);
            if (preset == null) return false;
            StorePreset();
            Load(preset);
            return true;
        }

        public void RenamePreset(string name)
        {
            Preset preset = Find(CurrentPreset);
            if (preset == null) return;
            if (Schedule.Preset == preset.Name) Schedule.Preset = name;
            preset.Name = CurrentPreset = name;
        }

        /// <summary>Removes the current preset and switches to another one. The last one stays.</summary>
        public void RemovePreset()
        {
            Preset preset = Find(CurrentPreset);
            if (preset == null || Presets.Count < 2) return;
            Presets.Remove(preset);
            if (Schedule.Preset == preset.Name) Schedule.Preset = "";
            Load(Presets[0]);
        }

        /// <summary>The settings themselves are the current preset. This writes them back to its place in the list.</summary>
        public void StorePreset()
        {
            Preset preset = Find(CurrentPreset);
            if (preset == null) return;
            preset.Width = Width;
            preset.Height = Height;
            preset.Sound = Sound;
            preset.StopAfterMinutes = StopAfterMinutes;
            preset.Programs = Programs;
        }

        /// <summary>When the current preset isn't on the list, the setup in use joins it instead of replacing another one.</summary>
        private void FindCurrentPreset()
        {
            if (Presets.Count == 0) CurrentPreset = "";
            if (Presets.Count == 0 || HasPreset(CurrentPreset)) return;
            if (Programs.Count == 0)
            {
                Load(Presets[0]);
                return;
            }
            string name = string.IsNullOrEmpty(CurrentPreset) ? FirstPresetName : CurrentPreset;
            for (int i = 2; HasPreset(name); i++) name = FirstPresetName + " " + i;
            Presets.Add(new Preset { Name = CurrentPreset = name });
            StorePreset();
        }

        private Preset Find(string name) =>
            Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        private void Load(Preset preset)
        {
            CurrentPreset = preset.Name;
            Width = preset.Width;
            Height = preset.Height;
            Sound = preset.Sound;
            StopAfterMinutes = preset.StopAfterMinutes;
            Programs = preset.Programs;
            Tidy();
        }
    }
}
