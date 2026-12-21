using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>Server: the two pressures <see cref="PipeWrenchRules"/> weighs for a pipe, its line's and its room's.</summary>
    public static class PipeWrenchPressure
    {
        /// <summary>
        /// The pressure in <paramref name="pipe"/>'s line and in the air on its tile (0 for space or no cell). False when the
        /// pipe is on no line yet, which reads as safe.
        /// </summary>
        public static bool TryRead(AtmosPipeSimulation pipes, PlacedTileObject pipe, out float lineKpa, out float roomKpa)
        {
            lineKpa = 0f;
            roomKpa = 0f;
            if (pipes == null || pipe == null)
                return false;

            GasPipeSegmentKey key = GasPipeSegmentKey.From(pipe);
            if (pipes.Cells?.Simulation != null)
                roomKpa = pipes.Cells.Simulation.GetCellPressure(key.Coord);

            if (!pipes.Registry.TryGetNetworkForSegment(key, out _, out GasPipeNetworkRecord line))
                return false;

            lineKpa = line.GetPressure(pipes.GasTypeCount);
            return true;
        }
    }
}
