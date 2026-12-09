using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests
{
    public class AreaFloorVisualCacheTests
    {
        [Test]
        public void TryGetAreaIdForWorldGrid_ResolvesPositiveChunkLocal()
        {
            var cache = new AreaFloorVisualCache();
            var ids = new ushort[TileConstants.ChunkSize * TileConstants.ChunkSize];
            ids[3 * TileConstants.ChunkSize + 5] = 7;
            cache.SetChunkAreaIds(new Vector2Int(0, 0), ids);

            Assert.IsTrue(cache.TryGetAreaIdForWorldGrid(new Vector2Int(5, 3), out ushort areaId));
            Assert.AreEqual(7, areaId);
        }

        [Test]
        public void TryGetAreaIdForWorldGrid_ResolvesNegativeChunk()
        {
            var cache = new AreaFloorVisualCache();
            var ids = new ushort[TileConstants.ChunkSize * TileConstants.ChunkSize];
            // world grid (-1, -1) → chunk (-1, -1), local (15, 15)
            ids[15 * TileConstants.ChunkSize + 15] = 42;
            cache.SetChunkAreaIds(new Vector2Int(-1, -1), ids);

            Assert.IsTrue(cache.TryGetAreaIdForWorldGrid(new Vector2Int(-1, -1), out ushort areaId));
            Assert.AreEqual(42, areaId);
        }

        [Test]
        public void TryGetAreaIdForWorldGrid_ReturnsFalseForUnassignedTile()
        {
            var cache = new AreaFloorVisualCache();
            var ids = new ushort[TileConstants.ChunkSize * TileConstants.ChunkSize];
            cache.SetChunkAreaIds(Vector2Int.zero, ids);

            Assert.IsFalse(cache.TryGetAreaIdForWorldGrid(Vector2Int.zero, out _));
        }

        [Test]
        public void TryGetAmbienceProfileId_ReturnsFalseWhenNotSet()
        {
            var cache = new AreaFloorVisualCache();
            Assert.IsFalse(cache.TryGetAmbienceProfileId(1, out _));
        }

        [Test]
        public void SetAmbienceProfileId_ThenGet_RoundTrips()
        {
            var cache = new AreaFloorVisualCache();
            cache.SetAmbienceProfileId(3, "engineering_hum");

            Assert.IsTrue(cache.TryGetAmbienceProfileId(3, out string trackId));
            Assert.AreEqual("engineering_hum", trackId);
        }

        [Test]
        public void SetAmbienceProfileId_EmptyTrackId_Clears()
        {
            var cache = new AreaFloorVisualCache();
            cache.SetAmbienceProfileId(3, "engineering_hum");
            cache.SetAmbienceProfileId(3, string.Empty);

            Assert.IsFalse(cache.TryGetAmbienceProfileId(3, out _));
        }

        [Test]
        public void ReplaceProfileIds_ReplacesPreviousEntries()
        {
            var cache = new AreaFloorVisualCache();
            cache.SetAmbienceProfileId(1, "stale_track");

            cache.ReplaceProfileIds(new ushort[] { 2 }, new[] { "medbay_quiet" }, new[] { "cold" });

            Assert.IsFalse(cache.TryGetAmbienceProfileId(1, out _));
            Assert.IsTrue(cache.TryGetAmbienceProfileId(2, out string trackId));
            Assert.AreEqual("medbay_quiet", trackId);
            Assert.IsTrue(cache.TryGetLightProfileId(2, out string lightId));
            Assert.AreEqual("cold", lightId);
        }

        [Test]
        public void ReplaceProfileIds_ToleratesMismatchedOrMissingArrays()
        {
            var cache = new AreaFloorVisualCache();

            cache.ReplaceProfileIds(new ushort[] { 2, 3 }, new[] { "medbay_quiet" }, null);

            Assert.IsFalse(cache.TryGetAmbienceProfileId(2, out _));
            Assert.IsFalse(cache.TryGetLightProfileId(3, out _));
        }
    }
}
