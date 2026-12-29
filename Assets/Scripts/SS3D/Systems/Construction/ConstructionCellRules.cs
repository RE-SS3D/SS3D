using System;
using SS3D.Systems.Assembly;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Shape and validity of construction cell steps: the hull-hole ghost and the steps offered on a hovered
    /// floor or plating (<see cref="AssemblyStepRule.ActsOnCell"/>), shared by client and server. Pure over a
    /// <see cref="TileMap"/> plus a wreckage lookup; the client map can be partial, so the server repeats every
    /// check before it starts or finishes a step.
    /// </summary>
    public static class ConstructionCellRules
    {
        /// <summary>Why a second cable can't go on a tile.</summary>
        public const string CableThere = "There's already a cable here";

        private const float CellHalfExtent = 0.5f;

        public static TileCoord CoordOf(TileMap map, Vector3 gridPosition) =>
            new(map.MapId, new Vector2Int(Mathf.RoundToInt(gridPosition.x), Mathf.RoundToInt(gridPosition.z)));

        /// <summary>Whether the cell has the shape named by <paramref name="node"/> (a hull hole, bare plating, …).</summary>
        public static bool MatchesNode(TileMap map, string node, Vector3 gridPosition,
            Func<TileCoord, TileLayer, bool> hasWreckage = null)
        {
            if (map == null || string.IsNullOrEmpty(node))
            {
                return false;
            }

            if (node == AssemblyNodes.Wreckage)
            {
                return BuildChecker.WreckageBlocks(hasWreckage, CoordOf(map, gridPosition), TileLayer.Turf);
            }

            if (!map.TryGetTileLocations(gridPosition, out ITileLocation[] locations))
            {
                return false;
            }

            ITileLocation plenum = locations[(int)TileLayer.Plenum];
            ITileLocation turf = locations[(int)TileLayer.Turf];

            return node switch
            {
                AssemblyNodes.HullHole => plenum.IsFullyEmpty(),
                AssemblyNodes.BarePlating => IsPlating(plenum) && turf.IsFullyEmpty(),
                AssemblyNodes.OpenUnderfloor => (IsPlating(plenum) || IsGrating(plenum)) && turf.IsFullyEmpty(),
                AssemblyNodes.ClearFloor => IsPlating(plenum) && (turf.IsFullyEmpty() || IsFloor(turf)),
                _ => false,
            };
        }

        /// <summary>Whether the cell has the shape <paramref name="rule"/> acts on (a hull hole, bare plating, …).</summary>
        /// <param name="hasWreckage">Wreckage lookup (<see cref="TileSubSystem.HasWreckage"/>); null means none.</param>
        public static bool Matches(TileMap map, AssemblyStepRule rule, Vector3 gridPosition,
            Func<TileCoord, TileLayer, bool> hasWreckage = null)
        {
            if (map == null || rule == null || !(rule.IsCellAction || rule.ActsOnCell))
            {
                return false;
            }

            return MatchesNode(map, rule.FromNode, gridPosition, hasWreckage);
        }

        /// <summary>
        /// Why the matched rule cannot run here, or null when it can. Materials and reach are checked by the
        /// caller, which knows the held stack and the body.
        /// </summary>
        /// <param name="facing">Which way the result is turned; panes stand on that side of the tile.</param>
        /// <param name="checkStation">Server only: area ids do not replicate, so clients skip the station check.</param>
        public static string Validate(TileMap map, AssemblyStepRule rule, Vector3 gridPosition, TileObjectSo result,
            bool checkStation, Func<TileCoord, TileLayer, bool> hasWreckage = null, Direction facing = Direction.North)
        {
            if (!Matches(map, rule, gridPosition, hasWreckage))
            {
                return "Nothing to do here";
            }

            if (rule.FromNode == AssemblyNodes.HullHole && checkStation && !IsInsideStation(map, gridPosition))
            {
                return "Outside the station";
            }

            if (rule.Outcome != AssemblyOutcomeKind.PlaceTile)
            {
                return null;
            }

            if (result == null)
            {
                return "Unknown result";
            }

            // Wreckage blocks building on its layer (construction.md §8).
            if (BuildChecker.WreckageBlocks(hasWreckage, CoordOf(map, gridPosition), result.layer))
            {
                return BuildFailMessages.Format(BuildFailReason.WreckageInTheWay);
            }

            // The map editor's message for a taken layer talks about replacing, which a hand can't.
            if (rule.FromNode == AssemblyNodes.OpenUnderfloor && map.TryGetTileLocation(rule.Layer, gridPosition, out ITileLocation laid)
                && !laid.IsFullyEmpty())
            {
                return CableThere;
            }

            BuildFailReason[] failures = map.EvaluateBuild(result, gridPosition, facing, ReplacesExisting(map, rule, gridPosition));
            return failures.Length > 0 ? BuildFailMessages.FormatPrimary(failures) : null;
        }

        /// <summary>A girder on a floored cell replaces the floor tile; everything else places into an empty layer.</summary>
        public static bool ReplacesExisting(TileMap map, AssemblyStepRule rule, Vector3 gridPosition) =>
            rule.FromNode == AssemblyNodes.ClearFloor
            && rule.Layer == TileLayer.Turf
            && map.TryGetTileLocation(TileLayer.Turf, gridPosition, out ITileLocation turf)
            && !turf.IsFullyEmpty();

        /// <summary>
        /// No new deck into space (construction.md §4): a hull hole keeps its area, open space has none.
        /// </summary>
        public static bool IsInsideStation(TileMap map, Vector3 gridPosition) =>
            map.TryGetAreaId(CoordOf(map, gridPosition), out ushort areaId) && areaId != 0;

        /// <summary>
        /// Whether the cell at <paramref name="gridPosition"/> is within <paramref name="reach"/> metres (horizontally) of
        /// <paramref name="reachOrigin"/>, the arm's shoulder (<c>Hand.ReachOrigin</c>), measured to the cell's nearest edge, not
        /// its centre, as every other hand reach is measured to the nearest edge of its target. The reach is the hand's own
        /// (<c>Hand.GetInteractionRange().Horizontal</c>, owner 2026-12-05: every hand interaction shares one reach), which
        /// puts the cell you stand in and its eight neighbours in reach, and the cell two away along a line when you stand
        /// toward it.
        /// </summary>
        public static bool InReach(Vector3 reachOrigin, Vector3 gridPosition, float reach)
        {
            // Cells are 1 m squares on the integer grid, as CoordOf rounds.
            float edgeX = Mathf.Max(0f, Mathf.Abs(reachOrigin.x - Mathf.Round(gridPosition.x)) - CellHalfExtent);
            float edgeZ = Mathf.Max(0f, Mathf.Abs(reachOrigin.z - Mathf.Round(gridPosition.z)) - CellHalfExtent);
            return (edgeX * edgeX) + (edgeZ * edgeZ) <= reach * reach;
        }

        /// <summary>Plating, not a catwalk or lattice. Same name test as <see cref="BuildChecker"/>.</summary>
        public static bool IsPlating(ITileLocation plenum) =>
            plenum is SingleTileLocation single && !single.IsEmpty()
            && single.PlacedObject != null && single.PlacedObject.NameString.Contains(ConstructionNames.Plenum);

        private static bool IsGrating(ITileLocation plenum) =>
            plenum is SingleTileLocation single && !single.IsEmpty()
            && single.PlacedObject != null && BuildChecker.IsGrating(single.PlacedObject.NameString);

        private static bool IsFloor(ITileLocation turf) =>
            turf is SingleTileLocation single && !single.IsEmpty()
            && single.PlacedObject != null && single.PlacedObject.GenericType == TileObjectGenericType.Floor;
    }
}
