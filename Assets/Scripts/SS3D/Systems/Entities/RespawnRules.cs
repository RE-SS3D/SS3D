using System;
using System.Collections.Generic;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Per-player respawn cooldown, counted from death (<c>death-cloning-respawn.md</c> §6).
    /// Times are in seconds on any monotonic clock.
    /// </summary>
    public sealed class RespawnCooldown
    {
        private readonly Dictionary<string, double> _deaths = new(StringComparer.Ordinal);

        public void RecordDeath(string ckey, double now)
        {
            if (!string.IsNullOrEmpty(ckey))
                _deaths[ckey] = now;
        }

        /// <summary>Whole seconds until <paramref name="ckey"/> may respawn; 0 when allowed or never died.</summary>
        public int SecondsLeft(string ckey, double now, int cooldownSeconds)
        {
            if (string.IsNullOrEmpty(ckey) || !_deaths.TryGetValue(ckey, out double died))
                return 0;

            return Math.Max(0, (int)Math.Ceiling(died + cooldownSeconds - now));
        }

        public void Forget(string ckey) => _deaths.Remove(ckey);

        public void Clear() => _deaths.Clear();
    }

    public static class RespawnRules
    {
        /// <summary>Why a respawn is refused, or null when it is allowed.</summary>
        public static string Refusal(bool enabled, bool roundOngoing, bool isGhost, int secondsLeft, bool isObserver = false, bool arrivalsClosed = false)
        {
            // Observers chose to watch, not play (observer.md §2): never a body this round.
            if (isObserver) return "Observers can't respawn.";
            if (!enabled) return "Respawn is off on this server.";
            if (!roundOngoing) return "You can only respawn during a round.";
            if (arrivalsClosed) return "The evacuation shuttle has left, so nobody respawns any more.";
            if (!isGhost) return "Only ghosts can respawn.";
            return secondsLeft > 0 ? $"You can respawn in {secondsLeft} seconds." : null;
        }
    }
}
