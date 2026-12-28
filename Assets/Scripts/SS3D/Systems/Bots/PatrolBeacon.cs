using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.SpawnPoints;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>One stop on a patrol (/tg/ <c>navbeacon</c>): its name, the name of the stop after it, and its tile.</summary>
    public readonly struct PatrolBeacon
    {
        public readonly string Name;
        public readonly string Next;
        public readonly Vector2Int Cell;

        public PatrolBeacon(string name, string next, Vector2Int cell)
        {
            Name = name ?? string.Empty;
            Next = next ?? string.Empty;
            Cell = cell;
        }
    }

    /// <summary>
    /// A thing in the world that is a patrol stop, such as a beacon the crew could build. Server: register it in
    /// <see cref="SceneRegistry{T}"/> and bots patrol it like a mapped one.
    /// </summary>
    public interface IPatrolBeacon
    {
        string BeaconName { get; }

        string NextBeaconName { get; }

        Vector3 Position { get; }
    }

    /// <summary>Every patrol stop on the station, wherever it comes from: what bots and the Patrol view read.</summary>
    public static class PatrolBeacons
    {
        /// <summary>Fills <paramref name="beacons"/> with the map's beacon markers, then the built ones.</summary>
        public static void Collect(List<PatrolBeacon> beacons)
        {
            beacons.Clear();
            if (SubSystems.TryGet(out TileSubSystem tiles))
            {
                foreach (SpawnPointRecord record in tiles.SpawnPoints.Records)
                {
                    if (PatrolBeaconRoute.IsBeacon(record))
                    {
                        beacons.Add(new PatrolBeacon(record.BeaconName, record.NextBeacon, CellAt(record.Position)));
                    }
                }
            }

            foreach (IPatrolBeacon built in SceneRegistry<IPatrolBeacon>.All)
            {
                beacons.Add(new PatrolBeacon(built.BeaconName, built.NextBeaconName, CellAt(built.Position)));
            }
        }

        private static Vector2Int CellAt(Vector3 position) => TileCoord.At(position, TileMapRegistry.StationId).Grid;
    }
}
