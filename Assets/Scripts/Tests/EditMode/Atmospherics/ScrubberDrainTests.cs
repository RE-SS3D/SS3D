using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>
    /// A room's plasma has to reach its scrubbers through the tiles between. Each tile edge used to ignore a plasma gap
    /// under 0.05 kPa and share slowly, so the gaps stacked up across a room: three scrubbers left 0.23% plasma in a 10×10
    /// room for good, over the air alarm's limit (owner, 2026-12-13). The sinks here take a tile's plasma the way a
    /// scrubber on normal flow does.
    /// </summary>
    public sealed class ScrubberDrainTests
    {
        private const int RoomSize = 10;

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
                if (go != null)
                    Object.DestroyImmediate(go);
            _objects.Clear();
        }

        [Test]
        public void ThreeScrubbers_ClearAPlasmaFloodedRoom_BelowTheAlarm()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, RoomSize, out int map);
            Flood(sim, map, 0.2f);
            var sinks = new[] { new TileCoord(map, 1, 1), new TileCoord(map, RoomSize, RoomSize), new TileCoord(map, 1, RoomSize) };

            Run(sim, sinks, seconds: 180f);
            Assert.Less(PlasmaShare(sim, map), 0.01f, "three scrubbers take most of the plasma within three minutes");

            Run(sim, sinks, seconds: 420f);
            Assert.Less(PlasmaShare(sim, map), AirAlarmConstants.HighPlasmaMoleFraction, "the last of it reaches the scrubbers");
        }

        [Test]
        public void OneScrubberInACorner_StillClearsTheRoomWithinTwentyMinutes()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, RoomSize, out int map);
            Flood(sim, map, 0.2f);

            Run(sim, new[] { new TileCoord(map, 1, 1) }, seconds: 1200f);

            Assert.Less(PlasmaShare(sim, map), AirAlarmConstants.HighPlasmaMoleFraction);
        }

        private static void Flood(AtmosSimulation sim, int map, float plasmaPerAir)
        {
            for (int x = 1; x <= RoomSize; x++)
            {
                for (int z = 1; z <= RoomSize; z++)
                {
                    var cell = new TileCoord(map, x, z);
                    float air = sim.GetMoles(cell, AtmosConstants.Oxygen) + sim.GetMoles(cell, AtmosConstants.Nitrogen);
                    sim.DebugAddMoles(cell, AtmosConstants.Plasma, air * plasmaPerAir);
                }
            }
        }

        private static void Run(AtmosSimulation sim, TileCoord[] sinks, float seconds)
        {
            float dt = AtmosConstants.TickInterval;
            float budget = ScrubberController.GetRatedFlowMolesPerSecond(AtmosPortConstants.ScrubberNormalFlowRate) * dt;
            for (float t = 0f; t < seconds; t += dt)
            {
                foreach (TileCoord sink in sinks)
                {
                    float plasma = sim.GetMoles(sink, AtmosConstants.Plasma);
                    if (plasma > 0f)
                        sim.TryRemoveMoles(sink, AtmosConstants.Plasma, Mathf.Min(budget, plasma), out _, out _);
                }

                sim.Tick(dt);
            }
        }

        private static float PlasmaShare(AtmosSimulation sim, int map)
        {
            float plasma = 0f;
            float total = 0f;
            for (int x = 1; x <= RoomSize; x++)
            {
                for (int z = 1; z <= RoomSize; z++)
                {
                    var cell = new TileCoord(map, x, z);
                    float p = sim.GetMoles(cell, AtmosConstants.Plasma);
                    plasma += p;
                    total += p + sim.GetMoles(cell, AtmosConstants.Oxygen) + sim.GetMoles(cell, AtmosConstants.Nitrogen);
                }
            }

            return plasma / total;
        }
    }
}
