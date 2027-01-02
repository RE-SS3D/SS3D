using System;
using System.Collections.Generic;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// When the AI may speak to the whole station (ai-cyborgs.md §10; owner, 2026-12-31): a danger to all of it, or a
    /// head of staff who asks. The server decides, so nobody can talk it into more.
    /// </summary>
    public sealed class StationAiAnnouncements : IStationSense
    {
        /// <summary>What the model calls it, beside the radio channels.</summary>
        public const string Channel = "Announcement";
        /// <summary>Rooms burning or losing air at once that make it the whole station's business.</summary>
        public const int ManyRooms = 3;
        /// <summary>Seconds between announcements for one reason. A new danger doesn't wait for a Captain's birthday wishes.</summary>
        public const double BetweenSeconds = 180;

        private readonly StationAiAlarms _alarms;
        private readonly Func<float?> _failingSupermatter;
        private readonly Func<string, bool> _isHead;
        private readonly Danger _spreading = new();
        private readonly Danger _supermatter = new();
        private double _lastAsked = double.NegativeInfinity;
        private double _now;

        /// <param name="failingSupermatter">Its integrity in percent while it is failing, else null.</param>
        /// <param name="isHead">Whether a job may have an announcement made.</param>
        public StationAiAnnouncements(StationAiAlarms alarms, Func<float?> failingSupermatter, Func<string, bool> isHead)
        {
            _alarms = alarms;
            _failingSupermatter = failingSupermatter;
            _isHead = isHead;
        }

        /// <summary>No room burns or loses its air, and the supermatter holds.</summary>
        public bool IsCalm => _alarms.Struck.Count == 0 && _failingSupermatter() == null;

        public IEnumerable<string> Standing
        {
            get
            {
                Read();
                if (_supermatter.Text != null) yield return _supermatter.Text;
                yield return _supermatter.IsOpen(_now) || _spreading.IsOpen(_now)
                    ? "Announcement: you may make one now, because the whole station is in danger."
                    : _now - _lastAsked < BetweenSeconds
                        ? "Announcement: not now, you made one a moment ago."
                        : "Announcement: only if the Captain or a head of staff asks you for one.";
            }
        }

        /// <summary>Comes after the alarms it counts.</summary>
        public IEnumerable<StationAiReport> Sense(double now)
        {
            _now = now;
            Read();
            if (_supermatter.IsNews(now)) yield return new StationAiReport("ALARM. " + _supermatter.Text + " The whole station is in danger.", true);
            if (_spreading.IsNews(now)) yield return new StationAiReport("ALARM. " + _spreading.Text + " The whole station is in danger.", true);
        }

        /// <summary>Takes the right to make one now, or says why there is none, in words the model can use.</summary>
        public string Take(IEnumerable<string> jobsAsking, double now)
        {
            _now = now;
            Read();
            bool isOpen = false;
            foreach (Danger danger in new[] { _supermatter, _spreading })
            {
                if (!danger.IsOpen(now)) continue;
                // One announcement covers every danger there is.
                danger.Announced = now;
                isOpen = true;
            }

            if (isOpen) return null;
            bool isAsked = false;
            foreach (string job in jobsAsking) isAsked |= _isHead(job);
            if (!isAsked) return "only a danger to the whole station, or a head of staff who asks you, is reason for an announcement";
            if (now - _lastAsked < BetweenSeconds) return "you made one less than three minutes ago";
            _lastAsked = now;
            return null;
        }

        private void Read()
        {
            _supermatter.Text = _failingSupermatter() is { } integrity ? FormattableString.Invariant($"The supermatter is failing: integrity {integrity:0} %.") : null;
            List<string> rooms = _alarms.Struck;
            _spreading.Text = rooms.Count >= ManyRooms ? $"Fire or lost air in {rooms.Count} rooms at once: {StationAiText.Some(rooms)}." : null;
        }

        private sealed class Danger
        {
            private double _told = double.NegativeInfinity;
            private bool _wasThere;

            /// <summary>Null while there is none.</summary>
            public string Text { get; set; }

            public double Announced { get; set; } = double.NegativeInfinity;

            public bool IsOpen(double now) => Text != null && now - Announced >= BetweenSeconds;

            /// <summary>As it begins; one that comes and goes is not told each time.</summary>
            public bool IsNews(double now)
            {
                bool isNew = Text != null && !_wasThere && now - _told >= BetweenSeconds;
                _wasThere = Text != null;
                if (isNew) _told = now;
                return isNew;
            }
        }
    }
}
