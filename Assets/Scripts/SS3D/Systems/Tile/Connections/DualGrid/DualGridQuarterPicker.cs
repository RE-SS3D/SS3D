namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// Which <see cref="DualGridQuarter"/> each corner of a wall tile draws. Corner 0 is the north-east quadrant, and each
    /// next corner turns 90° clockwise (south-east, south-west, north-west); a corner reads its neighbours through that
    /// turn, so its own "north" is the tile's north for corner 0, east for corner 1, and so on.
    /// <para>
    /// A tile's shape packs the four quarters (4 bits each, corner 0 lowest) and, above them, two cap bits per corner:
    /// a <see cref="DualGridQuarter.CapE"/> / <see cref="DualGridQuarter.CapN"/> drawn on top where that side is an
    /// airlock. An airlock counts as a connected wall for the shape (an L beside a double door keeps its corner) and
    /// as another kind (glass stops at a post); the cap closes the wall against it (owner, 2026-12-02).
    /// </para>
    /// </summary>
    public static class DualGridQuarterPicker
    {
        public const int Corners = 4;

        private const int CapShift = 16;
        private const int DoorCapShift = 24;

        /// <summary>
        /// The quarter for <paramref name="corner"/>. <paramref name="connections"/> has a bit per <see cref="Direction"/>
        /// for each neighbour that is a wall or a door it joins (the adjacency byte); <paramref name="otherKinds"/> sets
        /// the bit of a connected side neighbour that is a wall of another kind or a door, where glass stops at a post.
        /// A straight run that just stops takes <see cref="DualGridQuarter.EndE"/> / <see cref="DualGridQuarter.EndN"/>.
        /// These are the shape's meaning, not yet the piece: <see cref="DualGridWallMeshes.ShapeOf"/> caps a free end and
        /// picks how glass pads it.
        /// </summary>
        public static DualGridQuarter Pick(byte connections, byte otherKinds, int corner)
        {
            Direction north = Turn(corner, Direction.North);
            Direction east = Turn(corner, Direction.East);
            bool hasNorth = Has(connections, north);
            bool hasEast = Has(connections, east);

            if (!hasNorth && !hasEast)
            {
                bool hasWest = Has(connections, Turn(corner, Direction.West));
                bool hasSouth = Has(connections, Turn(corner, Direction.South));
                if (hasWest && !hasSouth)
                    return DualGridQuarter.EndE;
                if (hasSouth && !hasWest)
                    return DualGridQuarter.EndN;
                return DualGridQuarter.Outer;
            }

            bool postNorth = hasNorth && Has(otherKinds, north);
            bool postEast = hasEast && Has(otherKinds, east);
            if (!hasEast)
                return postNorth ? DualGridQuarter.PostN : DualGridQuarter.EdgeN;
            if (!hasNorth)
                return postEast ? DualGridQuarter.PostE : DualGridQuarter.EdgeE;
            if (Has(connections, Turn(corner, Direction.NorthEast)))
                return DualGridQuarter.Fill;
            if (postNorth && postEast)
                return DualGridQuarter.InnerPostNE;
            if (postNorth)
                return DualGridQuarter.InnerPostN;
            return postEast ? DualGridQuarter.InnerPostE : DualGridQuarter.Inner;
        }

        /// <summary>
        /// A lone wall's quarter: the end of a straight run along its axis at every corner. A corner whose own east side
        /// lies on the axis ends there (<see cref="DualGridQuarter.EndE"/>), the others end at their north side.
        /// </summary>
        public static DualGridQuarter LoneEnd(bool eastWest, int corner)
        {
            // Corners 0 and 2 have their east side on the east–west axis; corners 1 and 3 their north side.
            bool eastOnAxis = (corner % 2 == 0) == eastWest;
            return eastOnAxis ? DualGridQuarter.EndE : DualGridQuarter.EndN;
        }

        /// <summary>Whether <paramref name="corner"/> caps its own east side: that side is an airlock.</summary>
        public static bool CapsEast(byte doorSides, int corner) => Has(doorSides, Turn(corner, Direction.East));

        /// <summary>Whether <paramref name="corner"/> caps its own north side: that side is an airlock.</summary>
        public static bool CapsNorth(byte doorSides, int corner) => Has(doorSides, Turn(corner, Direction.North));

        /// <summary>The tile direction that <paramref name="corner"/> calls <paramref name="local"/>.</summary>
        public static Direction Turn(int corner, Direction local) => (Direction)(((int)local + (2 * corner)) % 8);

        /// <summary>Four quarters packed 4 bits each, corner 0 lowest, with no caps.</summary>
        public static uint Pack(DualGridQuarter northEast, DualGridQuarter southEast, DualGridQuarter southWest, DualGridQuarter northWest) =>
            (uint)((int)northEast | ((int)southEast << 4) | ((int)southWest << 8) | ((int)northWest << 12));

        /// <summary><paramref name="shape"/> with <paramref name="corner"/>'s caps set.</summary>
        public static uint WithCaps(uint shape, int corner, bool east, bool north) =>
            shape | (east ? 1u << (CapShift + (2 * corner)) : 0u) | (north ? 1u << (CapShift + (2 * corner) + 1) : 0u);

        /// <summary><paramref name="shape"/> with <paramref name="corner"/>'s caps marked as standing at a door (<see cref="DualGridWallKit.HasDoorCaps"/>).</summary>
        public static uint WithDoorCaps(uint shape, int corner, bool east, bool north) =>
            shape | (east ? 1u << (DoorCapShift + (2 * corner)) : 0u) | (north ? 1u << (DoorCapShift + (2 * corner) + 1) : 0u);

        public static bool IsDoorCapEast(uint shape, int corner) => (shape & (1u << (DoorCapShift + (2 * corner)))) != 0;

        public static bool IsDoorCapNorth(uint shape, int corner) => (shape & (1u << (DoorCapShift + (2 * corner) + 1))) != 0;

        public static DualGridQuarter At(uint shape, int corner) => (DualGridQuarter)((shape >> (4 * corner)) & 0xF);

        public static bool HasCapEast(uint shape, int corner) => (shape & (1u << (CapShift + (2 * corner)))) != 0;

        public static bool HasCapNorth(uint shape, int corner) => (shape & (1u << (CapShift + (2 * corner) + 1))) != 0;

        private static bool Has(byte mask, Direction direction) => (mask & (1 << (int)direction)) != 0;
    }
}
