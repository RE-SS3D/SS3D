using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.Director
{
    /// <summary>Every event there is, found by type.</summary>
    public static class StationEvents
    {
        public static readonly IReadOnlyList<IStationEvent> All = typeof(IStationEvent).Assembly.GetTypes()
            .Where(type => typeof(IStationEvent).IsAssignableFrom(type) && !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) != null)
            .Select(type => (IStationEvent)Activator.CreateInstance(type))
            .OrderBy(stationEvent => stationEvent.Id, StringComparer.Ordinal)
            .ToArray();

        /// <summary>One event of each family, its smallest: what the server settings list.</summary>
        public static readonly IReadOnlyList<IStationEvent> Families = All
            .GroupBy(stationEvent => stationEvent.Family)
            .Select(family => family.OrderBy(stationEvent => stationEvent.Size).First())
            .OrderBy(stationEvent => stationEvent.DisplayName, StringComparer.Ordinal)
            .ToArray();

        public static IStationEvent Find(string id) =>
            All.FirstOrDefault(stationEvent => string.Equals(stationEvent.Id, id, StringComparison.OrdinalIgnoreCase));
    }
}
