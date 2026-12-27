using System;

namespace Backshift.Core
{
    /// <summary>Puts times and states into words.</summary>
    internal static class Say
    {
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static long ToUnix(DateTime utc) => (long)(utc - Epoch).TotalSeconds;
        public static DateTime FromUnix(long seconds) => Epoch.AddSeconds(seconds);

        public static string Duration(TimeSpan time)
        {
            if (time < TimeSpan.Zero) time = TimeSpan.Zero;
            if (time.TotalMinutes < 1) return time.Seconds + " s";
            if (time.TotalHours < 1) return time.Minutes + " min";
            if (time.TotalDays < 1) return time.Hours + " h " + time.Minutes + " min";
            return (int)time.TotalDays + " d " + time.Hours + " h";
        }

        /// <summary>1:07:42, for the small corner window.</summary>
        public static string Counter(TimeSpan time)
        {
            if (time < TimeSpan.Zero) time = TimeSpan.Zero;
            return (int)time.TotalHours + ":" + time.Minutes.ToString("00") + ":" + time.Seconds.ToString("00");
        }

        public static string Status(ProgramStatus status, DateTime utcNow)
        {
            if (status == null) return "Not started";
            DateTime at = FromUnix(status.At);
            string clock = at.ToLocalTime().ToShortTimeString();
            switch (status.State)
            {
                case ProgramState.Waiting:
                    if (at <= utcNow) return "Starting";
                    string wait = Duration(at - utcNow);
                    return status.Reopened > 0 ? "Closed, reopens in " + wait : "Starts in " + wait;
                case ProgramState.Starting: return "Starting";
                case ProgramState.Running: return "Running since " + clock;
                case ProgramState.Opened: return "Opened at " + clock;
                case ProgramState.Closed: return status.Note ?? "Closed at " + clock;
                case ProgramState.Failed: return status.Note ?? "Couldn't start";
                default: return "Not started";
            }
        }

        /// <summary>"tomorrow at 11:00 PM"</summary>
        public static string Moment(DateTime local, DateTime now)
        {
            int days = (local.Date - now.Date).Days;
            return (days == 0 ? "today" : days == 1 ? "tomorrow" : local.DayOfWeek.ToString()) + " at " + local.ToShortTimeString();
        }

        public static string Reopened(int times) =>
            times == 0 ? "" : times == 1 ? "Reopened once" : "Reopened " + times + " times";
    }
}
