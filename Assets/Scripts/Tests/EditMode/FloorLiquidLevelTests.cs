using NUnit.Framework;
using SS3D.Systems.Liquids;
using Unity.Collections;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// How high a deep pool stands: liquid a tile holds over its film raises it, up to belly deep (owner, 2026-12-11:
    /// "more extreme, thinking belly deep"), and walls hold it in so a flooded room is level into its corners. It ends
    /// inside a wall or a shut door rather than short of it, and runs on through a doorway without a step (owner,
    /// 2026-12-11: "a straight end on the water mesh, just a water wall that floats"). Over a side it spills into space
    /// it runs on out over the void as a sheet of itself (owner, 2026-12-11: "more like the tile one").
    /// </summary>
    public sealed class FloorLiquidLevelTests
    {
        private const float Level = 0.5f;

        // Vertices along a side: the one nearest the tile's middle, the last on the tile and the first past it.
        private const int Middle = FloorLiquidCells.Side / 2;
        private const int Last = FloorLiquidCells.Side - 1;
        private const int Beyond = FloorLiquidCells.Side;

        [Test]
        public void APool_StandsHigher_ForWhatItHoldsOverItsFilm_UpToTheMost()
        {
            FloorLiquidCatalog catalog = ScriptableObject.CreateInstance<FloorLiquidCatalog>();
            try
            {
                catalog.FilmLitres = 1.2f;
                catalog.LevelPerLitre = 0.04f;
                catalog.MostLevel = 0.9f;

                Assert.That(FloorLiquidMound.Level(catalog, 1.2f, 1f), Is.EqualTo(0f), "a film lies flat");
                Assert.That(FloorLiquidMound.Level(catalog, 4.2f, 1f), Is.EqualTo(0.12f).Within(1e-5f));
                Assert.That(FloorLiquidMound.Level(catalog, 2.4f, 2f), Is.EqualTo(0f), "a liquid twice as thick keeps twice the film");
                Assert.That(FloorLiquidMound.Level(catalog, 500f, 1f), Is.EqualTo(0.9f).Within(1e-6f));
            }
            finally
            {
                Object.DestroyImmediate(catalog);
            }
        }

        // Owner, 2026-12-11: wading through deep liquid slows you.
        [Test]
        public void Wading_SlowsWithDepth_ToTheDeepestSpeedBellyDeep()
        {
            FloorLiquidCatalog catalog = ScriptableObject.CreateInstance<FloorLiquidCatalog>();
            try
            {
                catalog.DeepestWadeLevel = 0.9f;
                catalog.DeepestWadeSpeed = 0.4f;

                Assert.That(FloorLiquidWading.SpeedFactorAt(catalog, 0f), Is.EqualTo(1f), "a film");
                Assert.That(FloorLiquidWading.SpeedFactorAt(catalog, 0.45f), Is.EqualTo(0.7f).Within(1e-5f), "knee deep");
                Assert.That(FloorLiquidWading.SpeedFactorAt(catalog, 0.9f), Is.EqualTo(0.4f).Within(1e-5f), "belly deep");
                Assert.That(FloorLiquidWading.SpeedFactorAt(catalog, 5f), Is.EqualTo(0.4f).Within(1e-5f), "never slower");
            }
            finally
            {
                Object.DestroyImmediate(catalog);
            }
        }

        [Test]
        public void ALiquid_ReachesACornerTile_RoundEitherSide()
        {
            Assert.That(FloorLiquidMound.Reaches(2, 1, 0, 1, 1), Is.True, "out +X, then +Z from the tile there");
            Assert.That(FloorLiquidMound.Reaches(1, 0, 2, 1, 1), Is.True, "out +Z, then +X from the tile there");
            Assert.That(FloorLiquidMound.Reaches(2, 0, 0, 1, 1), Is.False, "the tile along X is shut toward the corner");
            Assert.That(FloorLiquidMound.Reaches(0, 15, 15, 1, 1), Is.False, "shut in");
            Assert.That(FloorLiquidMound.Reaches(15, 0, 0, 2, 0), Is.False, "no further than the tiles round it");
        }

        [Test]
        public void ADeepPool_ShutInByWalls_StandsLevelIntoItsCorners()
        {
            float[] depths = Draw(new Pool(0, 0, Level, 0));

            Assert.That(DepthAt(depths, Middle, Middle), Is.EqualTo(Level).Within(0.01f), "the middle");
            Assert.That(DepthAt(depths, 0, 0), Is.GreaterThan(Level * 0.95f), "a corner");
            Assert.That(DepthAt(depths, Last, Middle), Is.GreaterThan(Level * 0.95f), "against a wall");
        }

        // The tile beside a shut-in pool, drawn: its cells nearest the pool are past the pool's wall or shut door.
        [Test]
        public void ADeepPool_RunsOnPastItsWall_ToEndInsideIt()
        {
            float[] depths = Draw(new Pool(-1, 0, Level, 0));

            Assert.That(DepthAt(depths, 0, Middle), Is.GreaterThan(Level * 0.95f), "just past the wall");
            Assert.That(DepthAt(depths, 3, Middle), Is.GreaterThan(Level * 0.95f), "an airlock's panel stands this far in");
            Assert.That(DepthAt(depths, 4, Middle), Is.GreaterThan(Level * 0.95f));
            Assert.That(DepthAt(depths, Middle, Middle), Is.EqualTo(0f), "and no further than the middle of it");
        }

        // Owner, 2026-12-11: "weird seams in between tiles on the walls. the liquid just dips down". A corridor of deep pools
        // along Z, walled at ±X: the level stays up against the wall and inside it across every tile's side.
        [Test]
        public void ADeepCorridor_StaysLevelAlongItsWall_AcrossItsTiles()
        {
            float[] depths = Draw(new Pool(0, -1, Level, 5), new Pool(0, 0, Level, 5), new Pool(0, 1, Level, 5));

            foreach (int z in new[] { 0, Middle, Last, Beyond })
            {
                Assert.That(DepthAt(depths, Last, z), Is.GreaterThan(Level * 0.95f), $"against the wall, row {z}");
                Assert.That(DepthAt(depths, Beyond, z), Is.GreaterThan(Level * 0.95f), $"inside it, row {z}");
            }
        }

        // An edge (a window on it) shuts the pool in, with floor beyond it: none of the level shows on the other side.
        [Test]
        public void ADeepPool_ShutInByAnEdge_StopsJustPastIt()
        {
            float[] depths = Draw(new Pool(-1, 0, Level, 0, solid: 0));

            Assert.That(DepthAt(depths, 0, Middle), Is.GreaterThan(Level * 0.95f), "at the edge");
            Assert.That(DepthAt(depths, 1, Middle), Is.EqualTo(0f), "and not beyond it");
        }

        // A doorway (walls along X) full to its level, opening at +Z onto a floor whose pool stands lower.
        [Test]
        public void ADeepPool_RunsThroughADoorway_WithoutAStep()
        {
            float[] depths = Draw(new Pool(0, 0, Level, 5), new Pool(0, 1, Level * 0.4f, 15));

            float inside = DepthAt(depths, Middle, Last) - DepthAt(depths, Middle, Last - 1);
            float across = DepthAt(depths, Middle, Beyond) - DepthAt(depths, Middle, Last);
            Assert.That(DepthAt(depths, Middle, Middle), Is.GreaterThan(DepthAt(depths, Middle, Beyond)), "it falls toward the lower pool");
            Assert.That(Mathf.Abs(across), Is.LessThan(Mathf.Abs(inside) * 2f + 0.005f), "and no more at the doorway's side");
        }

        [Test]
        public void ADeepPool_OnOpenFloor_SinksToItsEdge()
        {
            float[] depths = Draw(new Pool(0, 0, Level, 15));

            Assert.That(DepthAt(depths, Middle, Middle), Is.EqualTo(Level).Within(0.01f), "the middle");
            Assert.That(DepthAt(depths, 0, 0), Is.LessThan(Level * 0.5f), "no wall holds the corner");
            Assert.That(DepthAt(depths, Beyond, Beyond), Is.LessThan(0.01f), "past it lies the thin mound alone");
        }

        // The drawn tile is space, and the pool on the tile behind it spills over into it (+Z).
        [Test]
        public void APool_SpillingIntoSpace_RunsOnOverTheVoid_ThinningAway()
        {
            float[] depths = Draw(true, new[] { new Pool(0, -1, Level, 0, 1) });

            float near = DepthAt(depths, Middle, 0);
            float halfway = DepthAt(depths, Middle, Middle);
            Assert.That(near, Is.GreaterThan(Level * 0.25f), "it leaves the floor drawn down, but without a step");
            Assert.That(halfway, Is.LessThan(near).And.GreaterThan(0f), "and thins as it goes");
            Assert.That(DepthAt(depths, Middle, Beyond), Is.GreaterThan(0f).And.LessThan(halfway), "on into the tile beyond");
        }

        // The same pool spilling into space (+Z), drawn on the first tile out and on the second, past it.
        [Test]
        public void APool_SpillingIntoSpace_RunsOnOverASecondTile_AndIsGoneBeforeItsFarSide()
        {
            Pool[] pools = { new Pool(0, -1, Level, 0, 1) };
            float[] first = Draw(true, pools);
            float[] second = Draw(true, pools, 1);

            Assert.That(DepthAt(second, Middle, 0), Is.EqualTo(DepthAt(first, Middle, Beyond)).Within(1e-5f),
                "the second tile's part goes on from the first's without a step");
            Assert.That(DepthAt(second, Middle, Middle), Is.LessThan(DepthAt(second, Middle, 0)), "thinning");
            Assert.That(DepthAt(second, Middle, Last), Is.EqualTo(0f), "and gone before the far side");
        }

        [Test]
        public void APool_ThatDoesNotSpill_LeavesTheVoidBesideItDry()
        {
            float[] depths = Draw(true, new[] { new Pool(0, -1, Level, 0) });

            Assert.That(DepthAt(depths, Middle, 0), Is.EqualTo(0f));
        }

        private static float DepthAt(float[] depths, int x, int z)
        {
            return depths[z * FloorLiquidMeshJob.VertexSide + x];
        }

        // One chunk on its own, its tile at (0, drawnZ), with deep pools in the middles of the tiles round it, as wide as a
        // pool gets. Every tile is floor, or every tile but those with a pool on them is space.
        private static float[] Draw(params Pool[] pools) => Draw(false, pools);

        private static float[] Draw(bool overSpace, Pool[] pools, int drawnZ = 0)
        {
            NativeArray<int> around = new(9, Allocator.TempJob);
            NativeArray<float> baseY = new(1, Allocator.TempJob);
            NativeArray<float2> origin = new(1, Allocator.TempJob);
            NativeArray<float2> offset = new(1, Allocator.TempJob);
            NativeArray<FloorLiquidBlob> blobs = new(FloorLiquidCells.Sources, Allocator.TempJob);
            NativeArray<int> allowed = new(FloorLiquidCells.CellTiles, Allocator.TempJob);
            // Slot 0 is the drawn tile's ground, slot 1 a floor's.
            NativeArray<float> ground = new(FloorLiquidCells.CellCount * 2, Allocator.TempJob);
            NativeArray<FloorLiquidVertex> vertices = new(FloorLiquidMeshJob.VertexCount, Allocator.TempJob);
            NativeArray<float3> extents = new(1, Allocator.TempJob);
            NativeArray<FloorLiquidMeshJob.Cell> scratch = new(JobsUtility.ThreadIndexCount * FloorLiquidMeshJob.ScratchCells, Allocator.TempJob);
            try
            {
                // Over space the tiles round it are space too, but for those with a pool; else they are left unsampled,
                // which counts as floor.
                for (int i = 0; i < 9; i++)
                {
                    around[i] = i == 4 ? 0 : !overSpace ? -1 : HasPool(pools, i % 3 - 1, i / 3 - 1 + drawnZ) ? 1 : 0;
                }

                for (int i = 0; i < ground.Length; i++)
                {
                    ground[i] = overSpace && i < FloorLiquidCells.CellCount ? FloorLiquidCells.NoGround : 0f;
                }

                origin[0] = new float2(-0.5f, drawnZ - 0.5f);
                foreach (Pool pool in pools)
                {
                    int b = (pool.Z - drawnZ + 2) * 5 + pool.X + 2;
                    blobs[b] = new FloorLiquidBlob
                    {
                        Centre = new float2(pool.X, pool.Z), Radius = 1.48f, Stretch = 1f, Level = pool.Level, Open = pool.Open,
                        Spill = pool.Spill, Solid = pool.Solid,
                    };
                    for (int vz = -1; vz <= 1; vz++)
                    {
                        for (int vx = -1; vx <= 1; vx++)
                        {
                            byte besideX = OpenAt(pools, vx, pool.Z);
                            byte besideZ = OpenAt(pools, pool.X, vz + drawnZ);
                            if (FloorLiquidMound.Reaches(pool.Open, besideX, besideZ, vx - pool.X, vz + drawnZ - pool.Z))
                            {
                                allowed[(vz + 1) * 3 + vx + 1] |= 1 << b;
                            }
                        }
                    }
                }

                new FloorLiquidMeshJob
                {
                    Around = around,
                    BaseY = baseY,
                    Origin = origin,
                    Offset = offset,
                    Blobs = blobs,
                    Allowed = allowed,
                    Ground = ground,
                    Vertices = vertices,
                    Extents = extents,
                    Scratch = scratch,
                    PeakDepth = 0.0025f,
                    LevelFrom = 0.6f,
                    NormalExaggeration = 10f,
                }.Run(1);

                float[] depths = new float[FloorLiquidMeshJob.VertexCount];
                for (int i = 0; i < depths.Length; i++)
                {
                    depths[i] = vertices[i].Data.x;
                }

                return depths;
            }
            finally
            {
                around.Dispose();
                baseY.Dispose();
                origin.Dispose();
                offset.Dispose();
                blobs.Dispose();
                allowed.Dispose();
                ground.Dispose();
                vertices.Dispose();
                extents.Dispose();
                scratch.Dispose();
            }
        }

        private static bool HasPool(Pool[] pools, int x, int z)
        {
            foreach (Pool pool in pools)
            {
                if (pool.X == x && pool.Z == z)
                {
                    return true;
                }
            }

            return false;
        }

        private static byte OpenAt(Pool[] pools, int x, int z)
        {
            foreach (Pool pool in pools)
            {
                if (pool.X == x && pool.Z == z)
                {
                    return pool.Open;
                }
            }

            return 0;
        }

        // A tile's pool: its tile from the drawn one, how high it stands, its open sides (1 +Z, 2 +X, 4 −Z, 8 −X), the sides
        // it spills into space over, and the sides shut by a wall or a door, the same way: by default all the shut sides.
        private readonly struct Pool
        {
            public readonly int X;
            public readonly int Z;
            public readonly float Level;
            public readonly byte Open;
            public readonly byte Spill;
            public readonly byte Solid;

            public Pool(int x, int z, float level, byte open, byte spill = 0, int solid = -1)
            {
                X = x;
                Z = z;
                Level = level;
                Open = open;
                Spill = spill;
                Solid = solid >= 0 ? (byte)solid : (byte)(15 & ~open & ~spill);
            }
        }
    }
}
