using NUnit.Framework;
using SS3D.Systems.Liquids;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The waves on deep floor liquid are a height field that moves the liquid's mesh (owner, 2026-12-11: "I want mesh
    /// deformation, not faking it"): a body wading raises the water ahead of it and lowers it behind, a splash runs out as
    /// a wave, walls and shut sides throw waves back, and the water settles again.
    /// </summary>
    public sealed class FloorLiquidWaveTests
    {
        // Every side open, and the bits of FloorLiquidMound.Reaches: 1 +Z, 2 +X, 4 −Z, 8 −X.
        private const byte AllOpen = 15;
        private const byte OpenPlusX = 2;
        private const byte OpenMinusX = 8;

        [Test]
        public void AWave_StopsAtAShutSide()
        {
            using FloorLiquidWaveField field = new(2);
            field.SetTile(0, 0, true, 0);
            field.SetTile(1, 0, true, 0);
            field.Drop(new Vector2(0.5f, 0.5f), 0.05f, 0.2f);

            float moved = 0f;
            for (int step = 0; step < 120; step++)
            {
                field.Step();
                moved = Mathf.Max(moved, Mathf.Abs(field.HeightAt(new Vector2(0.8f, 0.5f))));
            }

            Assert.That(moved, Is.GreaterThan(0.001f), "the wave should run across its own tile");
            Assert.That(MostOn(field, 1, 0), Is.LessThan(1e-6f), "no wave should get past the shut side");
        }

        [Test]
        public void AWave_RunsOnThroughAnOpenSide()
        {
            using FloorLiquidWaveField field = new(2);
            field.SetTile(0, 0, true, OpenPlusX);
            field.SetTile(1, 0, true, OpenMinusX);
            field.Drop(new Vector2(0.5f, 0.5f), 0.05f, 0.2f);

            float reached = 0f;
            for (int step = 0; step < 90; step++)
            {
                field.Step();
                reached = Mathf.Max(reached, MostOn(field, 1, 0));
            }

            Assert.That(reached, Is.GreaterThan(0.001f));
        }

        [Test]
        public void Waves_DieDown()
        {
            using FloorLiquidWaveField field = new(2);
            for (int z = 0; z < 2; z++)
            {
                for (int x = 0; x < 2; x++)
                {
                    field.SetTile(x, z, true, AllOpen);
                }
            }

            field.Drop(new Vector2(1f, 1f), 0.05f, 0.2f);
            for (int step = 0; step < 6 * 60; step++)
            {
                field.Step();
            }

            Assert.That(MostOn(field, 0, 0), Is.LessThan(0.002f));
            Assert.That(MostOn(field, 1, 1), Is.LessThan(0.002f));
        }

        [Test]
        public void ABodyWading_RaisesTheWaterAheadOfIt_AndLowersItBehind()
        {
            using FloorLiquidWaveField field = new(3);
            for (int z = 0; z < 3; z++)
            {
                for (int x = 0; x < 3; x++)
                {
                    field.SetTile(x, z, true, AllOpen);
                }
            }

            Vector2 at = new(1.5f, 1.5f);
            Vector2 velocity = new(1.5f, 0f);
            for (int step = 0; step < 20; step++)
            {
                field.Push(at, velocity, 0.75f);
                field.Step();
                at += velocity * FloorLiquidWaveField.StepSeconds;
            }

            Assert.That(field.HeightAt(at + new Vector2(0.18f, 0f)), Is.GreaterThan(0.002f), "ahead");
            Assert.That(field.HeightAt(at - new Vector2(0.18f, 0f)), Is.LessThan(-0.002f), "behind");
        }

        // The most the surface stands off its rest anywhere on one tile.
        private static float MostOn(FloorLiquidWaveField field, int tileX, int tileZ)
        {
            float most = 0f;
            for (int z = 0; z < FloorLiquidWaveField.CellsPerTile; z++)
            {
                for (int x = 0; x < FloorLiquidWaveField.CellsPerTile; x++)
                {
                    Vector2 at = new((tileX * FloorLiquidWaveField.CellsPerTile + x + 0.5f) * FloorLiquidWaveField.CellSize,
                        (tileZ * FloorLiquidWaveField.CellsPerTile + z + 0.5f) * FloorLiquidWaveField.CellSize);
                    most = Mathf.Max(most, Mathf.Abs(field.HeightAt(at)));
                }
            }

            return most;
        }
    }
}
