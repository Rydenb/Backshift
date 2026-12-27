using System;
using System.Runtime.Serialization;

namespace Backshift.Core
{
    /// <summary>Daily start and stop times, in the PC's own time.</summary>
    [DataContract]
    internal sealed class Schedule
    {
        public const int EveryDay = 0x7F;
        private const int MinutesInDay = 24 * 60;

        [DataMember(Name = "on")] public bool On;

        /// <summary>Minutes after midnight.</summary>
        [DataMember(Name = "start")] public int Start;
        [DataMember(Name = "stop")] public int Stop;

        /// <summary>One bit per day it starts on, with Sunday as the lowest.</summary>
        [DataMember(Name = "days")] public int Days;

        /// <summary>The preset to switch to first. Empty keeps the one that's picked.</summary>
        [DataMember(Name = "preset")] public string Preset;

        public Schedule() => SetDefaults(default(StreamingContext));

        [OnDeserializing]
        private void SetDefaults(StreamingContext context)
        {
            Start = 23 * 60;
            Stop = 7 * 60;
            Days = EveryDay;
            Preset = "";
        }

        [OnDeserialized]
        private void FillGaps(StreamingContext context)
        {
            Preset = Preset ?? "";
            if (Start >= 0 && Start < MinutesInDay && Stop >= 0 && Stop < MinutesInDay) return;
            On = false;
            Start = 23 * 60;
            Stop = 7 * 60;
        }

        public bool StartsOn(DayOfWeek day) => (Days & (1 << (int)day)) != 0;

        /// <summary>When the shift that covers this moment began, or null between shifts.</summary>
        public DateTime? ShiftAt(DateTime now)
        {
            if (!On || Start == Stop) return null;
            // A shift past midnight belongs to the day it began.
            foreach (DateTime day in new[] { now.Date, now.Date.AddDays(-1) })
            {
                DateTime start = day.AddMinutes(Start);
                if (StartsOn(day.DayOfWeek) && now >= start && now < EndOf(start)) return start;
            }
            return null;
        }

        /// <summary>When the shift that began at this moment is over.</summary>
        public DateTime EndOf(DateTime shift) => shift.Date.AddMinutes(Stop > Start ? Stop : Stop + MinutesInDay);

        public DateTime? NextStart(DateTime now)
        {
            if (!On || Start == Stop) return null;
            for (int i = 0; i <= 7; i++)
            {
                DateTime start = now.Date.AddDays(i).AddMinutes(Start);
                if (start > now && StartsOn(start.DayOfWeek)) return start;
            }
            return null;
        }
    }

    internal enum Order { None, Start, Stop }

    /// <summary>
    /// Decides when the schedule starts and stops things. A shift that was stopped on purpose stays
    /// stopped. One that failed is tried again a few times.
    /// </summary>
    internal sealed class ShiftKeeper
    {
        private const int MostTries = 4;
        private static readonly TimeSpan BetweenTries = TimeSpan.FromMinutes(5);
        // Covers the extra hour in autumn and a clock that gets corrected. More than that is a new date.
        private static readonly TimeSpan LongestRepeat = TimeSpan.FromHours(2);

        private DateTime? _shift;
        private DateTime? _end;
        private DateTime _latest;
        private bool _settled;
        private int _tries;
        private DateTime _nextTry;

        public Order Decide(DateTime now, Schedule schedule, bool isOff)
        {
            // The clock went back. These minutes had their turn already.
            if (now < _latest && _latest - now <= LongestRepeat) return Order.None;
            _latest = now;
            if (!schedule.On)
            {
                // Switched off halfway through a shift: leave what's running alone.
                _shift = null;
                return Order.None;
            }
            DateTime? shift = schedule.ShiftAt(now);
            if (shift != _shift)
            {
                // Gone before its end means that somebody changed the hours, which is no reason to stop what's running.
                bool ended = shift == null && now >= _end;
                _shift = shift;
                _settled = false;
                _tries = 0;
                _nextTry = now;
                if (ended) return isOff ? Order.None : Order.Stop;
            }
            _end = shift == null ? (DateTime?)null : schedule.EndOf(shift.Value);
            if (shift == null || !isOff || _settled || _tries >= MostTries || now < _nextTry) return Order.None;
            _tries++;
            _nextTry = now + BetweenTries;
            return Order.Start;
        }

        /// <summary>It was stopped on purpose, so don't start it again before the next shift.</summary>
        public void Settle(DateTime now, Schedule schedule)
        {
            _shift = schedule.ShiftAt(now);
            _end = _shift == null ? (DateTime?)null : schedule.EndOf(_shift.Value);
            _settled = _shift != null;
        }
    }
}
