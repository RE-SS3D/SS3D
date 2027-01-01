using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// When the AI may start a conversation itself, and with whom (ai-cyborgs.md §10; owner, 2027-01-01): now and then, in a
    /// quiet moment, with someone who has been alone in front of a camera for a while. What it says, if anything, is the
    /// model's to decide.
    /// </summary>
    public sealed class StationAiCompany
    {
        /// <summary>Seconds into the round before the first time: people are finding their feet.</summary>
        public const double FirstAfter = 240;
        public const double BetweenSeconds = 300;
        /// <summary>Seconds since anyone or anything last needed it.</summary>
        public const double QuietSeconds = 60;
        /// <summary>Seconds someone has to be alone in one room, so that it doesn't talk to people passing through.</summary>
        public const double AloneSeconds = 20;
        /// <summary>Seconds before the same person gets another.</summary>
        public const double SamePersonSeconds = 900;
        private const double LookSeconds = 5;

        private readonly IStationAiEyes _eyes;
        private readonly Dictionary<string, (string Room, double Since)> _alone = new();
        private readonly Dictionary<string, double> _spokenTo = new();
        private double _next = FirstAfter;
        private double _lookAt;

        public StationAiCompany(IStationAiEyes eyes)
        {
            _eyes = eyes;
        }

        /// <summary>Someone to start with now, or null. Choosing them uses up its turn, whether it then speaks or not.</summary>
        public StationAiSighting? Choose(double now)
        {
            if (now < _next - AloneSeconds || now < _lookAt) return null;
            _lookAt = now + LookSeconds;
            List<StationAiSighting> alone = Alone().ToList();
            foreach (string gone in _alone.Keys.Where(account => !alone.Exists(person => person.Account == account)).ToList()) _alone.Remove(gone);
            foreach (StationAiSighting person in alone)
                if (!_alone.TryGetValue(person.Account, out (string Room, double Since) stay) || stay.Room != person.Room)
                    _alone[person.Account] = (person.Room, now);

            if (now < _next) return null;
            List<StationAiSighting> ready = alone.Where(person => now - _alone[person.Account].Since >= AloneSeconds
                && now - LastSpokenTo(person) >= SamePersonSeconds).OrderBy(LastSpokenTo).ToList();
            if (ready.Count == 0) return null;
            _spokenTo[ready[0].Account] = now;
            _next = now + BetweenSeconds;
            _alone.Clear();
            return ready[0];
        }

        /// <summary>Whether they are still there by themselves, now that it has thought of something to say.</summary>
        public bool IsStillAlone(StationAiSighting person) => Alone().Any(other => other.Account == person.Account && other.Room == person.Room);

        private double LastSpokenTo(StationAiSighting person) => _spokenTo.TryGetValue(person.Account, out double at) ? at : double.NegativeInfinity;

        /// <summary>Someone out cold beside them counts as company: that is no moment for small talk.</summary>
        private IEnumerable<StationAiSighting> Alone() =>
            _eyes.Seen.GroupBy(person => person.Room).Where(room => room.Count() == 1).Select(room => room.First())
                .Where(person => person.CanTalk && !string.IsNullOrEmpty(person.Account));
    }
}
