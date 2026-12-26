using System;
using System.Collections.Generic;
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

        private static string NewId() => Guid.NewGuid().ToString("N");

        // The serializer skips the initializers above, so a missing field arrives as null.
        [OnDeserialized]
        private void FillGaps(StreamingContext context)
        {
            Id = string.IsNullOrEmpty(Id) ? NewId() : Id;
            Name = Name ?? "";
            Target = Target ?? "";
            Arguments = Arguments ?? "";
            Watch = Watch ?? "";
            DelaySeconds = Math.Max(0, DelaySeconds);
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

    [DataContract]
    internal sealed class Settings
    {
        [DataMember(Name = "width")] public int Width;
        [DataMember(Name = "height")] public int Height;
        [DataMember(Name = "sound")] public bool Sound;
        [DataMember(Name = "keepAwake")] public bool KeepAwake;

        /// <summary>Set by the app itself when its usual way into the second desktop failed.</summary>
        [DataMember(Name = "useRunOnce")] public bool UseRunOnce;

        [DataMember(Name = "programs")] public List<ProgramEntry> Programs;

        public Settings()
        {
            SetDefaults(default(StreamingContext));
            Programs = new List<ProgramEntry>
            {
                new ProgramEntry
                {
                    Name = "Bee Swarm Simulator",
                    Target = RobloxLink.ForPlace(RobloxLink.BeeSwarmPlace),
                    Watch = RobloxLink.PlayerProcess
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
        }

        [OnDeserialized]
        private void FillGaps(StreamingContext context)
        {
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
