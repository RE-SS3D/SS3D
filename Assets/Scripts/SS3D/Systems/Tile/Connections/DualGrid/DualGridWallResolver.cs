using SS3D.Systems.Tile.Connections.AdjacencyTypes;

namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// The frame mesh for a dual-grid wall's neighbours, always at rotation 0: the quarters carry the turn.
    /// <see cref="OtherKinds"/> and <see cref="DoorSides"/> are set by <see cref="DualGridWallConnector"/> before each
    /// apply; a map editor ghost, which applies a byte of its own, leaves them at 0, so it draws no posts, door caps or outside pieces.
    /// </summary>
    public sealed class DualGridWallResolver : IMeshAndDirectionResolver
    {
        public DualGridWallKit Kit { get; set; }

        /// <summary>A bit per direction: a connected side neighbour that is a wall of another kind (a post).</summary>
        public byte OtherKinds { get; set; }

        /// <summary>A bit per direction: a connected side neighbour that is an airlock, where the wall caps itself.</summary>
        public byte DoorSides { get; set; }

        /// <summary>A bit per corner that faces outside a shuttle (<see cref="DualGridOutside"/>).</summary>
        public byte OutsideCorners { get; set; }

        /// <summary>A lone wall runs east–west (the wall faces east or west) rather than north–south.</summary>
        public bool LoneEastWest { get; set; }

        /// <summary>The tile's shape: the wall keeps its shape beside an airlock and caps itself there.</summary>
        public uint ShapeOf(byte connections) => DualGridWallMeshes.ShapeOf(Kit, connections, OtherKinds, DoorSides, LoneEastWest);

        public MeshDirectionInfo GetMeshAndDirection(AdjacencyMap adjacencyMap)
        {
            uint shape = ShapeOf(adjacencyMap.SerializeToByte());
            return new MeshDirectionInfo
            {
                Mesh = DualGridWallMeshes.Frame(Kit, shape, OutsideCorners),
                Rotation = 0f,
                // Not read for walls (TileAdjacencyView uses only Mesh and Rotation).
                Shape = AdjacencyShape.O,
            };
        }
    }
}
