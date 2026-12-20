using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>
    /// The broadcast end to end: tracker, builder, wire and a pure client's atlas, over several ticks. Whatever went out as
    /// deltas, the client's atlas has to match a fresh whole build of the same chunk.
    /// </summary>
    public class AtmosPatchBroadcasterTests
    {
        private const int RoomSize = 4;
        private static readonly int[] OneClient = { 1 };

        private List<GameObject> _instantiated;

        [SetUp]
        public void SetUp()
        {
            _instantiated = new List<GameObject>();
            AtmosSentWind.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            AtmosSentWind.Clear();
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void ADoorClosing_ReachesTheClient_ThroughADelta()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, RoomSize, out int mapId);
            using var broadcaster = new AtmosPatchBroadcaster();
            using var client = new AtmosClientAtlas();
            var deltas = new List<bool>();
            void Send(AtmosChunkPatch patch)
            {
                deltas.Add(patch.IsDelta);
                client.ApplyChunkPatch(RoundTrip(patch));
            }

            simulation.Tick(AtmosConstants.TickInterval);
            broadcaster.Broadcast(simulation, OneClient, 1, Send);
            Assert.That(deltas, Is.EqualTo(new[] { false }), "the chunk goes out whole first");

            // Gas moving beside it, so the room is active when the door shuts.
            TileCoord door = AtmosTestFixtures.InteriorCoord(mapId, RoomSize);
            simulation.SetTemperature(new TileCoord(mapId, AtmosTestFixtures.InteriorOrigin, AtmosTestFixtures.InteriorOrigin), 600f);
            simulation.Tick(AtmosConstants.TickInterval);
            broadcaster.Broadcast(simulation, OneClient, 2, Send);

            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(door.Grid.x, 0, door.Grid.y));
            simulation.UpdateCell(door);
            for (uint tick = 3; tick < 6; tick++)
            {
                simulation.Tick(AtmosConstants.TickInterval);
                broadcaster.Broadcast(simulation, OneClient, tick, Send);
            }

            Assert.That(deltas.GetRange(1, deltas.Count - 1), Is.All.True, "after the first, only deltas");
            using var fresh = new AtmosClientAtlas();
            simulation.TryGetChunkIndex(Vector2Int.zero, out int chunkIndex);
            fresh.ApplyChunkPatch(RoundTrip(new AtmosChunkPatchBuilder().Build(simulation, chunkIndex, Vector2Int.zero, advanceFire: false)));

            AtmosRenderContext.Snapshot sent = client.BuildSnapshot(GasVisualProfileBuilder.CoreDefaults);
            AtmosRenderContext.Snapshot whole = fresh.BuildSnapshot(GasVisualProfileBuilder.CoreDefaults);
            Assert.AreEqual(AtmosCellVisualEncoding.MaskBlocked, MaskAt(whole, door), "the door cell is blocked now");
            Assert.AreEqual(MaskAt(whole, door), MaskAt(sent, door), "and the client heard of it");
            CollectionAssert.AreEqual(whole.MaskData, sent.MaskData, "every cell's shape matches a whole build");
        }

        [Test]
        public void ANewObserver_GetsEveryChunkWholeAgain()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, RoomSize, out int mapId);
            using var broadcaster = new AtmosPatchBroadcaster();
            var deltas = new List<bool>();
            void Send(AtmosChunkPatch patch) => deltas.Add(patch.IsDelta);
            TileCoord warmed = AtmosTestFixtures.InteriorCoord(mapId, RoomSize);

            simulation.Tick(AtmosConstants.TickInterval);
            broadcaster.Broadcast(simulation, OneClient, 1, Send);
            simulation.SetTemperature(warmed, 600f);
            simulation.Tick(AtmosConstants.TickInterval);
            broadcaster.Broadcast(simulation, OneClient, 2, Send);
            Assert.That(deltas, Is.EqualTo(new[] { false, true }));

            simulation.SetTemperature(warmed, 900f);
            simulation.Tick(AtmosConstants.TickInterval);
            broadcaster.Broadcast(simulation, new[] { 1, 2 }, 3, Send);
            Assert.That(deltas, Is.EqualTo(new[] { false, true, false }), "client 2 joined: whole again");
        }

        [Test]
        public void NoRemoteClient_SendsNothing()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, RoomSize, out _);
            using var broadcaster = new AtmosPatchBroadcaster();
            int sent = 0;

            simulation.Tick(AtmosConstants.TickInterval);
            broadcaster.Broadcast(simulation, Array.Empty<int>(), 1, _ => sent++);

            Assert.AreEqual(0, sent);
            Assert.AreEqual(0, broadcaster.LastPatchBytes);
        }

        private static byte MaskAt(AtmosRenderContext.Snapshot snapshot, TileCoord coord) =>
            snapshot.MaskData[(coord.Grid.y - (int)snapshot.AtlasBounds.y) * (int)snapshot.AtlasBounds.z + coord.Grid.x - (int)snapshot.AtlasBounds.x];

        private static AtmosChunkPatch RoundTrip(AtmosChunkPatch patch)
        {
            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteAtmosChunkPatch(patch);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            AtmosChunkPatch received = reader.ReadAtmosChunkPatch();
            reader.Store();
            writer.Store();
            return received;
        }
    }
}
