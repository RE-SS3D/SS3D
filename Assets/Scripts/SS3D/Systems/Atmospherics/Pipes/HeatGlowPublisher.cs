using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Server: tells each heat-exchange pipe how much to glow, from the temperature of its line's gas. It writes to the pipes
    /// only when a line's glow changes. A pipe edit replaces the line's record, so the pipes it touched are told again.
    /// </summary>
    public sealed class HeatGlowPublisher
    {
        private readonly GasPipeNetworkRegistry _registry;
        private readonly TileMap _map;
        private readonly int _gasTypeCount;

        public HeatGlowPublisher(GasPipeNetworkRegistry registry, TileMap map, int gasTypeCount)
        {
            _registry = registry;
            _map = map;
            _gasTypeCount = gasTypeCount;
        }

        public void Tick()
        {
            foreach (GasPipeNetworkRecord line in _registry.NetworkRecords)
            {
                if (line.HeatExchangeSegments.Count == 0)
                    continue;

                byte level = GlowOf(line);
                if (line.SentGlow != level && Send(line, level))
                    line.SentGlow = level;
            }
        }

        /// <summary>What a line's pipes should show. An empty line has nothing hot in it.</summary>
        public byte GlowOf(GasPipeNetworkRecord line)
        {
            if (line.GetTotalMoles(_gasTypeCount) <= 0f)
                return 0;

            return line.SentGlow is { } sent
                ? HeatGlow.LevelAfter(sent, line.Temperature)
                : HeatGlow.LevelOf(line.Temperature);
        }

        private bool Send(GasPipeNetworkRecord line, byte level)
        {
            bool all = true;
            foreach (GasPipeSegmentKey key in line.HeatExchangeSegments)
            {
                if (AtmosPipeConnectivity.TryGetSegment(_map, key.Coord, key.Layer, out PlacedTileObject placed)
                    && placed.TryGetComponent(out HeatExchangePipe pipe))
                {
                    all &= pipe.ServerSetGlow(level);
                }
            }

            return all;
        }
    }
}
