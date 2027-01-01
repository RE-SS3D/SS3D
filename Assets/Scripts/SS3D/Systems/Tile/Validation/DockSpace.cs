using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using UnityEngine;

namespace SS3D.Systems.Tile.Validation
{
    /// <summary>
    /// The space a shuttle takes at a dock marker, and what is wrong with it. A shuttle removes whatever is built where it docks
    /// (<see cref="EvacDockClearing"/>), so the map editor's outline and Map Check both ask here before it does.
    /// </summary>
    public static class DockSpace
    {
        /// <summary>The emergency shuttle comes and goes straight out from its dock: its hull's half width and a tile.</summary>
        private const int EvacLane = 4;

        /// <summary>The shuttle that docks at a marker of this kind; null for other markers, or when its template is missing.</summary>
        public static TileGroup HullFor(SpawnPointKind kind) => kind switch
        {
            SpawnPointKind.EvacDock => TileGroupStore.Load(EvacShuttleBuilder.Template),
            SpawnPointKind.CargoDock => TileGroupStore.Load(CargoShuttleSubSystem.Template),
            _ => null,
        };

        /// <summary>The station's tiles the hull covers when it is docked there.</summary>
        public static IEnumerable<Vector2Int> CellsOf(TileGroup hull, TileEdge dock)
        {
            GridFrame place = DockFit.Pose(new TileEdge(new TileCoord(TileMapRegistry.StationId, hull.dock.cell), hull.dock.outward), dock);
            return hull.cells.Select(cell => TileCoord.At(place.PointToWorld(new Vector3(cell.cell.x, 0f, cell.cell.y)), TileMapRegistry.StationId).Grid);
        }

        public static bool IsInLane(Vector2Int cell, TileEdge evacuation)
        {
            Vector2Int outward = TileHelper.CoordinateDifferenceInFrontFacingDirection(evacuation.Outward);
            Vector2Int off = cell - evacuation.Tile.Grid;
            return (off.x * outward.x) + (off.y * outward.y) > 0 && Mathf.Abs((off.x * outward.y) - (off.y * outward.x)) <= EvacLane;
        }

        /// <summary>Where the emergency shuttle docks, which the cargo shuttle has to stay clear of; null without a marker.</summary>
        public static TileEdge? EvacuationDock(IEnumerable<SpawnPointRecord> markers)
        {
            foreach (SpawnPointRecord marker in markers)
            {
                if (marker.Kind == SpawnPointKind.EvacDock)
                {
                    return new TileEdge(TileCoord.At(marker.Position, TileMapRegistry.StationId), marker.Direction);
                }
            }

            return null;
        }

        /// <summary>What is wrong with a dock, to follow "The cargo dock"; null when a shuttle can use it.</summary>
        /// <param name="hull">The shuttle; without one only the tile in front is looked at.</param>
        /// <param name="standing">What stands on a tile of the station.</param>
        /// <param name="evacuation">The emergency shuttle's dock, when its lane has to stay free.</param>
        /// <param name="blocked">Gets the hull's tiles that are in the way.</param>
        public static string ProblemAt(TileGroup hull, TileEdge dock, Func<Vector2Int, TileGroupCellKind> standing, TileEdge? evacuation,
            ICollection<Vector2Int> blocked)
        {
            if (!TileHelper.CardinalDirections().Contains(dock.Outward))
            {
                return "faces a corner. Turn it to face straight out of the station.";
            }

            bool isInLane = false;
            foreach (Vector2Int cell in hull != null ? CellsOf(hull, dock) : new[] { dock.Beyond.Grid })
            {
                bool isCrossing = evacuation is { } lane && IsInLane(cell, lane);
                isInLane |= isCrossing;
                if (isCrossing || standing(cell) != TileGroupCellKind.Empty)
                {
                    blocked.Add(cell);
                }
            }

            if (standing(dock.Tile.Grid) != TileGroupCellKind.Door)
            {
                return "isn't on an airlock. Place it on one at the hull.";
            }

            if (isInLane)
            {
                return "puts its shuttle in the emergency shuttle's way. Move it further from the evac dock.";
            }

            return blocked.Count == 0 ? null
                : $"has something built on {blocked.Count} of the tiles its shuttle needs, and docking removes it. Turn it to face open space, or clear the way.";
        }
    }
}
