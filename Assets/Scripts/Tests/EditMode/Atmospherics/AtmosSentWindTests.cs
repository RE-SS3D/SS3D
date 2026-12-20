using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Visualization;
using UnityEngine;

namespace SS3D.Tests.EditMode.Atmospherics
{
    /// <summary>
    /// <see cref="AtmosSentWind"/>: the server reads the wind a client read from its atlas, as broadcast by the client's seen
    /// tick, rounded as the wire rounds it, and blended as <see cref="AtmosAtlasWind"/> blends it.
    /// </summary>
    public class AtmosSentWindTests
    {
        [SetUp]
        public void SetUp() => AtmosSentWind.Clear();

        [TearDown]
        public void TearDown() => AtmosSentWind.Clear();

        [Test]
        public void ASample_ReadsTheVersionSentByTheSeenTick()
        {
            AtmosSentWind.Sent(Patch(new Vector3(2f, 0f, 0f)), 10);
            AtmosSentWind.Sent(Patch(new Vector3(6f, 0f, 0f)), 20);

            Assert.IsTrue(AtmosSentWind.TrySampleAt(15, new Vector3(5f, 0f, 5f), out Vector3 early));
            Assert.IsTrue(AtmosSentWind.TrySampleAt(20, new Vector3(5f, 0f, 5f), out Vector3 late));

            Assert.AreEqual(2f, early.x, 0.1f);
            Assert.AreEqual(6f, late.x, 0.1f);
        }

        [Test]
        public void BeforeAnyVersion_TheTileIsUnknown()
        {
            AtmosSentWind.Sent(Patch(new Vector3(2f, 0f, 0f)), 10);

            Assert.IsFalse(AtmosSentWind.TrySampleAt(9, new Vector3(5f, 0f, 5f), out _));
            Assert.IsFalse(AtmosSentWind.TrySampleAt(10, new Vector3(40f, 0f, 5f), out _));
        }

        [Test]
        public void ASample_MatchesTheClientsAtlasAfterTheWire()
        {
            AtmosChunkPatch patch = Patch(new Vector3(3.3f, 0f, -1.7f));
            patch.Flow[(5 * AtmosConstants.ChunkSize + 6) * 2] = 0.9f; // one tile blows harder, so the blend matters
            AtmosSentWind.Sent(patch, 10);
            int texels = AtmosChunkPatch.CellCount;
            float[] flow = new float[texels * 2];
            for (int i = 0; i < flow.Length; i++)
            {
                flow[i] = AtmosChunkPatchSerializer.UnpackUnit(AtmosChunkPatchSerializer.PackUnit(patch.Flow[i]));
            }

            Vector3 at = new(5.6f, 0f, 5.3f);
            Assert.IsTrue(AtmosAtlasWind.TrySampleAt(flow, patch.Mask, new Vector4(0f, 0f, AtmosConstants.ChunkSize, AtmosConstants.ChunkSize), at, out Vector3 client));
            Assert.IsTrue(AtmosSentWind.TrySampleAt(10, at, out Vector3 server));

            Assert.AreEqual(client.x, server.x, 1e-5f);
            Assert.AreEqual(client.z, server.z, 1e-5f);
        }

        [Test]
        public void AnEarlierTick_StartsAfresh()
        {
            AtmosSentWind.Sent(Patch(new Vector3(2f, 0f, 0f)), 500);
            AtmosSentWind.Sent(Patch(new Vector3(6f, 0f, 0f)), 5);

            Assert.IsTrue(AtmosSentWind.TrySampleAt(600, new Vector3(5f, 0f, 5f), out Vector3 wind));
            Assert.AreEqual(6f, wind.x, 0.1f);
        }

        [Test]
        public void ADelta_ChangesOnlyItsTiles()
        {
            AtmosSentWind.Sent(Patch(new Vector3(3f, 0f, 0f)), 10);
            AtmosChunkPatch delta = Patch(new Vector3(-6f, 0f, 0f));
            delta.Changed = new ulong[AtmosChunkPatch.ChangedWords];
            for (int x = 0; x < 4; x++)
            {
                for (int z = 0; z < 4; z++)
                    AtmosChunkPatch.Set(delta.Changed, z * AtmosConstants.ChunkSize + x);
            }

            AtmosSentWind.Sent(delta, 11);

            Assert.IsTrue(AtmosSentWind.TrySampleAt(11, new Vector3(1f, 0f, 1f), out Vector3 changed));
            Assert.AreEqual(-6f, changed.x, 0.1f);
            Assert.IsTrue(AtmosSentWind.TrySampleAt(11, new Vector3(10f, 0f, 10f), out Vector3 kept));
            Assert.AreEqual(3f, kept.x, 0.1f, "a tile the delta left out keeps the earlier wind");
        }

        /// <summary>Chunk (0, 0), every tile open air blowing <paramref name="wind"/>.</summary>
        private static AtmosChunkPatch Patch(Vector3 wind)
        {
            AtmosChunkPatch patch = new()
            {
                ChunkKey = Vector2Int.zero,
                Flow = new float[AtmosChunkPatch.CellCount * 2],
                Mask = new byte[AtmosChunkPatch.CellCount],
            };

            for (int i = 0; i < AtmosChunkPatch.CellCount; i++)
            {
                AtmosCellVisualEncoding.PackFlow(AtmosCellVisualEncoding.EncodeFlow(wind), patch.Flow, i);
                patch.Mask[i] = AtmosCellVisualEncoding.MaskSimulated;
            }

            return patch;
        }
    }
}
