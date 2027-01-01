namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Read-only occupancy flags for a tile cell. Populated incrementally as consumers need them.
    /// </summary>
    public struct TileOccupancy
    {
        public bool HasPlenum;
        public bool HasTurf;
        public bool HasWall;
        public bool BlocksVision;
        public bool IsAirtight;
        public bool IsWindow;

        /// <summary>A window whose glass is gone: its frame still stops a person, but air and a flying creature pass.</summary>
        public bool IsEmptyWindowFrame;

        public bool IsDoor;

        /// <summary>Solid furniture a walking creature can't pass (<see cref="TileObjectSo.blocksWalkers"/>); a flyer goes over.</summary>
        public bool BlocksWalker;

        /// <summary>Furniture a machine as wide as its tile can't pass: all that <see cref="BlocksWalker"/>, and tables and seats (<see cref="TileObjectSo.StopsRollers"/>).</summary>
        public bool BlocksRoller;

        /// <summary>
        /// When true the door blocks vision. Open doors will set this false once door state exists.
        /// </summary>
        public bool DoorBlocksVision;

        /// <summary>
        /// Cardinal edge blocking when exiting the cell: bit 0=N, 1=E, 2=S, 3=W.
        /// </summary>
        public byte BlockedEdges;

        /// <summary>
        /// The sides a standing glass pane closes to anyone walking or flying, same bits (<see cref="GlassPaneRules"/>).
        /// A cracked pane still stands here but lets air through, so it is missing from <see cref="BlockedEdges"/>.
        /// </summary>
        public byte PaneEdges;

        /// <summary>
        /// Share of radiation the tile stops, 1 − /tg/'s <c>rad_insulation</c> (walls 0.3, reinforced 0.4, windows
        /// 0.1, reinforced windows 0.2, shut doors 0.3, girders 0.1). Stored as absorption so an empty cell's default
        /// lets everything through.
        /// </summary>
        public float RadiationAbsorption;

        /// <summary>/tg/ <c>rad_insulation</c>: the share of a pulse that passes, 1 for open floor.</summary>
        public readonly float RadiationInsulation => 1f - RadiationAbsorption;

        /// <summary>A door that is shut: <see cref="TileOccupancyEvaluator"/> blocks all four edges of a closed door and none of an open one.</summary>
        public readonly bool IsShutDoor => IsDoor && BlockedEdges != 0;

        /// <summary>
        /// Nobody walks through it: a wall, girder, window or empty window frame, or a shut door. The one test for
        /// whole tiles: a glass pane closes one side of an open tile, which <see cref="TileCrossing"/> answers. Solid furniture is <see cref="BlocksWalker"/>, and a creature that flies may pass an empty frame
        /// (<c>NavWalkability</c>).
        /// </summary>
        public readonly bool IsBarrier => HasWall || IsShutDoor;

        public float GetDirectionalOpacity(Direction direction)
        {
            int edgeIndex = direction switch
            {
                Direction.North => 0,
                Direction.East => 1,
                Direction.South => 2,
                Direction.West => 3,
                _ => -1
            };

            if (edgeIndex < 0)
                return 0f;

            return (BlockedEdges & (1 << edgeIndex)) != 0 ? 1f : 0f;
        }
    }
}
