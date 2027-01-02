using SS3D.Core;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>What the paperwork calls the station, and what it is called on a slip that got it wrong (/tg/ <c>new_station_name</c>).</summary>
    public static class StationNames
    {
        private const string Unnamed = "Space Station 13";

        private static readonly string[] Names = { "Artemis", "Delta", "Icarus", "Kilo", "Meridian", "Orion", "Tranquility", "Vega" };

        private static readonly string[] Suffixes = { "Complex", "Frontier", "Outpost", "Ring", "Station" };

        /// <summary>Server: the station of this round, as its requisition forms have it.</summary>
        public static string Current
        {
            get
            {
                string name = SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.StationName : null;
                return string.IsNullOrWhiteSpace(name) ? Unnamed : char.ToUpperInvariant(name[0]) + name.Substring(1);
            }
        }

        /// <summary>The name of some other station.</summary>
        public static string Other() => $"{Names[Random.Range(0, Names.Length)]} {Suffixes[Random.Range(0, Suffixes.Length)]} {Random.Range(1, 100)}";
    }
}
