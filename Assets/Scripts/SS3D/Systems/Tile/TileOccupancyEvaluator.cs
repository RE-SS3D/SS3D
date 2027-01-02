using SS3D.Systems.Tile.Connections;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Derives occupancy flags (walls, doors, windows, per-edge blocking) from turf occupants and wall adjacency.
    /// </summary>
    public static class TileOccupancyEvaluator
    {
        private const byte AllCardinalEdges = 0b1111;

        // /tg/ rad_insulation (code/__DEFINES/radiation.dm, walls, windows, airlocks, girders).
        public const float WallRadiationInsulation = 0.7f;
        public const float ReinforcedWallRadiationInsulation = 0.6f;
        public const float WindowRadiationInsulation = 0.9f;
        public const float ReinforcedWindowRadiationInsulation = 0.8f;
        public const float DoorRadiationInsulation = 0.7f;
        public const float GirderRadiationInsulation = 0.9f;

        public static void Evaluate(TileMap map, ITileLocation[] locations, ref TileOccupancy occupancy)
        {
            EvaluateTurf(map, locations, ref occupancy);
            EvaluateFirelock(locations, ref occupancy);
            EvaluateFurniture(locations, ref occupancy);
            EvaluatePanes(locations, ref occupancy);
        }

        /// <summary>
        /// Each glass pane closes only its own side of the tile, so the tile stays open floor: no wall, not airtight, and
        /// sight passes. Two cells share a side, and readers of <see cref="TileOccupancy.BlockedEdges"/> check both.
        /// </summary>
        private static void EvaluatePanes(ITileLocation[] locations, ref TileOccupancy occupancy)
        {
            ITileLocation panes = locations[(int)TileLayer.GlassPane];
            if (panes == null || panes.IsFullyEmpty())
                return;

            foreach (Direction side in GlassPaneRules.Sides)
            {
                if (!panes.TryGetPlacedObject(out PlacedTileObject pane, side) || pane.IntegrityStage == StructuralIntegrityStage.Destroyed)
                    continue;

                byte edge = GlassPaneRules.Edge(side);
                occupancy.PaneEdges |= edge;
                if (pane.IntegrityStage != StructuralIntegrityStage.Cracked)
                    occupancy.BlockedEdges |= edge;
            }
        }

        /// <summary>
        /// Solid furniture stops a walking creature (npcs.md §8). Not a Draggable one: a dragged object keeps its
        /// registration here, so the NPCs read where it stands instead (NpcFootprints).
        /// </summary>
        private static void EvaluateFurniture(ITileLocation[] locations, ref TileOccupancy occupancy)
        {
            // A tabletop machine is in the way only when it stands on the floor; on a table the creature walks under both.
            SingleTileLocation location = locations[(int)TileLayer.FurnitureBase] as SingleTileLocation;
            if (location == null || location.IsEmpty())
                location = locations[(int)TileLayer.FurnitureTop] as SingleTileLocation;

            if (location != null && !location.IsEmpty()
                && location.PlacedObject.tileObjectSO != null && location.PlacedObject.tileObjectSO.StopsRollers
                && !location.PlacedObject.TryGetComponent(out Draggable _))
            {
                occupancy.BlocksRoller = true;
                occupancy.BlocksWalker = location.PlacedObject.tileObjectSO.blocksWalkers;
            }
        }

        /// <summary>
        /// A shut firelock seals its tile like a shut door, whatever the airlock inside it does. An open one changes
        /// nothing.
        /// </summary>
        private static void EvaluateFirelock(ITileLocation[] locations, ref TileOccupancy occupancy)
        {
            if (locations[(int)TileLayer.Firelock] is not SingleTileLocation location || location.IsEmpty())
                return;

            PlacedTileObject placed = location.PlacedObject;
            if (!placed.TryGetComponent(out IDynamicTileOccupant shutter) || shutter.IsOpen)
                return;

            StructuralIntegrityStage integrity = placed.IntegrityStage;
            occupancy.IsDoor = true;
            occupancy.DoorBlocksVision = true;
            occupancy.BlocksVision = true;
            occupancy.BlockedEdges = AllCardinalEdges;
            occupancy.IsAirtight |= integrity != StructuralIntegrityStage.Cracked && integrity != StructuralIntegrityStage.Destroyed;
            occupancy.RadiationAbsorption = 1f - occupancy.RadiationInsulation * DoorRadiationInsulation;
        }

        private static void EvaluateTurf(TileMap map, ITileLocation[] locations, ref TileOccupancy occupancy)
        {
            if (locations[(int)TileLayer.Turf] is not SingleTileLocation turfLocation || turfLocation.IsEmpty())
                return;

            PlacedTileObject placed = turfLocation.PlacedObject;
            StructuralIntegrityStage integrity = placed.IntegrityStage;
            bool leaks = integrity == StructuralIntegrityStage.Cracked
                || integrity == StructuralIntegrityStage.Destroyed;

            switch (placed.GenericType)
            {
                case TileObjectGenericType.Wall:
                    if (IsWindow(placed))
                    {
                        // A window frame with no glass in it (WindowFrameRules) stands like a window but lets the air
                        // through, as a girder does.
                        bool glazed = placed.tileObjectSO == null || placed.tileObjectSO.airtight;
                        occupancy.IsWindow = true;
                        occupancy.IsEmptyWindowFrame = !glazed;
                        occupancy.HasWall = true;
                        occupancy.BlocksVision = false;
                        occupancy.BlockedEdges = glazed ? ComputeWallBlockedEdges(placed, map) : (byte)0;
                        occupancy.IsAirtight = glazed && !leaks;
                        occupancy.RadiationAbsorption = 1f - (!glazed ? GirderRadiationInsulation
                            : IsReinforced(placed) ? ReinforcedWindowRadiationInsulation : WindowRadiationInsulation);
                    }
                    else if (placed.tileObjectSO != null && !placed.tileObjectSO.airtight)
                    {
                        // Girder and unwelded plated girder: block movement, but air flows through
                        // their seams as if open (construction.md §6). Atmos flow reads edges.
                        occupancy.HasWall = true;
                        occupancy.BlocksVision = placed.tileObjectSO.blocksVision;
                        occupancy.BlockedEdges = 0;
                        occupancy.IsAirtight = false;
                        occupancy.RadiationAbsorption = 1f - GirderRadiationInsulation;
                    }
                    else
                    {
                        occupancy.HasWall = true;
                        occupancy.BlocksVision = true;
                        occupancy.BlockedEdges = ComputeWallBlockedEdges(placed, map);
                        occupancy.IsAirtight = !leaks;
                        occupancy.RadiationAbsorption = 1f - (IsReinforced(placed)
                            ? ReinforcedWallRadiationInsulation : WallRadiationInsulation);
                    }

                    break;

                case TileObjectGenericType.Door:
                    bool open = placed.TryGetComponent(out IDynamicTileOccupant dynamic) && dynamic.IsOpen;
                    occupancy.IsDoor = true;
                    occupancy.DoorBlocksVision = !open;
                    occupancy.BlocksVision = !open;
                    occupancy.BlockedEdges = open ? (byte)0 : AllCardinalEdges;
                    occupancy.IsAirtight = !open && !leaks;
                    occupancy.RadiationAbsorption = open ? 0f : 1f - DoorRadiationInsulation;
                    break;
            }
        }

        public static bool IsWindow(PlacedTileObject placed)
        {
            return placed != null && placed.tileObjectSO != null && placed.tileObjectSO.IsWindow;
        }

        private static bool IsReinforced(PlacedTileObject placed) =>
            placed != null && placed.tileObjectSO != null && placed.tileObjectSO.reinforced;

        public static bool IsWindowName(string nameString)
        {
            return !string.IsNullOrEmpty(nameString) && nameString.Contains("Window");
        }

        public static byte ComputeWallBlockedEdges(PlacedTileObject wall, TileMap map)
        {
            if (map == null || wall.Layer != TileLayer.Turf || wall.GenericType != TileObjectGenericType.Wall)
                return AllCardinalEdges;

            if (wall.Connector is not IEngineDrivenAdjacency engineDriven || engineDriven.ConnectionRule == null)
                return AllCardinalEdges;

            return (byte)(AllCardinalEdges & ~AdjacencyEngine.CardinalConnections(wall, engineDriven.ConnectionRule, map));
        }
    }
}
