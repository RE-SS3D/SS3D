using System;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Why a tile placement failed <see cref="BuildChecker"/> rules.
    /// </summary>
    public enum BuildFailReason
    {
        LayerOccupied,
        MissingOrInvalidPlenum,
        WallMountNeedsWall,
        WallMountBlockedByNeighbourWall,
        LargeWallMountOverlap,
        NoLowMountOnWindow,
        NoFurnitureInWalls,
        NoWallsOnFurniture,
        NeighbourWallMountBlocksWall,
        BodyInTheWay,
        /// <summary>Steel wreckage lies on the cell (construction.md §8). Construction only; the map editor deletes it.</summary>
        WreckageInTheWay,
        /// <summary>Floors, walls and windows need a real plenum; a catwalk or lattice does not hold them.</summary>
        TurfNeedsPlenum,
        /// <summary>A multi-cell object faces a diagonal; its footprint only turns to the four cardinals.</summary>
        MultiTileNeedsCardinalFacing,
        /// <summary>A dual-grid wall on a map without the experimental walls tag, or a classic wall on one with it (<see cref="ExperimentalWallRules"/>).</summary>
        WallSetNotForThisMap,
        NoFirelockInWalls,
        NoWallsOnFirelock,
        /// <summary>A wall, window or door on the tile of furniture that refuses them (<see cref="TileObjectSo.blocksWalls"/>).</summary>
        TileBlocksWalls,
        /// <summary>A tabletop machine on a tile with no table (<see cref="TileObjectSo.tabletop"/>). Map editor only; a machine frame builds one on the floor.</summary>
        NeedsTable,
        /// <summary>A glass pane on a wall's, window's or door's tile (<see cref="GlassPaneRules"/>).</summary>
        NoPaneInWalls,
        NoWallsOnPane,
        /// <summary>A vent or scrubber on grass or dirt, or those laid under one (<see cref="TileObjectSo.sitsInFloor"/>).</summary>
        NaturalGroundBuriesIt,
    }

    /// <summary>
    /// Human-readable messages for map editor toasts / hints.
    /// </summary>
    public static class BuildFailMessages
    {
        public static string Format(BuildFailReason reason) =>
            reason switch
            {
                BuildFailReason.LayerOccupied => "That layer is already occupied — hold Alt to replace",
                BuildFailReason.MissingOrInvalidPlenum => "Needs a plenum or catwalk underneath",
                BuildFailReason.WallMountNeedsWall => "Wall mounts need a wall",
                BuildFailReason.WallMountBlockedByNeighbourWall => "Blocked by a neighbouring wall",
                BuildFailReason.LargeWallMountOverlap => "Overlaps another large wall mount",
                BuildFailReason.NoLowMountOnWindow => "Low mounts cannot go on windows",
                BuildFailReason.NoFurnitureInWalls => "Cannot place furniture inside a wall",
                BuildFailReason.NoWallsOnFurniture => "Cannot place a wall on furniture",
                BuildFailReason.NeighbourWallMountBlocksWall => "A neighbouring wall mount blocks this wall",
                BuildFailReason.BodyInTheWay => "Someone is standing there",
                BuildFailReason.WreckageInTheWay => "Clear the wreckage first",
                BuildFailReason.TurfNeedsPlenum => "Floors and walls need a plenum underneath",
                BuildFailReason.MultiTileNeedsCardinalFacing => "Turn it to face straight along the grid",
                BuildFailReason.NoFirelockInWalls => "Firelocks go in doorways, not walls",
                BuildFailReason.NoWallsOnFirelock => "A firelock stands here",
                BuildFailReason.WallSetNotForThisMap => "This map uses the other set of walls",
                BuildFailReason.TileBlocksWalls => "Nothing solid can be built here",
                BuildFailReason.NeedsTable => "Goes on a table: place one here first",
                BuildFailReason.NoPaneInWalls => "Glass panes go on open floor, not in walls or doorways",
                BuildFailReason.NoWallsOnPane => "A glass pane stands here",
                BuildFailReason.NaturalGroundBuriesIt => "Vents and scrubbers need a laid floor, not grass or dirt",
                _ => "Cannot place here",
            };

        public static string FormatPrimary(BuildFailReason[] failures)
        {
            if (failures == null || failures.Length == 0)
                return string.Empty;

            return Format(failures[0]);
        }
    }
}
