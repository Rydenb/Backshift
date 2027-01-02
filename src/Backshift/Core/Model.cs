using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Backshift.Core
{
    /// <summary>One program that opens in the second desktop.</summary>
    [DataContract]
    internal sealed class ProgramEntry
    {
        [DataMember(Name = "id")] public string Id = NewId();
        [DataMember(Name = "name")] public string Name = "";

        /// <summary>A file path, or a link such as roblox://placeId=123.</summary>
        [DataMember(Name = "target")] public string Target = "";

        [DataMember(Name = "arguments")] public string Arguments = "";

        /// <summary>
        /// Process to look for when the target only launches something else.
        /// Empty means "follow whatever the target starts".
        /// </summary>
        [DataMember(Name = "watch")] public string Watch = "";

        [DataMember(Name = "keepOpen")] public bool KeepOpen;

        /// <summary>Seconds to wait after the program before it in the list.</summary>
        [DataMember(Name = "delay")] public int DelaySeconds;

        /// <summary>Stays on the list, but Start skips it.</summary>
        [DataMember(Name = "off")] public bool IsOff;

        /// <summary>A key to press once the program is up, from <see cref="Core.StartKey"/>. Empty for none.</summary>
        [DataMember(Name = "startKey")] public string StartKey = "";
        [DataMember(Name = "startKeyDelay")] public int StartKeyDelaySeconds = 10;

        /// <summary>Close it and open it again when a program before it had to be reopened.</summary>
        [DataMember(Name = "restartAlong")] public bool RestartAlong;

        public bool IsLink => Target.Contains("://");

        private static string NewId() => Guid.NewGuid().ToString("N");

        [OnDeserializing]
        private void SetDefaults(StreamingContext context) => StartKeyDelaySeconds = 10;

        // The serializer skips the initializers above, so a missing field arrives as null.
        [OnDeserialized]
        private void FillGaps(StreamingContext context)
        {
            Id = string.IsNullOrEmpty(Id) ? NewId() : Id;
            Name = Name ?? "";
            Target = Target ?? "";
            Arguments = Arguments ?? "";
            Watch = StartupApp.ProcessNameOf((Watch ?? "").Trim());
            DelaySeconds = Math.Max(0, DelaySeconds);
            StartKey = Core.StartKey.CodeOf(StartKey) == 0 ? "" : StartKey;
            StartKeyDelaySeconds = Math.Max(0, StartKeyDelaySeconds);
        }
    }

    internal enum ProgramState
    {
        /// <summary>Not started, or closed on request.</summary>
        Off,
        /// <summary>Will start at a set time.</summary>
        Waiting,
        /// <summary>Started, but its process hasn't shown up yet.</summary>
        Starting,
        Running,
        /// <summary>Handed to Windows, and there is no process to follow.</summary>
        Opened,
        /// <summary>Closed by itself.</summary>
        Closed,
        Failed
    }

    [DataContract]
    internal sealed class ProgramStatus
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "state")] public ProgramState State;

        /// <summary>Unix time of the last change, or of the coming start while waiting.</summary>
        [DataMember(Name = "at")] public long At;

        [DataMember(Name = "reopened")] public int Reopened;
        [DataMember(Name = "note", EmitDefaultValue = false)] public string Note;
    }

    /// <summary>What the PC does after Backshift stopped by itself.</summary>
    internal enum AfterStop { Nothing, Sleep, ShutDown }

    [DataContract]
    internal sealed partial class Settings
    {
        [DataMember(Name = "width")] public int Width;
        [DataMember(Name = "height")] public int Height;
        [DataMember(Name = "sound")] public bool Sound;
        [DataMember(Name = "keepAwake")] public bool KeepAwake;

        /// <summary>Set by the app itself when its usual way into the second desktop failed.</summary>
        [DataMember(Name = "useRunOnce")] public bool UseRunOnce;

        /// <summary>Show a Windows notification when something stops by itself.</summary>
        [DataMember(Name = "alerts")] public bool Alerts;

        /// <summary>Keep apps that open with Windows out of the second desktop.</summary>
        [DataMember(Name = "blockStartup")] public bool BlockStartup;

        /// <summary>Names of the ones that may open in there anyway.</summary>
        [DataMember(Name = "startupExceptions")] public List<string> StartupExceptions;

        /// <summary>Process names of others that open in there by themselves and should be closed.</summary>
        [DataMember(Name = "startupExtras")] public List<string> StartupExtras;

        /// <summary>Ask GitHub for a newer version now and then.</summary>
        [DataMember(Name = "updates")] public bool Updates;

        /// <summary>Said no to the Start menu, so the app doesn't ask again.</summary>
        [DataMember(Name = "staysLoose")] public bool StaysLoose;

        /// <summary>0 keeps it running.</summary>
        [DataMember(Name = "stopAfter")] public int StopAfterMinutes;
        [DataMember(Name = "afterStop")] public AfterStop AfterStop;
        [DataMember(Name = "schedule")] public Schedule Schedule;
        [DataMember(Name = "look")] public string Look;

        [DataMember(Name = "programs")] public List<ProgramEntry> Programs;

        /// <summary>Empty until the person makes a second setup.</summary>
        [DataMember(Name = "presets")] public List<Preset> Presets;
        [DataMember(Name = "preset")] public string CurrentPreset;

        public Settings()
        {
            SetDefaults(default(StreamingContext));
            Programs = new List<ProgramEntry>
            {
                new ProgramEntry
                {
                    Name = "Bee Swarm Simulator",
                    Target = RobloxLink.ForPlace(RobloxLink.BeeSwarmPlace),
                    Watch = RobloxLink.PlayerProcess,
                    KeepOpen = true
                }
            };
        }

        [OnDeserializing]
        private void SetDefaults(StreamingContext context)
        {
            // Most macros are written for a 1080p screen at 100% scaling.
            Width = 1920;
            Height = 1080;
            KeepAwake = true;
            Alerts = true;
            Updates = true;
            BlockStartup = true;
            StartupExceptions = new List<string>();
            StartupExtras = StartupApp.KnownExtras.ToList();
            Schedule = new Schedule();
            Look = "";
            Presets = new List<Preset>();
            CurrentPreset = "";
        }

        [OnDeserialized]
        private void FillGaps(StreamingContext context)
        {
            Schedule = Schedule ?? new Schedule();
            Look = Look ?? "";
            StartupExceptions = StartupExceptions ?? new List<string>();
            StartupExtras = StartupExtras ?? StartupApp.KnownExtras.ToList();
            StartupExceptions.RemoveAll(string.IsNullOrWhiteSpace);
            StartupExtras.RemoveAll(string.IsNullOrWhiteSpace);
            // An unknown one would shut the PC down.
            if (!Enum.IsDefined(typeof(AfterStop), AfterStop)) AfterStop = AfterStop.Nothing;
            Presets = Presets ?? new List<Preset>();
            Presets.RemoveAll(p => p == null || string.IsNullOrEmpty(p.Name));
            Tidy();
            FindCurrentPreset();
        }

        private void Tidy()
        {
            StopAfterMinutes = Math.Max(0, StopAfterMinutes);
            if (Width < 800 || Width > 7680 || Height < 600 || Height > 4320)
            {
                Width = 1920;
                Height = 1080;
            }
            Programs = Programs ?? new List<ProgramEntry>();
            Programs.RemoveAll(p => p == null || p.Target.Length == 0);
        }
    }
}
