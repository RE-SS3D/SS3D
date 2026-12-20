using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Atmospherics.Visualization;
using System;
using UnityEngine;

namespace EditorTests.Atmospherics
{
    public class AtmosChunkPatchSerializerTests
    {
        [Test]
        public void AtmosChunkPatchSerializer_RoundTrips()
        {
            AtmosChunkPatch original = CreatePatch();

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteAtmosChunkPatch(original);

            ArraySegment<byte> segment = writer.GetArraySegment();
            Assert.That(segment.Count, Is.LessThanOrEqualTo(AtmosChunkPatchSerializer.MeasureBytes(original)), "the byte budget counts at least what goes out");
            Assert.That(segment.Count, Is.LessThanOrEqualTo(AtmosChunkPatch.WireBytes + 24), "noise costs little more than raw");
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            AtmosChunkPatch roundTripped = reader.ReadAtmosChunkPatch();
            Assert.IsFalse(roundTripped.IsDelta);

            Assert.AreEqual(original.MapId, roundTripped.MapId);
            Assert.AreEqual(original.ChunkKey, roundTripped.ChunkKey);
            Assert.AreEqual(AtmosChunkPatch.CellCount, roundTripped.Pressure.Length);
            Assert.AreEqual(AtmosChunkPatch.CellCount, roundTripped.Temperature.Length);
            Assert.AreEqual(AtmosChunkPatch.CellCount, roundTripped.Composition.Length);
            Assert.AreEqual(AtmosChunkPatch.CellCount * 2, roundTripped.Flow.Length);
            Assert.AreEqual(AtmosChunkPatch.CellCount, roundTripped.FireIntensity.Length);
            Assert.AreEqual(AtmosChunkPatch.CellCount, roundTripped.Mask.Length);

            for (int i = 0; i < AtmosChunkPatch.CellCount; i++)
            {
                Assert.AreEqual(original.Pressure[i], roundTripped.Pressure[i], original.Pressure[i] / 1000f);
                Assert.AreEqual(original.Temperature[i], roundTripped.Temperature[i], original.Temperature[i] / 1000f);
                Assert.AreEqual(original.Composition[i], roundTripped.Composition[i]);
                Assert.AreEqual(original.FireIntensity[i], roundTripped.FireIntensity[i], 0.5f / 254f);
                Assert.AreEqual(original.Mask[i], roundTripped.Mask[i]);
                Assert.AreEqual(original.Vapour[i], roundTripped.Vapour[i]);
            }

            for (int i = 0; i < AtmosChunkPatch.CellCount * 2; i++)
                Assert.AreEqual(original.Flow[i], roundTripped.Flow[i], 0.5f / 254f);

            reader.Store();
            writer.Store();
        }

        [Test]
        public void AUniformChunk_IsAFewBytesAChannel()
        {
            AtmosChunkPatch patch = CreatePatch();
            for (int i = 0; i < AtmosChunkPatch.CellCount; i++)
            {
                patch.Pressure[i] = 101.325f;
                patch.Temperature[i] = 293.15f;
                patch.Composition[i] = new Color32(200, 50, 0, 0);
                patch.Vapour[i] = 0;
                patch.Flow[i * 2] = 0.5f;
                patch.Flow[i * 2 + 1] = 0.5f;
                patch.FireIntensity[i] = 0f;
                patch.Mask[i] = AtmosCellVisualEncoding.MaskSimulated;
            }

            AtmosChunkPatch roundTripped = RoundTrip(patch, out int bytes);

            Assert.That(bytes, Is.LessThan(64), "a room at rest");
            AssertCellsMatch(patch, roundTripped);
        }

        [Test]
        public void LongRunsAndLongNoise_RoundTrip()
        {
            AtmosChunkPatch patch = CreatePatch();
            // 200 equal cells (past one run's 129), then pairs; the mask is noise for 150 cells (past one literal's 128), then equal.
            for (int i = 0; i < AtmosChunkPatch.CellCount; i++)
            {
                patch.Pressure[i] = i < 200 ? 50f : 60f + (i / 2);
                patch.Mask[i] = i < 150 ? (byte)(i % 7) : (byte)3;
            }

            AtmosChunkPatch roundTripped = RoundTrip(patch, out _);

            AssertCellsMatch(patch, roundTripped);
        }

        [Test]
        public void ADelta_CarriesOnlyItsCells()
        {
            AtmosChunkPatch patch = CreatePatch();
            patch.Changed = new ulong[AtmosChunkPatch.ChangedWords];
            int[] cells = { 3, 70, 200, 255 };
            foreach (int cell in cells)
                AtmosChunkPatch.Set(patch.Changed, cell);

            AtmosChunkPatch roundTripped = RoundTrip(patch, out int bytes);

            Assert.IsTrue(roundTripped.IsDelta);
            CollectionAssert.AreEqual(patch.Changed, roundTripped.Changed);
            Assert.That(bytes, Is.LessThan(128), "four cells, not a chunk");
            foreach (int cell in cells)
            {
                Assert.AreEqual(patch.Pressure[cell], roundTripped.Pressure[cell], patch.Pressure[cell] / 1000f);
                Assert.AreEqual(patch.Composition[cell], roundTripped.Composition[cell]);
                Assert.AreEqual(patch.Mask[cell], roundTripped.Mask[cell]);
                Assert.AreEqual(patch.Flow[cell * 2 + 1], roundTripped.Flow[cell * 2 + 1], 0.5f / 254f);
            }

            Assert.AreEqual(0f, roundTripped.Pressure[4], "a cell the delta doesn't carry");
        }

        private static AtmosChunkPatch RoundTrip(AtmosChunkPatch patch, out int bytes)
        {
            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteAtmosChunkPatch(patch);
            ArraySegment<byte> segment = writer.GetArraySegment();
            bytes = segment.Count;
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            AtmosChunkPatch roundTripped = reader.ReadAtmosChunkPatch();
            Assert.AreEqual(0, reader.Remaining, "reads exactly what was written");
            reader.Store();
            writer.Store();
            return roundTripped;
        }

        private static void AssertCellsMatch(AtmosChunkPatch expected, AtmosChunkPatch actual)
        {
            for (int i = 0; i < AtmosChunkPatch.CellCount; i++)
            {
                Assert.AreEqual(Mathf.HalfToFloat(Mathf.FloatToHalf(expected.Pressure[i])), actual.Pressure[i], $"pressure {i}");
                Assert.AreEqual(Mathf.HalfToFloat(Mathf.FloatToHalf(expected.Temperature[i])), actual.Temperature[i], $"temperature {i}");
                Assert.AreEqual(expected.Composition[i], actual.Composition[i], $"composition {i}");
                Assert.AreEqual(expected.Vapour[i], actual.Vapour[i], $"vapour {i}");
                Assert.AreEqual(expected.Mask[i], actual.Mask[i], $"mask {i}");
                Assert.AreEqual(expected.FireIntensity[i], actual.FireIntensity[i], 0.5f / 254f, $"fire {i}");
                Assert.AreEqual(expected.Flow[i * 2], actual.Flow[i * 2], 0.5f / 254f, $"flow x {i}");
                Assert.AreEqual(expected.Flow[i * 2 + 1], actual.Flow[i * 2 + 1], 0.5f / 254f, $"flow z {i}");
            }
        }

        private static AtmosChunkPatch CreatePatch()
        {
            var patch = new AtmosChunkPatch
            {
                MapId = 3,
                ChunkKey = new Vector2Int(2, -1),
                Pressure = new float[AtmosChunkPatch.CellCount],
                Temperature = new float[AtmosChunkPatch.CellCount],
                Composition = new Color32[AtmosChunkPatch.CellCount],
                Vapour = new byte[AtmosChunkPatch.CellCount],
                Flow = new float[AtmosChunkPatch.CellCount * 2],
                FireIntensity = new float[AtmosChunkPatch.CellCount],
                Mask = new byte[AtmosChunkPatch.CellCount],
            };

            for (int i = 0; i < AtmosChunkPatch.CellCount; i++)
            {
                patch.Pressure[i] = 101.325f + i * 0.1f;
                patch.Temperature[i] = 293.15f + i * 0.2f;
                patch.Composition[i] = new Color32((byte)(i % 256), (byte)((i * 3) % 256), (byte)((i * 7) % 256), (byte)((i * 11) % 256));
                patch.FireIntensity[i] = (i % 10) * 0.1f;
                patch.Mask[i] = (byte)(i % 4);
                patch.Vapour[i] = (byte)((i * 5) % 256);
                patch.Flow[i * 2] = 0.5f + (i % 5) * 0.01f;
                patch.Flow[i * 2 + 1] = 0.5f - (i % 5) * 0.01f;
            }

            return patch;
        }
    }
}
