using System;
using System.Collections.Generic;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.Evacuation
{
    /// <summary>One player, as they stand when the shuttle leaves or arrives.</summary>
    public readonly struct EvacPassenger
    {
        public readonly string Ckey;
        public readonly bool Alive;
        public readonly bool Aboard;

        public EvacPassenger(string ckey, bool alive, bool aboard)
        {
            Ckey = ckey;
            Alive = alive;
            Aboard = aboard;
        }
    }

    /// <summary>
    /// Who made it (<c>round-end.md</c> §3, §5). Whoever is alive and aboard at departure is on it for good; who escaped is
    /// read from it at arrival. Pure C#.
    /// </summary>
    public sealed class EscapeRoster
    {
        private readonly Dictionary<string, EscapeFate> _atDeparture = new(StringComparer.Ordinal);

        public bool Locked { get; private set; }

        /// <summary>Departure: from here on nobody joins.</summary>
        public void Lock(IEnumerable<EvacPassenger> everyone)
        {
            Clear();
            Locked = true;
            foreach (EvacPassenger player in everyone)
            {
                _atDeparture[player.Ckey] = !player.Alive ? EscapeFate.Died
                    : player.Aboard ? EscapeFate.LostAboard : EscapeFate.LeftBehind;
            }
        }

        public bool Contains(string ckey) => _atDeparture.TryGetValue(ckey, out EscapeFate fate) && fate == EscapeFate.LostAboard;

        /// <summary>Everyone's fate, given how they stand on arrival. Who isn't in <paramref name="everyone"/> any more didn't escape.</summary>
        public Dictionary<string, EscapeFate> Resolve(IEnumerable<EvacPassenger> everyone)
        {
            Dictionary<string, EscapeFate> fates = new(_atDeparture, StringComparer.Ordinal);
            foreach (EvacPassenger player in everyone)
            {
                if (player.Alive && player.Aboard && Contains(player.Ckey))
                    fates[player.Ckey] = EscapeFate.Escaped;
            }

            return fates;
        }

        public void Clear()
        {
            _atDeparture.Clear();
            Locked = false;
        }
    }
}
