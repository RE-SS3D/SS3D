using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests
{
    /// <summary>The registries of tiles keep the same cell of two maps apart (TECH_DEBT §1.39).</summary>
    public sealed class CellMapTests
    {
        private static readonly TileCoord OnStation = new(0, 5, 3);
        private static readonly TileCoord OnShuttle = new(1, 5, 3);

        [Test]
        public void TheSameCellOfTwoMaps_IsTwoEntries()
        {
            CellMap<string> map = new() { [OnStation] = "station", [OnShuttle] = "shuttle" };

            Assert.AreEqual(2, map.Count);
            Assert.AreEqual("station", map[OnStation]);
            Assert.IsTrue(map.Remove(OnStation, out string removed));
            Assert.AreEqual("station", removed);
            Assert.IsFalse(map.TryGetValue(OnStation, out _));
            Assert.AreEqual("shuttle", map[OnShuttle], "the shuttle's stays");
            Assert.AreEqual(1, map.Clear(), "a reset reports what it found");
            Assert.AreEqual(0, map.Count);
        }

        [TestCase(0, 0, 0, 0)]
        [TestCase(15, 16, 0, 16)]
        [TestCase(-1, -16, -16, -16)]
        [TestCase(-17, 31, -32, 16)]
        public void BlockOf_IsTheBlocksLowestTile_OnTheSameMap(int x, int y, int blockX, int blockY)
        {
            Assert.AreEqual(new TileCoord(2, blockX, blockY), new TileCoord(2, x, y).BlockOf(16));
        }

        [Test]
        public void WallPanels_OfTwoMaps_AreFoundOnTheirOwn()
        {
            StubWall station = new();
            StubWall shuttle = new();
            WallPanelSides.Register(OnStation, station);
            WallPanelSides.Register(OnShuttle, shuttle);
            try
            {
                Assert.AreSame(station, WallPanelSides.At(OnStation));
                Assert.AreSame(shuttle, WallPanelSides.At(OnShuttle));
                WallPanelSides.Unregister(OnShuttle, shuttle);
                Assert.AreSame(station, WallPanelSides.At(OnStation), "the shuttle's wall going leaves the station's");
            }
            finally
            {
                WallPanelSides.Unregister(OnStation, station);
                WallPanelSides.Unregister(OnShuttle, shuttle);
            }
        }

        [Test]
        public void SentWind_OfAnotherMap_IsNotTheStations()
        {
            AtmosSentWind.Clear();
            try
            {
                AtmosChunkPatch patch = new()
                {
                    MapId = 1,
                    ChunkKey = Vector2Int.zero,
                    Flow = new float[AtmosChunkPatch.CellCount * 2],
                    Mask = new byte[AtmosChunkPatch.CellCount],
                };
                Array.Fill(patch.Flow, 0.8f);
                Array.Fill(patch.Mask, AtmosCellVisualEncoding.MaskSimulated);

                AtmosSentWind.Sent(patch, 10);
                Assert.IsFalse(AtmosSentWind.TrySampleAt(10, new Vector3(5f, 0f, 5f), out _), "only the shuttle's was sent");

                patch.MapId = 0;
                AtmosSentWind.Sent(patch, 10);
                Assert.IsTrue(AtmosSentWind.TrySampleAt(10, new Vector3(5f, 0f, 5f), out _));
            }
            finally
            {
                AtmosSentWind.Clear();
            }
        }

        [Test]
        public void AWetTile_CarriesItsMapOverTheWire()
        {
            PooledWriter writer = WriterPool.Retrieve();
            Generated("GeneratedWriters___Internal", typeof(void), typeof(Writer), typeof(FloorLiquidTileSnapshot))
                .Invoke(null, new object[] { writer, new FloorLiquidTileSnapshot { Tile = OnShuttle, Litres = 2f } });
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            FloorLiquidTileSnapshot read = (FloorLiquidTileSnapshot)Generated("GeneratedReaders___Internal", typeof(FloorLiquidTileSnapshot), typeof(Reader))
                .Invoke(null, new object[] { reader });
            reader.Store();
            writer.Store();

            Assert.AreEqual(OnShuttle, read.Tile);
            Assert.AreEqual(2f, read.Litres);
        }

        [Test]
        public void PlacedBalls_OnTheSameCellOfTwoMaps_AreTwo()
        {
            FloatingLiquids balls = new();
            balls.Add(OnStation, 0f, 1, 5f);
            balls.Add(OnShuttle, 0f, 1, 3f);
            List<FloatingLiquidSnapshot> sent = new();

            Assert.IsTrue(balls.TakeChanges(sent));
            Assert.AreEqual(2, sent.Count);
            Assert.AreEqual(5f, balls.LitresAt(OnStation), 0.001f);
            Assert.AreEqual(3f, balls.LitresAt(OnShuttle), 0.001f);
        }

        /// <summary>FishNet's generated serializer itself: Write and Read only find it once a player or Play Mode has loaded.</summary>
        private static MethodInfo Generated(string type, Type returns, params Type[] takes) =>
            typeof(FloorLiquidTileSnapshot).Assembly.GetType("FishNet.Serializing.Generated." + type, true)
                .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Single(method => method.ReturnType == returns
                    && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(takes));

        private sealed class StubWall : IWallPanelSides
        {
            public uint Sides => 0;

            public Transform transform => null;

            public WallPanelKind Get(int side) => WallPanelKind.None;

            public bool IsOpen(int side) => false;

            public int PanelGroup(int side) => 0;

            public int SideToward(Vector3 from) => -1;

            public void ServerSetSides(uint sides)
            {
            }

            public void SetPreview(uint sides)
            {
            }

            public void ClearPreview()
            {
            }
        }
    }
}
