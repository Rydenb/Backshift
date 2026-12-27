using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Backshift.Core
{
    /// <summary>JSON with what Windows already has, so the app stays a single file.</summary>
    internal static class Json
    {
        public static string Write<T>(T value, bool indented = false)
        {
            using (var memory = new MemoryStream())
            {
                using (var writer = JsonReaderWriterFactory.CreateJsonWriter(memory, new UTF8Encoding(false), false, indented))
                {
                    new DataContractJsonSerializer(typeof(T)).WriteObject(writer, value);
                }
                return Encoding.UTF8.GetString(memory.ToArray());
            }
        }

        /// <summary>Returns null when the text isn't valid.</summary>
        public static T Read<T>(string text) where T : class
        {
            try
            {
                using (var memory = new MemoryStream(Encoding.UTF8.GetBytes(text)))
                {
                    return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(memory);
                }
            }
            catch (Exception ex) when (ex is SerializationException || ex is FormatException || ex is InvalidCastException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// What the app and its helper in the second desktop tell each other, one JSON object per line.
    /// </summary>
    [DataContract]
    internal sealed class LinkMessage
    {
        // From the app
        public const string Welcome = "welcome";
        public const string Programs = "programs";
        public const string StartOne = "start";
        public const string CloseOne = "close";
        public const string End = "end";
        public const string EditOne = "edit";
        public const string EditDone = "editDone";
        public const string CloseStartup = "closeStartup";
        // From the helper
        public const string Hello = "hello";
        public const string StatusReport = "status";
        // From a second copy of the app that was opened by hand
        public const string ShowWindow = "show";

        [DataMember(Name = "type")] public string Type;
        [DataMember(Name = "session", EmitDefaultValue = false)] public int Session;
        /// <summary>The second desktop's session. 0 when there's none.</summary>
        [DataMember(Name = "child", EmitDefaultValue = false)] public int Child;
        [DataMember(Name = "preview", EmitDefaultValue = false)] public bool Preview;
        [DataMember(Name = "startAll", EmitDefaultValue = false)] public bool StartAll;
        [DataMember(Name = "blockStartup", EmitDefaultValue = false)] public bool BlockStartup;
        [DataMember(Name = "startupExceptions", EmitDefaultValue = false)] public List<string> StartupExceptions;
        [DataMember(Name = "startupExtras", EmitDefaultValue = false)] public List<string> StartupExtras;
        [DataMember(Name = "id", EmitDefaultValue = false)] public string Id;
        [DataMember(Name = "programs", EmitDefaultValue = false)] public List<ProgramEntry> List;
        [DataMember(Name = "status", EmitDefaultValue = false)] public List<ProgramStatus> Status;
    }
}
