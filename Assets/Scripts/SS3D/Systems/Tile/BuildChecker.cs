using SS3D.Logging;
using SS3D.Core;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Class for checking invalid building combinations.
    /// </summary>
    public static class BuildChecker
    {
        private static readonly BuildFailReason[] EmptyFailures = System.Array.Empty<BuildFailReason>();

        /// <summary>
        /// Checks whether the tile object can be built at the given position.
        /// </summary>
        public static bool CanBuild(ITileLocation[] tileLocations, TileObjectSo tileObjectSo, Direction dir, Vector3 gridPosition,
            PlacedTileObject[] adjacentObjects, bool replaceExisting, TileMap map = null) =>
            Evaluate(tileLocations, tileObjectSo, dir, gridPosition, adjacentObjects, replaceExisting, map).Length == 0;

        /// <summary>
        /// Returns every failing rule for this placement (empty when valid).
        /// Order is stable and suitable for toasting the first entry as the primary reason.
        /// </summary>
        /// <param name="map">Map the cell belongs to, for the neighbour wall-mount rule. Null falls back to the current map.</param>
        /// <summary>A wall or a door: what spawns colliders that push a body out (<see cref="TileMap.IsBodyInCell"/>).</summary>
        public static bool IsSolidTurf(TileObjectSo tileObjectSo) =>
            tileObjectSo.layer == TileLayer.Turf
            && tileObjectSo.genericType is TileObjectGenericType.Wall or TileObjectGenericType.Door;

        public static BuildFailReason[] Evaluate(ITileLocation[] tileLocations, TileObjectSo tileObjectSo, Direction dir,
            Vector3 gridPosition, PlacedTileObject[] adjacentObjects, bool replaceExisting, TileMap map = null)
        {
            if (tileLocations == null || tileObjectSo == null)
                return EmptyFailures;

            var failures = new List<BuildFailReason>(4);
            TileLayer placedLayer = tileObjectSo.layer;

            // A map takes one wall set: dual-grid walls on maps tagged for them, classic walls on the rest.
            if (map != null && !ExperimentalWallRules.AllowedOn(tileObjectSo.name, map.Tags.Has(ExperimentalWallRules.MapTag)))
                failures.Add(BuildFailReason.WallSetNotForThisMap);

            if (!replaceExisting && !tileLocations[(int)placedLayer].IsEmpty(dir))
                failures.Add(BuildFailReason.LayerOccupied);

            if (placedLayer != TileLayer.Plenum)
            {
                if (tileLocations[(int)TileLayer.Plenum] is not SingleTileLocation plenumLocation)
                {
                    Log.Error(typeof(BuildChecker), "Location on Plenum should be a Single object location");
                    failures.Add(BuildFailReason.MissingOrInvalidPlenum);
                }
                else if (placedLayer is TileLayer.Turf or TileLayer.Firelock)
                {
                    if (!IsSolidPlenum(plenumLocation))
                        failures.Add(BuildFailReason.TurfNeedsPlenum);
                }
                else if (!CanBuildOnPlenum(plenumLocation))
                {
                    failures.Add(BuildFailReason.MissingOrInvalidPlenum);
                }
            }

            switch (placedLayer)
            {
                case TileLayer.WallMountHigh:
                case TileLayer.WallMountLow:
                {
                    if (tileObjectSo.isLarge)
                    {
                        if (!tileLocations[(int)placedLayer].IsEmpty(TileHelper.GetNextCardinalDir(dir)) ||
                            !tileLocations[(int)placedLayer].IsEmpty(TileHelper.GetPreviousCardinalDir(dir)))
                        {
                            failures.Add(BuildFailReason.LargeWallMountOverlap);
                        }
                    }

                    CollectWallAttachmentFailures(
                        (SingleTileLocation)tileLocations[(int)TileLayer.Turf],
                        tileObjectSo,
                        dir,
                        adjacentObjects,
                        failures);
                    break;
                }
                case TileLayer.FurnitureBase:
                case TileLayer.FurnitureTop:
                {
                    SingleTileLocation turf = (SingleTileLocation)tileLocations[(int)TileLayer.Turf];
                    if (IsWall(turf) && !IsGrilleUnderGlass(placedLayer, tileObjectSo.NameString, turf.PlacedObject.NameString))
                        failures.Add(BuildFailReason.NoFurnitureInWalls);
                    if (!replaceExisting && FurnitureStacking.IsInTheWay(tileLocations, tileObjectSo))
                        failures.Add(BuildFailReason.LayerOccupied);
                    break;
                }
                case TileLayer.Firelock:
                {
                    if (IsWall((SingleTileLocation)tileLocations[(int)TileLayer.Turf]))
                        failures.Add(BuildFailReason.NoFirelockInWalls);
                    break;
                }
                case TileLayer.GlassPane:
                {
                    if (tileLocations[(int)TileLayer.Turf] is SingleTileLocation ground && IsSolidTurf(ground))
                        failures.Add(BuildFailReason.NoPaneInWalls);
                    break;
                }
                case TileLayer.Turf when tileObjectSo.genericType == TileObjectGenericType.Wall:
                {
                    // A replace clears the firelock instead (GetInvalidatedByReplace).
                    if (!replaceExisting && !tileLocations[(int)TileLayer.Firelock].IsFullyEmpty())
                        failures.Add(BuildFailReason.NoWallsOnFirelock);

                    if (!tileLocations[(int)TileLayer.FurnitureTop].IsFullyEmpty()
                        || (!tileLocations[(int)TileLayer.FurnitureBase].IsFullyEmpty()
                            && !IsGrilleUnderGlass(TileLayer.FurnitureBase,
                                ((SingleTileLocation)tileLocations[(int)TileLayer.FurnitureBase]).PlacedObject.NameString,
                                tileObjectSo.NameString)))
                    {
                        failures.Add(BuildFailReason.NoWallsOnFurniture);
                    }

                    if (!NoNeighbouringWallMount(map, gridPosition))
                        failures.Add(BuildFailReason.NeighbourWallMountBlocksWall);
                    break;
                }
            }

            if (IsSolidTurf(tileObjectSo)
                && (BlocksWalls(tileLocations[(int)TileLayer.FurnitureBase]) || BlocksWalls(tileLocations[(int)TileLayer.FurnitureTop])))
            {
                failures.Add(BuildFailReason.TileBlocksWalls);
            }

            // A replace clears the panes instead (GetInvalidatedByReplace).
            if (IsSolidTurf(tileObjectSo) && !replaceExisting && !tileLocations[(int)TileLayer.GlassPane].IsFullyEmpty())
                failures.Add(BuildFailReason.NoWallsOnPane);

            if ((tileObjectSo.sitsInFloor && StandingOn(tileLocations, TileLayer.Turf) is { naturalGround: true })
                || (tileObjectSo.naturalGround && StandingOn(tileLocations, TileLayer.FurnitureBase) is { sitsInFloor: true }))
            {
                failures.Add(BuildFailReason.NaturalGroundBuriesIt);
            }

            return failures.Count == 0 ? EmptyFailures : failures.ToArray();
        }

        private static TileObjectSo StandingOn(ITileLocation[] tileLocations, TileLayer layer) =>
            tileLocations[(int)layer] is SingleTileLocation single && !single.IsEmpty() ? single.PlacedObject.tileObjectSO : null;

        private static bool BlocksWalls(ITileLocation furniture) =>
            furniture is SingleTileLocation single
            && !single.IsEmpty()
            && single.PlacedObject.tileObjectSO != null
            && single.PlacedObject.tileObjectSO.blocksWalls;

        /// <summary>
        /// Wreckage blocks construction on its cell and layer (D9 of 2026-11_construction-mvp1). Not part of
        /// <see cref="Evaluate"/>: the map editor keeps placing over wreckage, which deletes it.
        /// </summary>
        /// <param name="hasWreckage">Wreckage lookup, e.g. <see cref="TileSubSystem.HasWreckage"/>; null means none.</param>
        public static bool WreckageBlocks(System.Func<TileCoord, TileLayer, bool> hasWreckage, TileCoord coord, TileLayer layer) =>
            hasWreckage != null && hasWreckage(coord, layer);

        private static void CollectWallAttachmentFailures(SingleTileLocation wallLocation, TileObjectSo wallAttachment,
            Direction dir, PlacedTileObject[] adjacentObjects, List<BuildFailReason> failures)
        {
            if (!IsWall(wallLocation))
                failures.Add(BuildFailReason.WallMountNeedsWall);

            if (!wallLocation.IsEmpty(dir) &&
                wallLocation.PlacedObject.NameString.Contains("Window") &&
                wallAttachment.layer == TileLayer.WallMountLow)
            {
                failures.Add(BuildFailReason.NoLowMountOnWindow);
            }

            if (wallAttachment.layer is TileLayer.WallMountHigh or TileLayer.WallMountLow &&
                adjacentObjects != null &&
                adjacentObjects[(int)dir] &&
                adjacentObjects[(int)dir].GenericType == TileObjectGenericType.Wall)
            {
                failures.Add(BuildFailReason.WallMountBlockedByNeighbourWall);
            }
        }

        private static bool IsSolidTurf(SingleTileLocation turf) =>
            !turf.IsEmpty() && turf.PlacedObject.tileObjectSO != null && IsSolidTurf(turf.PlacedObject.tileObjectSO);

        private static bool IsWall(SingleTileLocation wallLocation)
        {
            return !wallLocation.IsEmpty() && wallLocation.PlacedObject.GenericType == TileObjectGenericType.Wall;
        }

        /// <summary>The one furniture a wall shares its cell with: the grille under the glass panel or the shuttle window (<see cref="GlassPanelRules"/>).</summary>
        private static bool IsGrilleUnderGlass(TileLayer furnitureLayer, string furnitureName, string wallName) =>
            furnitureLayer == TileLayer.FurnitureBase && GlassPanelRules.IsGrille(furnitureName) && GlassPanelRules.TakesGrille(wallName);

        /// <summary>
        /// Check that no wall mount on a side neighbour faces the tile at the grid position, since a wall
        /// there would collide with it. Mounts facing elsewhere and diagonal neighbours do not block.
        /// </summary>
        private static bool NoNeighbouringWallMount(TileMap map, Vector3 gridPosition)
        {
            if (map == null)
            {
                TileSubSystem tileSystem = SubSystems.Get<TileSubSystem>();
                map = tileSystem != null ? tileSystem.CurrentMap : null;
            }

            if (map == null)
                return true;

            PlacedTileObject[] neighboursHigh = map.GetNeighbourPlacedObjects(TileLayer.WallMountHigh, gridPosition);
            PlacedTileObject[] neighboursLow = map.GetNeighbourPlacedObjects(TileLayer.WallMountLow, gridPosition);
            return !neighboursHigh.Any(x => x != null) && !neighboursLow.Any(x => x != null);
        }

        /// <summary>
        /// Whether wires, pipes, disposals and furniture can sit on this Plenum-layer object: a plenum, a catwalk or a lattice.
        /// </summary>
        private static bool CanBuildOnPlenum(SingleTileLocation plenumLocation)
        {
            if (plenumLocation.IsEmpty())
                return false;

            string name = plenumLocation.PlacedObject.NameString;
            return name.Contains("Plenum") || IsGrating(name);
        }

        /// <summary>
        /// Whether a Plenum-layer asset name is a catwalk or lattice: it holds wires and pipes but not turf.
        /// </summary>
        public static bool IsGrating(string plenumLayerName) =>
            plenumLayerName != null && (plenumLayerName.Contains("Catwalk") || plenumLayerName.Contains("Lattice"));

        /// <summary>
        /// Whether turf (floors, walls, windows) can sit on this Plenum-layer object. Only a real plenum holds turf;
        /// catwalks and lattices do not, as in SS13 where floors and walls need plating.
        /// </summary>
        private static bool IsSolidPlenum(SingleTileLocation plenumLocation) =>
            !plenumLocation.IsEmpty() && plenumLocation.PlacedObject.NameString.Contains("Plenum");

        /// <summary>
        /// Returns a list of incompatible existing objects that should be removed if the provided tile object is removed.
        /// E.g. A wall mount should be removed if the wall is removed.
        /// </summary>
        public static List<ITileLocation> GetToBeClearedLocations(ITileLocation[] tileObjects)
        {
            List<ITileLocation> toBeDestroyedList = new List<ITileLocation>();

            if (tileObjects[(int)TileLayer.Plenum].IsFullyEmpty())
            {
                for (int i = 1; i < tileObjects.Length; i++)
                {
                    toBeDestroyedList.Add(tileObjects[i]);
                }
            }
            else if (tileObjects[(int)TileLayer.Turf].IsFullyEmpty())
            {
                toBeDestroyedList.Add(tileObjects[(int)TileLayer.WallMountHigh]);
                toBeDestroyedList.Add(tileObjects[(int)TileLayer.WallMountLow]);
            }

            return toBeDestroyedList;
        }

        /// <summary>
        /// Returns the dependents a replace on <paramref name="replacedLayer"/> left invalid. A replace swaps the
        /// object without the clear cascade, so a wall swapped for a wall keeps its mounts; this catches the swaps
        /// that change what the cell can hold, such as a wall replaced by a floor or a window.
        /// </summary>
        public static List<ITileLocation> GetInvalidatedByReplace(ITileLocation[] tileObjects, TileLayer replacedLayer)
        {
            List<ITileLocation> invalid = GetToBeClearedLocations(tileObjects);

            switch (replacedLayer)
            {
                case TileLayer.Plenum when tileObjects[(int)TileLayer.Plenum] is SingleTileLocation plenum
                                           && !CanBuildOnPlenum(plenum):
                {
                    for (int i = 1; i < tileObjects.Length; i++)
                        invalid.Add(tileObjects[i]);
                    break;
                }
                case TileLayer.Plenum when tileObjects[(int)TileLayer.Plenum] is SingleTileLocation plenum
                                           && !IsSolidPlenum(plenum):
                {
                    // A plenum swapped for a catwalk or lattice keeps its wires and pipes but not its turf.
                    invalid.Add(tileObjects[(int)TileLayer.Turf]);
                    invalid.Add(tileObjects[(int)TileLayer.WallMountHigh]);
                    invalid.Add(tileObjects[(int)TileLayer.WallMountLow]);
                    invalid.Add(tileObjects[(int)TileLayer.Firelock]);
                    break;
                }
                // Furniture that can't share the tile with the new piece goes: the machine frame a microwave was built
                // from, or the microwave on a table swapped for a locker.
                case TileLayer.FurnitureBase when FurnitureStacking.Clashes(tileObjects):
                {
                    invalid.Add(tileObjects[(int)TileLayer.FurnitureTop]);
                    break;
                }
                case TileLayer.FurnitureTop when FurnitureStacking.Clashes(tileObjects):
                {
                    invalid.Add(tileObjects[(int)TileLayer.FurnitureBase]);
                    break;
                }
                case TileLayer.Turf when tileObjects[(int)TileLayer.Turf] is SingleTileLocation turf:
                {
                    if (!IsWall(turf))
                    {
                        invalid.Add(tileObjects[(int)TileLayer.WallMountHigh]);
                        invalid.Add(tileObjects[(int)TileLayer.WallMountLow]);
                    }
                    else
                    {
                        invalid.Add(tileObjects[(int)TileLayer.Firelock]);
                    }

                    if (IsWall(turf) && turf.PlacedObject.NameString.Contains("Window"))
                    {
                        invalid.Add(tileObjects[(int)TileLayer.WallMountLow]);
                    }

                    if (IsSolidTurf(turf))
                        invalid.Add(tileObjects[(int)TileLayer.GlassPane]);
                    break;
                }
            }

            return invalid;
        }
    }
}
