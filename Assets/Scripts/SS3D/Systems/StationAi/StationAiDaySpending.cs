using System;
using System.Globalization;
using UnityEngine;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Server: what the model cost today (UTC), over every round, in a file that outlasts a restart. The cap of a round
    /// alone stops nobody from starting round after round on the key owner's money.
    /// </summary>
    public sealed class StationAiDaySpending
    {
        /// <summary>A file that can't be read counts as a day that is used up: the next one starts afresh.</summary>
        private const double UsedUp = 1_000_000d;

        private readonly Action<object> _write;
        private readonly Func<DateTime> _now;
        private DateTime _day;
        private double _spent;

        /// <param name="saved">The JSON of what <paramref name="write"/> was last given; null when it never was.</param>
        /// <param name="now">The time, in UTC.</param>
        public StationAiDaySpending(string saved, Action<object> write, Func<DateTime> now)
        {
            _write = write;
            _now = now;
            _day = now().Date;
            if (saved == null) return;
            if (TryRead(saved, out DateTime day, out double spent))
            {
                _day = day;
                _spent = spent;
                return;
            }

            _spent = UsedUp;
            Save();
        }

        /// <summary>US dollars spent today.</summary>
        public double Spent
        {
            get
            {
                // Only forwards: a clock set back gives nothing back.
                DateTime today = _now().Date;
                if (today > _day) (_day, _spent) = (today, 0d);
                return _spent;
            }
        }

        public void Add(double dollars)
        {
            _spent = Spent + dollars;
            Save();
        }

        private static bool TryRead(string saved, out DateTime day, out double spent)
        {
            day = default;
            spent = 0d;
            try
            {
                SavedDay read = JsonUtility.FromJson<SavedDay>(saved);
                if (read == null || !(read.dollars >= 0d)) return false;
                spent = read.dollars;
                return DateTime.TryParseExact(read.day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private void Save() => _write(new SavedDay
        {
            day = _day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), dollars = _spent,
        });

        [Serializable]
        private sealed class SavedDay
        {
            public string day;
            public double dollars;
        }
    }
}
