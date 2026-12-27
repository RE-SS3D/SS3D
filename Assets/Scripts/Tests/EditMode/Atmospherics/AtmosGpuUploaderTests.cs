using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    public class AtmosGpuUploaderTests
    {
        private List<GameObject> _instantiated;

        [SetUp]
        public void SetUp() => _instantiated = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void GpuUploader_PressureAtlasMatchesSimulation()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out int mapId);

            var coord = AtmosTestFixtures.InteriorCoord(mapId, 2);
            using var uploader = new AtmosGpuUploader();
            uploader.Refresh(simulation);

            AssertAtlasScalarMatches(simulation, uploader, coord, snapshot => snapshot.Pressure, info => info.Pressure);
        }

        [Test]
        public void GpuUploader_TemperatureAtlasMatchesSimulation()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out int mapId);

            var coord = AtmosTestFixtures.InteriorCoord(mapId, 2);
            simulation.SetTemperature(coord, 850f);

            using var uploader = new AtmosGpuUploader();
            uploader.Refresh(simulation);

            AssertAtlasScalarMatches(simulation, uploader, coord, snapshot => snapshot.Temperature, info => info.Temperature);
        }

        [Test]
        public void GpuUploader_FireAtlasMatchesSimulationBurnIntensity()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 1, out int mapId);

            var coord = AtmosTestFixtures.InteriorCoord(mapId, 1);
            AtmosTestFixtures.IgnitePlasmaFire(simulation, coord, plasmaMoles: 10f, oxygenMoles: 40f);
            simulation.Tick(AtmosConstants.TickInterval);

            using var uploader = new AtmosGpuUploader();
            uploader.Refresh(simulation);

            AssertAtlasScalarMatches(simulation, uploader, coord, snapshot => snapshot.FireIntensity, info => info.BurnIntensity);
        }

        [Test]
        public void GpuUploader_VisualFireDecaysBetweenUploadsWhenSimBurnStops()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 1, out int mapId);

            var coord = AtmosTestFixtures.InteriorCoord(mapId, 1);
            AtmosTestFixtures.IgnitePlasmaFire(simulation, coord, plasmaMoles: 10f, oxygenMoles: 40f);
            simulation.Tick(AtmosConstants.TickInterval);

            using var uploader = new AtmosGpuUploader();
            uploader.Refresh(simulation);
            var snapshot = uploader.BuildSnapshot(GasVisualProfileBuilder.CoreDefaults);
            float firstFire = AtmosTestFixtures.SampleSnapshotScalar(snapshot, coord, snapshot.FireIntensity);
            Assert.Greater(firstFire, 0.01f);

            simulation.SetTemperature(coord, 300f);
            simulation.Tick(AtmosConstants.TickInterval);
            Assert.IsTrue(simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info));
            Assert.AreEqual(0f, info.BurnIntensity, 0.001f);

            uploader.Refresh(simulation);
            snapshot = uploader.BuildSnapshot(GasVisualProfileBuilder.CoreDefaults);
            float decayedFire = AtmosTestFixtures.SampleSnapshotScalar(snapshot, coord, snapshot.FireIntensity);

            Assert.That(decayedFire, Is.EqualTo(firstFire * AtmosVisualMetrics.VisualFireDecayPerTick).Within(0.01f));
        }

        // The window follows the player, so a fire's fade must stay on the tile that burned.
        [Test]
        public void GpuUploader_FadingFireStaysOnItsTileWhenTheWindowMoves()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 5, out int mapId);
            var burned = new TileCoord(mapId, 3, 3);
            AtmosTestFixtures.IgnitePlasmaFire(simulation, burned, plasmaMoles: 10f, oxygenMoles: 40f);
            simulation.Tick(AtmosConstants.TickInterval);

            using var uploader = new AtmosGpuUploader();
            uploader.Refresh(simulation, 1, 1, 4, 4);
            float[] before = FireByTile(uploader);
            Assert.That(before[(3 * 8) + 3], Is.GreaterThan(0.05f), "the tile burns");

            simulation.ForEachCell((coord, _) => simulation.SetTemperature(coord, 300f));
            simulation.Tick(AtmosConstants.TickInterval);
            uploader.Refresh(simulation, 2, 2, 5, 5);
            float[] after = FireByTile(uploader);

            for (int z = 2; z <= 5; z++)
            {
                for (int x = 2; x <= 5; x++)
                {
                    int tile = (z * 8) + x;
                    Assert.That(after[tile], Is.EqualTo(before[tile] * AtmosVisualMetrics.VisualFireDecayPerTick).Within(0.001f), $"fire at {x}, {z}");
                }
            }
        }

        // The fill is a Burst job over the simulation's arrays; the client's chunk patches encode cell by cell in C#.
        [TestCase(false)]
        [TestCase(true)]
        public void GpuUploader_EveryTexelMatchesTheCellEncoding(bool window)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 5, out int mapId);
            simulation.DebugAddMoles(new TileCoord(mapId, 2, 2), AtmosConstants.Plasma, 300f);
            simulation.DebugAddMoles(new TileCoord(mapId, 4, 3), AtmosConstants.WaterVapour, 5f);
            simulation.DebugAddMoles(new TileCoord(mapId, 3, 4), AtmosConstants.TobaccoSmoke, 2f);
            simulation.Tick(AtmosConstants.TickInterval);

            using var uploader = new AtmosGpuUploader();
            if (window)
                uploader.Refresh(simulation, 1, 2, 4, 5);
            else
                uploader.Refresh(simulation);

            var snapshot = uploader.BuildSnapshot(GasVisualProfileBuilder.CoreDefaults);
            var composition = snapshot.Composition.GetPixelData<Color32>(0);
            var haze = snapshot.Haze.GetPixelData<ushort>(0);
            var flow = new float[2];
            int checkedCells = 0;
            float strongest = 0f;
            simulation.ForEachCell((coord, cell) =>
            {
                if (window && (coord.Grid.x < 1 || coord.Grid.y < 2 || coord.Grid.x > 4 || coord.Grid.y > 5))
                    return;

                int texel = ((coord.Grid.y - (int)snapshot.AtlasBounds.y) * (int)snapshot.AtlasBounds.z) + coord.Grid.x - (int)snapshot.AtlasBounds.x;
                byte mask = AtmosCellVisualEncoding.EncodeMask(simulation, cell);
                Vector2 wind = AtmosCellVisualEncoding.EncodeFlow(AtmosWind.SampleCell(simulation, cell));
                AtmosCellVisualEncoding.PackFlow(wind, flow, 0);
                strongest = Mathf.Max(strongest, wind.magnitude);
                Assert.That(snapshot.MaskData[texel], Is.EqualTo(mask), $"mask at {coord.Grid}");
                Assert.That(snapshot.PressureData[texel], Is.EqualTo(simulation.GetCellPressure(cell)).Within(0.01f), $"pressure at {coord.Grid}");
                Assert.That(snapshot.TemperatureData[texel], Is.EqualTo(simulation.CellMeta[cell].Temperature).Within(0.01f), $"heat at {coord.Grid}");
                Assert.That(composition[texel], Is.EqualTo(AtmosCellVisualEncoding.EncodeComposition(simulation, cell, mask)), $"gas at {coord.Grid}");
                Assert.That(haze[texel], Is.EqualTo(AtmosCellVisualEncoding.EncodeHaze(simulation, cell, mask)), $"haze at {coord.Grid}");
                Assert.That(snapshot.FlowData[texel * 2], Is.EqualTo(flow[0]).Within(1e-3f), $"wind at {coord.Grid}");
                Assert.That(snapshot.FlowData[(texel * 2) + 1], Is.EqualTo(flow[1]).Within(1e-3f), $"wind at {coord.Grid}");
                checkedCells++;
            });

            Assert.That(checkedCells, window ? Is.EqualTo(16) : Is.EqualTo(simulation.CellCount));
            Assert.That(strongest, Is.GreaterThan(0.1f), "the gas blows");
        }

        // Fire of tiles 0 to 7 each way; 0 where the atlas doesn't reach.
        private static float[] FireByTile(AtmosGpuUploader uploader)
        {
            var snapshot = uploader.BuildSnapshot(GasVisualProfileBuilder.CoreDefaults);
            var fire = new float[64];
            for (int texel = 0; texel < snapshot.FireData.Length; texel++)
            {
                int x = (texel % (int)snapshot.AtlasBounds.z) + (int)snapshot.AtlasBounds.x;
                int z = (texel / (int)snapshot.AtlasBounds.z) + (int)snapshot.AtlasBounds.y;
                if (x < 8 && z < 8)
                    fire[(z * 8) + x] = snapshot.FireData[texel];
            }

            return fire;
        }

        private static void AssertAtlasScalarMatches(
            AtmosSimulation simulation,
            AtmosGpuUploader uploader,
            TileCoord coord,
            System.Func<SS3D.Rendering.URP.AtmosRenderContext.Snapshot, Texture2D> textureSelector,
            System.Func<AtmosCellDebugInfo, float> expectedValue)
        {
            Assert.IsTrue(uploader.IsValid);
            var snapshot = uploader.BuildSnapshot(GasVisualProfileBuilder.CoreDefaults);
            Assert.IsTrue(snapshot.Valid);
            Assert.IsTrue(simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info));

            float atlasValue = AtmosTestFixtures.SampleSnapshotScalar(snapshot, coord, textureSelector(snapshot));
            Assert.That(atlasValue, Is.EqualTo(expectedValue(info)).Within(0.01f));
        }
    }
}
