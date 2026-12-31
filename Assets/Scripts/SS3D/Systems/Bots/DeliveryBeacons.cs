using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.SpawnPoints;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>A place MULEbots deliver to (/tg/ <c>navbeacon</c>, <c>delivery;dir=…</c>): where the bot stops, and the tile beside it that takes the load.</summary>
    public readonly struct DeliveryBeacon
    {
        public readonly string Name;
        public readonly Vector2Int Cell;
        public readonly Direction Side;

        public DeliveryBeacon(string name, Vector2Int cell, Direction side)
        {
            Name = name ?? string.Empty;
            Cell = cell;
            Side = side;
        }

        /// <summary>The tile a load is put down on, and taken from.</summary>
        public Vector2Int LoadCell => Cell + TileHelper.CoordinateDifferenceInFrontFacingDirection(Side);
    }

    /// <summary>The station's delivery beacons.</summary>
    public static class DeliveryBeacons
    {
        /// <summary>Fills <paramref name="beacons"/> with the map's delivery beacons, by name.</summary>
        public static void Collect(List<DeliveryBeacon> beacons)
        {
            beacons.Clear();
            if (!SubSystems.TryGet(out TileSubSystem tiles))
            {
                return;
            }

            foreach (SpawnPointRecord record in tiles.SpawnPoints.Records)
            {
                if (DeliveryBeaconNames.IsBeacon(record))
                {
                    beacons.Add(new DeliveryBeacon(record.BeaconName, TileCoord.At(record.Position, TileMapRegistry.StationId).Grid, record.Direction));
                }
            }

            beacons.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        }

        public static bool TryFind(string name, out DeliveryBeacon beacon)
        {
            List<DeliveryBeacon> all = new();
            Collect(all);
            int index = string.IsNullOrEmpty(name) ? -1 : all.FindIndex(each => each.Name == name);
            beacon = index < 0 ? default : all[index];
            return index >= 0;
        }

        /// <summary>
        /// The beacon a MULEbot that starts on <paramref name="cell"/> calls home (/tg/ <c>set_home</c>): the one there, or on a
        /// tile next to it. A tile holds one map marker, so a map can't have both the bot and the beacon on the same one.
        /// </summary>
        public static bool TryFindBeside(Vector2Int cell, out DeliveryBeacon beacon)
        {
            List<DeliveryBeacon> all = new();
            Collect(all);
            return TryPickBeside(all, cell, out beacon);
        }

        /// <summary>The nearest of <paramref name="beacons"/> that is on <paramref name="cell"/> or touches it.</summary>
        public static bool TryPickBeside(IReadOnlyList<DeliveryBeacon> beacons, Vector2Int cell, out DeliveryBeacon beacon)
        {
            beacon = default;
            int nearest = int.MaxValue;
            foreach (DeliveryBeacon each in beacons)
            {
                Vector2Int away = each.Cell - cell;
                if (Mathf.Max(Mathf.Abs(away.x), Mathf.Abs(away.y)) <= 1 && away.sqrMagnitude < nearest)
                {
                    nearest = away.sqrMagnitude;
                    beacon = each;
                }
            }

            return nearest != int.MaxValue;
        }
    }
}
