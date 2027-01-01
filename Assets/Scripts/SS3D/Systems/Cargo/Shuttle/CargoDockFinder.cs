using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using SS3D.Systems.Tile.Validation;
using UnityEngine;

namespace SS3D.Systems.Cargo.Shuttle
{
    /// <summary>
    /// Server: where the cargo shuttle docks. The map's Cargo Dock marker says so. A map without one gets the airlock nearest the
    /// ordering console that Cargo can open and that has room for the hull in space in front of it.
    /// </summary>
    public static class CargoDockFinder
    {
        /// <summary>How far from the console an airlock is still the cargo bay's (metres).</summary>
        public const float SearchRadius = 20f;

        public static bool TryFind(TileSubSystem tiles, TileGroup hull, Vector3 console, out TileEdge dock)
        {
            dock = default;
            if (!tiles.TryGetMap(TileMapRegistry.StationId, out TileMap station) || tiles.SpawnPoints == null)
            {
                return false;
            }

            TileEdge? evacuation = null;
            foreach (SpawnPointRecord marker in tiles.SpawnPoints.Records)
            {
                TileEdge edge = new(TileCoord.At(marker.Position, TileMapRegistry.StationId), marker.Direction);
                if (marker.Kind == SpawnPointKind.CargoDock)
                {
                    dock = edge;
                    return true;
                }

                if (marker.Kind == SpawnPointKind.EvacDock)
                {
                    evacuation ??= edge;
                }
            }

            float nearest = SearchRadius;
            bool found = false;
            foreach (AirLockOpener door in SceneRegistry<AirLockOpener>.All)
            {
                if (door == null || !door.TryGetComponent(out PlacedTileObject placed) || placed.MapId != TileMapRegistry.StationId
                    || (door.TryGetComponent(out AirLockAccessGate gate) && !gate.Allows(new AccessMask(AccessLevel.Cargo))))
                {
                    continue;
                }

                float distance = Vector3.Distance(door.transform.position, console);
                if (distance >= nearest)
                {
                    continue;
                }

                TileCoord tile = new(TileMapRegistry.StationId, placed.WorldOrigin);
                foreach (Direction outward in TileHelper.CardinalDirections())
                {
                    TileEdge edge = new(tile, outward);
                    if (Fits(station, hull, edge, evacuation))
                    {
                        nearest = distance;
                        dock = edge;
                        found = true;
                        break;
                    }
                }
            }

            return found;
        }

        /// <summary>There is floor to walk in on behind the airlock, and nothing where the hull would stand.</summary>
        private static bool Fits(TileMap station, TileGroup hull, TileEdge dock, TileEdge? evacuation)
        {
            TileCoord inside = dock.Tile.Offset(-TileHelper.CoordinateDifferenceInFrontFacingDirection(dock.Outward));
            return TileMapRegistry.HasFloor(station, inside.Centre)
                && DockSpace.CellsOf(hull, dock).All(cell => !IsBuiltOn(station, cell) && !(evacuation is { } lane && DockSpace.IsInLane(cell, lane)));
        }

        private static bool IsBuiltOn(TileMap map, Vector2Int cell) =>
            map.TryGetTileLocations(new Vector3(cell.x, 0f, cell.y), out ITileLocation[] layers)
            && layers.Any(layer => layer != null && !layer.IsFullyEmpty());
    }
}
