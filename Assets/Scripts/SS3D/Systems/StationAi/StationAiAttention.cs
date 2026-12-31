using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Decides which heard lines wake the AI: one that says "AI" or its name, or one that carries on a conversation with
    /// it. The rest wait in the log. Lines that come together are answered together, and one person can't keep it busy.
    /// </summary>
    public sealed class StationAiAttention
    {
        /// <summary>Seconds after its reply in which the same person on the same channel still has its attention.</summary>
        public const double ConversationSeconds = 20;
        /// <summary>Seconds it waits after the first line that wakes it, for others to join.</summary>
        public const double GatherSeconds = 1;
        public const int AnswersPerPersonPerMinute = 6;
        public const int CallsPerMinute = 20;
        /// <summary>Times a minute the station's alarms alone may wake it; the rest wait together.</summary>
        public const int AlarmsPerMinute = 6;

        private const double Minute = 60;

        private readonly Regex _names;
        private readonly Dictionary<(string Account, string Channel), double> _conversations = new();
        private readonly Dictionary<string, Queue<double>> _wokenBy = new();
        private readonly Queue<double> _calls = new();
        private readonly List<StationAiCaller> _waiting = new();
        private readonly Queue<double> _alarms = new();
        private double _since;
        private bool _hasAlarm;

        public StationAiAttention(string name)
        {
            _names = new Regex($@"(?<!\w)(?:AI|A\.I\.?|{Regex.Escape(name)})(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        public bool IsAddressed(string text) => _names.IsMatch(text);

        /// <summary>Whether this line wakes it.</summary>
        public bool Hear(StationAiCaller caller, string text, double now)
        {
            bool carriesOn = _conversations.TryGetValue((caller.Account, caller.Channel), out double answered)
                && now - answered <= ConversationSeconds;
            if (!carriesOn && !IsAddressed(text)) return false;

            if (!_wokenBy.TryGetValue(caller.Account, out Queue<double> times)) _wokenBy[caller.Account] = times = new Queue<double>();
            Forget(times, now);
            // Someone already waiting for this answer doesn't use up another.
            bool waiting = _waiting.Exists(other => other.Account == caller.Account);
            if (!waiting && times.Count >= AnswersPerPersonPerMinute) return false;
            if (!waiting) times.Enqueue(now);
            if (_waiting.Count == 0 && !_hasAlarm) _since = now;
            if (!_waiting.Exists(other => other.Account == caller.Account && other.Channel == caller.Channel)) _waiting.Add(caller);
            return true;
        }

        /// <summary>The station's equipment reported a danger: it wakes though nobody spoke to it.</summary>
        public void Alarm(double now)
        {
            if (_waiting.Count == 0 && !_hasAlarm) _since = now;
            _hasAlarm = true;
        }

        /// <summary>Everyone it should answer now, or null. The list is empty when only an alarm woke it.</summary>
        public List<StationAiCaller> TakeReady(double now, out bool hasAlarm)
        {
            hasAlarm = false;
            if ((_waiting.Count == 0 && !_hasAlarm) || now - _since < GatherSeconds) return null;
            Forget(_alarms, now);
            if (_waiting.Count == 0 && _alarms.Count >= AlarmsPerMinute) return null;
            Forget(_calls, now);
            if (_calls.Count >= CallsPerMinute) return null;
            _calls.Enqueue(now);
            hasAlarm = _hasAlarm;
            if (_hasAlarm) _alarms.Enqueue(now);
            _hasAlarm = false;
            List<StationAiCaller> ready = new(_waiting);
            _waiting.Clear();
            return ready;
        }

        /// <summary>It answered <paramref name="callers"/> on <paramref name="channel"/>, so they can go on without its name.</summary>
        public void Answered(List<StationAiCaller> callers, string channel, double now)
        {
            foreach (StationAiCaller caller in callers)
                if (caller.Channel == channel) _conversations[(caller.Account, channel)] = now;
        }

        /// <summary>Forgets who and what is waiting: it can't answer.</summary>
        public void Drop()
        {
            _waiting.Clear();
            _hasAlarm = false;
        }

        internal static void Forget(Queue<double> times, double now)
        {
            while (times.Count > 0 && now - times.Peek() >= Minute) times.Dequeue();
        }
    }

    /// <summary>Someone who woke the AI. The account tells people apart on the server and never goes to the model.</summary>
    public readonly struct StationAiCaller
    {
        public StationAiCaller(string account, string name, string channel)
        {
            Account = account;
            Name = name;
            Channel = channel;
        }

        public string Account { get; }
        public string Name { get; }
        public string Channel { get; }
    }
}
