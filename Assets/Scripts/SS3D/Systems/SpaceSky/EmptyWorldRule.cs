using SS3D.Systems.Rounds;

namespace SS3D.Systems.SpaceSky
{
    /// <summary>
    /// Whether this client's camera looks at nothing but sky, so the sky can go plain and the camera can skip shading work.
    /// Chunks alone don't say: only the server clears its map, and a remote client keeps last round's chunks, emptied.
    /// </summary>
    public static class EmptyWorldRule
    {
        /// <summary>
        /// Never with a body: it may ride a shuttle while no station chunk is in sight, or stand on a new map in the map
        /// editor. Without one, the world is empty between rounds and until the station's first chunk arrives.
        /// </summary>
        public static bool IsEmpty(RoundState round, int stationChunks, bool hasBody) =>
            !hasBody && (round == RoundState.Stopped || stationChunks == 0);
    }
}
