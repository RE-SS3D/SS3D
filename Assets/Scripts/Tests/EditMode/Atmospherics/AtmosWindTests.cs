using System;
using System.Collections.Generic;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    public class AtmosWindTests
    {
        private readonly List<GameObject> _objects = new();
        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects) if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        [Test]
        public void WallBlocksWind_DestructionOpensFlow_RepairStopsIt()
        {
            var context = TileMapTestUtilities.CreateContext(_objects);
            using var sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, 3, out int map);
            var inside = new TileCoord(map, 3, 2);
            Assert.That(AtmosWind.Sample(sim, inside), Is.EqualTo(Vector3.zero));
            Vector3 breach = new(4, 0, 2);
            context.Construction.TryClearTile(breach, TileLayer.Turf, Direction.North);
            sim.QueueCellRefresh(new TileCoord(map, 4, 2));
            for (int tick = 0; tick < 3; tick++) sim.Tick(AtmosConstants.TickInterval);
            Vector3 wind = AtmosWind.Sample(sim, inside);
            Assert.That(wind.x, Is.GreaterThan(AtmosWind.MinSpeed));
            Assert.That(Mathf.Abs(wind.z), Is.LessThan(wind.x));
            TileMapTestUtilities.PlaceAirtightWall(context, breach);
            sim.UpdateCell(new TileCoord(map, 4, 2));
            // Moving air keeps its momentum briefly, so the wind dies with the flow rather than at once.
            for (int tick = 0; tick < 25; tick++) sim.Tick(AtmosConstants.TickInterval);
            Assert.That(AtmosWind.Sample(sim, inside).magnitude, Is.LessThan(AtmosWind.MinSpeed));
        }

        [Test]
        public void EvacuatedCellStopsPulling_UnknownCellHasNoWind()
        {
            var context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, new Vector3(2, 0, 2));
            using var sim = new AtmosSimulation(context.Query, context.Map.MapId, AtmosConstants.DefaultGasCount);
            sim.CreateChunk(new TileChunkRef { MapId = context.Map.MapId, ChunkKey = Vector2Int.zero, Origin = Vector3.zero });
            var cell = new TileCoord(context.Map.MapId, 2, 2);
            // Close three sides so pressure has one directed outlet.
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(1, 0, 2));
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(2, 0, 1));
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(2, 0, 3));
            sim.UpdateCell(new TileCoord(context.Map.MapId, 1, 2));
            sim.UpdateCell(new TileCoord(context.Map.MapId, 2, 1));
            sim.UpdateCell(new TileCoord(context.Map.MapId, 2, 3));
            for (int tick = 0; tick < 2; tick++) sim.Tick(AtmosConstants.TickInterval);
            Assert.That(AtmosWind.Sample(sim, cell).x, Is.GreaterThan(AtmosWind.MinSpeed));
            Assert.That(AtmosWind.Sample(sim, new TileCoord(context.Map.MapId, 900, 900)), Is.EqualTo(Vector3.zero));
            for (int tick = 0; tick < 200; tick++) sim.Tick(AtmosConstants.TickInterval);
            Assert.That(AtmosWind.Sample(sim, cell).magnitude, Is.LessThan(AtmosWind.MinSpeed));
        }


        [Test]
        public void Wind_StaysBoundedThroughAWholeDrain_AndEndsStill()
        {
            var context = TileMapTestUtilities.CreateContext(_objects);
            using var sim = OpenBreach(context, out int map);
            var hole = new TileCoord(map, 4, 2);
            var inside = new TileCoord(map, 3, 2);
            float peak = 0f;
            for (int tick = 0; tick < 300; tick++)
            {
                sim.Tick(AtmosConstants.TickInterval);
                float speed = Mathf.Max(AtmosWind.Sample(sim, hole).magnitude, AtmosWind.Sample(sim, inside).magnitude);
                Assert.That(float.IsNaN(speed), Is.False, $"tick {tick}");
                peak = Mathf.Max(peak, speed);
            }

            Assert.That(peak, Is.GreaterThan(AtmosWind.MinSpeed).And.LessThanOrEqualTo(AtmosWind.MaxSpeed));
            Assert.That(AtmosWind.Sample(sim, hole).magnitude, Is.LessThan(AtmosWind.MinSpeed), "thin gas stays still");
        }

        [Test]
        public void SampleAt_MatchesTileCentre_AndBlendsAcrossTheEdge()
        {
            var context = TileMapTestUtilities.CreateContext(_objects);
            using var sim = OpenBreach(context, out int map);
            Vector3 near = AtmosWind.Sample(sim, new TileCoord(map, 3, 2));
            Vector3 far = AtmosWind.Sample(sim, new TileCoord(map, 2, 2));
            Assume.That(near.magnitude, Is.Not.EqualTo(far.magnitude).Within(0.01f));

            AssertClose(AtmosWind.SampleAt(sim, new Vector3(3, 0, 2)), near);
            AssertClose(AtmosWind.SampleAt(sim, new Vector3(2.5f, 0, 2)), (near + far) * 0.5f);
            AssertClose(AtmosWind.SampleAt(sim, new Vector3(2.49f, 0, 2)), AtmosWind.SampleAt(sim, new Vector3(2.51f, 0, 2)),
                (near - far).magnitude * 0.05f);
        }

        [Test]
        public void SampleAt_DoesNotBlendThroughAWall()
        {
            var context = TileMapTestUtilities.CreateContext(_objects);
            using var sim = OpenBreach(context, out int map);
            // z = 3 is the top row and z = 4 the wall, so leaning into the wall must not dilute the wind.
            Vector3 centre = AtmosWind.SampleAt(sim, new Vector3(3, 0, 3));
            Assume.That(centre.magnitude, Is.GreaterThan(AtmosWind.MinSpeed));
            AssertClose(AtmosWind.SampleAt(sim, new Vector3(3, 0, 3.45f)), centre);
            Assert.That(AtmosWind.SampleAt(sim, new Vector3(3, 0, 4)), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void Follow_IsFrameRateIndependent()
        {
            Vector3 once = AtmosWind.Follow(Vector3.zero, Vector3.right, 0.1f);
            Vector3 twice = AtmosWind.Follow(AtmosWind.Follow(Vector3.zero, Vector3.right, 0.05f), Vector3.right, 0.05f);
            AssertClose(once, twice);
        }

        [Test]
        public void Drag_PushesSlowBodies_NeverBrakesFastOnes()
        {
            Vector3 wind = Vector3.right * 4f;
            Assert.That(AtmosWind.DragAcceleration(wind, Vector3.zero).x, Is.GreaterThan(0f));
            Assert.That(AtmosWind.DragAcceleration(wind, Vector3.right * 9f), Is.EqualTo(Vector3.zero));
            Assert.That(AtmosWind.DragAcceleration(Vector3.right * 1000f, Vector3.zero).magnitude,
                Is.EqualTo(AtmosWind.MaxAcceleration).Within(0.001f));
            Assert.That(AtmosWind.DragAcceleration(Vector3.zero, Vector3.right), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void BodyDrag_IsGentlerThanAnItems_AndNeverBrakes()
        {
            Vector3 wind = Vector3.right * 5f;
            Assert.That(AtmosWind.BodyDragAcceleration(wind, Vector3.zero).x,
                Is.GreaterThan(0f).And.LessThan(AtmosWind.DragAcceleration(wind, Vector3.zero).x));
            Assert.That(AtmosWind.BodyDragAcceleration(Vector3.right * 1000f, Vector3.zero).magnitude,
                Is.EqualTo(AtmosWind.BodyMaxAcceleration).Within(0.001f));
            Assert.That(AtmosWind.BodyDragAcceleration(wind, Vector3.right * 9f), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void FlowEncoding_KeepsDirectionAndStrength()
        {
            Vector2 gentle = AtmosCellVisualEncoding.EncodeFlow(Vector3.right * 0.5f);
            Vector2 violent = AtmosCellVisualEncoding.EncodeFlow(Vector3.right * 50f);
            Assert.That(gentle.x, Is.GreaterThan(0f));
            Assert.That(gentle.y, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(gentle.magnitude, Is.LessThan(violent.magnitude));
            Assert.That(violent.magnitude, Is.EqualTo(1f).Within(0.001f));
            Assert.That(AtmosCellVisualEncoding.EncodeFlow(Vector3.zero), Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void SampleFlow_InterpolatesBetweenTileCentres_AndIsStillOutsideTheAtlas()
        {
            float[] packed = { 0.5f, 0.5f, 1f, 0.5f, 0.5f, 0.5f, 1f, 0.5f };
            var bounds = new Vector4(10f, 20f, 2f, 2f);
            Assert.That(AtmosCellVisualEncoding.SampleFlow(packed, bounds, 10.5f, 20f).x, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(AtmosCellVisualEncoding.SampleFlow(packed, bounds, 11f, 21f).x, Is.EqualTo(1f).Within(0.001f));
            Assert.That(AtmosCellVisualEncoding.SampleFlow(packed, bounds, 9f, 20f), Is.EqualTo(Vector2.zero));
            Assert.That(AtmosCellVisualEncoding.SampleFlow(null, bounds, 10f, 20f), Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void HostAtlasFlow_PointsAtTheBreach_InBothRefreshModes()
        {
            var context = TileMapTestUtilities.CreateContext(_objects);
            using var sim = OpenBreach(context, out int _);
            using var uploader = new AtmosGpuUploader();

            uploader.Refresh(sim);
            AssertFlowsEast(uploader);

            // The AOI path used to read neighbours before they were filled.
            uploader.Refresh(sim, 0, 0, 15, 15);
            AssertFlowsEast(uploader);
        }

        [Test]
        public void ClientPatchFlow_MatchesHostDirection_NearAWall()
        {
            var context = TileMapTestUtilities.CreateContext(_objects);
            using var sim = OpenBreach(context, out int _);
            var builder = new AtmosChunkPatchBuilder();
            AtmosChunkPatch patch = builder.Build(sim, 0, Vector2Int.zero);
            int local = 2 * AtmosConstants.ChunkSize + 3;
            Assert.That(patch.Flow[local * 2], Is.GreaterThan(0.5f), "east toward the breach");
        }

        [Test]
        public void AtlasWind_MatchesTheServersSample_AcrossABreachedRoom()
        {
            var context = TileMapTestUtilities.CreateContext(_objects);
            using var sim = OpenBreach(context, out int map);
            AtmosRenderContext.Snapshot snapshot = ClientSnapshot(sim);
            int compared = 0;
            int blowing = 0;
            for (float x = 0.5f; x <= 4.5f; x += 0.125f)
            {
                for (float z = 0.5f; z <= 4.5f; z += 0.125f)
                {
                    var world = new Vector3(x, 0f, z);
                    Assert.IsTrue(AtmosAtlasWind.TrySampleAt(snapshot.FlowData, snapshot.MaskData, snapshot.AtlasBounds, world,
                        out Vector3 client), $"no reading at {world}");
                    // The wire tops out at FlowFullScaleSpeed per tile; only compare where no blended tile is above it.
                    if (StrongestTileAround(sim, map, world) >= AtmosCellVisualEncoding.FlowFullScaleSpeed) continue;
                    Vector3 server = AtmosWind.SampleAt(sim, world);
                    AssertClose(client, server, 0.05f + server.magnitude * 0.03f);
                    compared++;
                    if (BodyWind.Blows(server)) blowing++;
                }
            }

            Assert.That(compared, Is.GreaterThan(500));
            Assert.That(blowing, Is.GreaterThan(50), "the breach must blow for the comparison to mean anything");
        }

        [Test]
        public void AtlasWind_StopsAtWalls_AndKnowsNothingOutsideItsData()
        {
            var context = TileMapTestUtilities.CreateContext(_objects);
            using var sim = OpenBreach(context, out int _);
            AtmosRenderContext.Snapshot snapshot = ClientSnapshot(sim);
            Vector3 Sample(float x, float z)
            {
                Assert.IsTrue(AtmosAtlasWind.TrySampleAt(snapshot.FlowData, snapshot.MaskData, snapshot.AtlasBounds,
                    new Vector3(x, 0f, z), out Vector3 wind));
                return wind;
            }

            Vector3 centre = Sample(3f, 3f);
            Assume.That(centre.magnitude, Is.GreaterThan(AtmosWind.MinSpeed));
            AssertClose(Sample(3f, 3.45f), centre);
            Assert.That(Sample(3f, 4f), Is.EqualTo(Vector3.zero), "a wall");
            Assert.IsFalse(AtmosAtlasWind.TrySampleAt(snapshot.FlowData, snapshot.MaskData, snapshot.AtlasBounds,
                new Vector3(-40f, 0f, 2f), out _), "outside the atlas");

            var unknown = (byte[])snapshot.MaskData.Clone();
            int width = (int)snapshot.AtlasBounds.z;
            unknown[2 * width + 3] = AtmosCellVisualEncoding.MaskEmpty;
            Assert.IsFalse(AtmosAtlasWind.TrySampleAt(snapshot.FlowData, unknown, snapshot.AtlasBounds,
                new Vector3(3f, 0f, 2f), out _), "a tile no patch has filled");
        }

        [Test]
        public void AtlasWind_DecodesWhatTheEncoderPacked()
        {
            var packed = new float[2];
            for (int angle = 0; angle < 360; angle += 25)
            {
                for (float speed = 0f; speed <= 5f; speed += 0.7f)
                {
                    Vector3 wind = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * speed;
                    AtmosCellVisualEncoding.PackFlow(AtmosCellVisualEncoding.EncodeFlow(wind), packed, 0);
                    AssertClose(AtmosAtlasWind.DecodeCell(packed, 0), wind, 0.0001f);
                }
            }
        }

        /// <summary>What a pure client holds: the room's chunk built, sent over the wire and put into its atlas.</summary>
        private static AtmosRenderContext.Snapshot ClientSnapshot(AtmosSimulation sim)
        {
            AtmosChunkPatch built = new AtmosChunkPatchBuilder().Build(sim, 0, Vector2Int.zero);
            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteAtmosChunkPatch(built);
            ArraySegment<byte> segment = writer.GetArraySegment();
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            AtmosChunkPatch received = reader.ReadAtmosChunkPatch();
            reader.Store();
            writer.Store();

            using var atlas = new AtmosClientAtlas();
            atlas.ApplyChunkPatch(received);
            return atlas.BuildSnapshot(GasVisualProfileBuilder.CoreDefaults);
        }

        private static float StrongestTileAround(AtmosSimulation sim, int map, Vector3 world)
        {
            float strongest = 0f;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    var coord = new TileCoord(map, Mathf.RoundToInt(world.x) + dx, Mathf.RoundToInt(world.z) + dz);
                    strongest = Mathf.Max(strongest, AtmosWind.Sample(sim, coord).magnitude);
                }
            }

            return strongest;
        }

        private static void AssertFlowsEast(AtmosGpuUploader uploader)
        {
            var snapshot = uploader.BuildSnapshot(default);
            Vector2 flow = AtmosCellVisualEncoding.SampleFlow(snapshot.FlowData, snapshot.AtlasBounds, 3f, 2f);
            Assert.That(flow.x, Is.GreaterThan(0.1f));
            Assert.That(Mathf.Abs(flow.y), Is.LessThan(flow.x));
        }

        private static AtmosSimulation OpenBreach(TileMapTestUtilities.MapContext context, out int map)
        {
            AtmosSimulation sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, 3, out map);
            context.Construction.TryClearTile(new Vector3(4, 0, 2), TileLayer.Turf, Direction.North);
            sim.QueueCellRefresh(new TileCoord(map, 4, 2));
            for (int tick = 0; tick < 3; tick++) sim.Tick(AtmosConstants.TickInterval);
            return sim;
        }

        private static void AssertClose(Vector3 actual, Vector3 expected, float tolerance = 0.001f) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(tolerance), $"{actual} vs {expected}");
    }
}
