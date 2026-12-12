using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Tile;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Sends a radiation pulse through the live station (server): bodies (<see cref="BodyRadiation"/>) and sensors
    /// (<see cref="IRadiationSensor"/>, in <see cref="SceneRegistry{T}"/>) within range, the line to each walked over
    /// <see cref="TileOccupancy.RadiationInsulation"/>.
    /// </summary>
    public sealed class RadiationPulseWorld
    {
        private static readonly ProfilerMarker PulseMarker = new("SS3D.Radiation.Pulse");

        private readonly List<BodyRadiation> _bodies = new();
        private readonly List<IRadiationSensor> _sensors = new();
        private readonly Dictionary<Vector2Int, float> _insulation = new();

        private ITileQueryService _tiles;
        private int _mapId;

        /// <summary>
        /// One pulse from <paramref name="source"/>: <paramref name="chancePercent"/> and <paramref name="threshold"/> as
        /// /tg/ <c>radiation_pulse</c>. Returns how many bodies it irradiated.
        /// </summary>
        public int Pulse(TileCoord source, int maxRange, float threshold, float chancePercent, float dose, System.Random random)
        {
            using (PulseMarker.Auto())
            {
                if (!Begin(source.MapId))
                    return 0;

                int hits = 0;
                SceneRegistry<BodyRadiation>.CopyTo(_bodies);
                foreach (BodyRadiation body in _bodies)
                {
                    if (body == null || !InRange(source, body.transform.position, maxRange, out Vector2Int tile))
                        continue;

                    float insulation = RadiationPulse.LineInsulation(source.Grid, tile, InsulationAt, threshold);
                    float distance = Vector2Int.Distance(source.Grid, tile);
                    float chance = RadiationPulse.PerceivedChance(chancePercent, maxRange, distance, insulation, threshold);
                    if (chance > 0f && random.NextDouble() < chance && body.ServerIrradiate(dose))
                        hits++;
                }

                SceneRegistry<IRadiationSensor>.CopyTo(_sensors);
                foreach (IRadiationSensor sensor in _sensors)
                {
                    if (sensor == null || !InRange(source, sensor.SensorPosition, maxRange, out Vector2Int tile))
                        continue;

                    float insulation = RadiationPulse.LineInsulation(source.Grid, tile, InsulationAt, threshold);
                    sensor.ServerSense(RadiationPulse.PerceivedDanger(chancePercent, insulation, threshold));
                }

                return hits;
            }
        }

        /// <summary>
        /// Every body within <paramref name="range"/> tiles takes <paramref name="dose"/>, walls or not (/tg/
        /// <c>effect_irradiate</c> on a delamination). Returns how many it irradiated.
        /// </summary>
        public int IrradiateAround(TileCoord source, int range, float dose)
        {
            if (!Begin(source.MapId))
                return 0;

            int hits = 0;
            SceneRegistry<BodyRadiation>.CopyTo(_bodies);
            foreach (BodyRadiation body in _bodies)
            {
                if (body != null && InRange(source, body.transform.position, range, out _) && body.ServerIrradiate(dose))
                    hits++;
            }

            return hits;
        }

        private bool Begin(int mapId)
        {
            _tiles = SubSystems.TryGet(out TileSubSystem tiles) ? tiles.QueryService : null;
            _mapId = mapId;
            _insulation.Clear();
            return _tiles != null;
        }

        private bool InRange(TileCoord source, Vector3 position, int range, out Vector2Int tile)
        {
            TileCoord coord = _tiles.WorldToTile(position, _mapId);
            tile = coord.Grid;
            return Mathf.Abs(tile.x - source.Grid.x) <= range && Mathf.Abs(tile.y - source.Grid.y) <= range;
        }

        private float InsulationAt(Vector2Int tile)
        {
            if (_insulation.TryGetValue(tile, out float cached))
                return cached;

            float insulation = _tiles.TryGetOccupancy(new TileCoord(_mapId, tile.x, tile.y), out TileOccupancy occupancy)
                ? occupancy.RadiationInsulation
                : 1f;
            _insulation[tile] = insulation;
            return insulation;
        }
    }
}
