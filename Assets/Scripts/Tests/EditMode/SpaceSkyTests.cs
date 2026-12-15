using NUnit.Framework;
using SS3D.Systems.SpaceSky;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The round's space sky and the starlight on the station (rendering-lighting.md §9): every client rolls the same sky
    /// from the same seed, the body is never overhead, the star lights from above, and starlight spills two tiles off open
    /// space through windows but not through walls, as /tg/'s space turfs do.
    /// </summary>
    public sealed class SpaceSkyTests
    {
        private const int Seeds = 400;

        [Test]
        public void TheSameSeedGivesTheSameSky()
        {
            SpaceSkyTuning tuning = new();
            SpaceSkyLook first = SpaceSkyRecipe.Roll(918273, tuning);
            SpaceSkyLook second = SpaceSkyRecipe.Roll(918273, tuning);

            Assert.AreEqual(first.Description, second.Description);
            Assert.AreEqual(first.BodyDirection, second.BodyDirection);
            Assert.AreEqual(first.NebulaA, second.NebulaA);
            Assert.AreEqual(first.KeyLightDirection, second.KeyLightDirection);
        }

        [Test]
        public void EachRoundOfEachServerGetsItsOwnSeed()
        {
            const long started = 1_765_000_000L;
            Assert.AreNotEqual(SpaceSkyRecipe.RoundSeed(started, 1), SpaceSkyRecipe.RoundSeed(started, 2), "next round");
            Assert.AreNotEqual(SpaceSkyRecipe.RoundSeed(started, 1), SpaceSkyRecipe.RoundSeed(started + 60, 1), "another server's round 1");
            Assert.AreEqual(SpaceSkyRecipe.RoundSeed(started, 3), SpaceSkyRecipe.RoundSeed(started, 3), "every client agrees");
        }

        [Test]
        public void TheBodyIsNeverOverheadAndTheStarLightsFromAbove()
        {
            SpaceSkyTuning tuning = new();
            float highest = -Mathf.Sin(tuning.MinDepression * Mathf.Deg2Rad) + 1e-4f;
            float lowest = -Mathf.Sin(tuning.MaxDepression * Mathf.Deg2Rad) - 1e-4f;
            for (int seed = 0; seed < Seeds; seed++)
            {
                SpaceSkyLook look = SpaceSkyRecipe.Roll(seed, tuning);
                Assert.That(look.BodyDirection.y, Is.InRange(lowest, highest), $"seed {seed}: the body sits below the deck");
                Assert.Greater(look.KeyLightDirection.y, 0.45f, $"seed {seed}: starlight falls on the tops the camera sees");
                Assert.AreEqual(1f, look.BodyDirection.magnitude, 1e-4f);
                if (look.HasMoon)
                {
                    Assert.Less(look.MoonDirection.y, 0f, $"seed {seed}: the moon is below the deck too");
                    float apart = Vector3.Angle(look.BodyDirection, look.MoonDirection) * Mathf.Deg2Rad;
                    Assert.Greater(apart, look.BodyAngularRadius + look.MoonAngularRadius, $"seed {seed}: the moon is clear of the body");
                }
            }
        }

        [Test]
        public void EveryKindOfSkyComesUpAndGasGiantsMostOften()
        {
            SpaceSkyTuning tuning = new();
            int[] counts = new int[4];
            for (int seed = 0; seed < Seeds; seed++)
            {
                counts[(int)SpaceSkyRecipe.Roll(SpaceSkyRecipe.RoundSeed(1_765_000_000L, seed), tuning).Body]++;
            }

            for (int kind = 0; kind < counts.Length; kind++)
            {
                Assert.Greater(counts[kind], Seeds / 20, $"{(SpaceBodyKind)kind} comes up");
            }

            Assert.Greater(counts[(int)SpaceBodyKind.GasGiant], counts[(int)SpaceBodyKind.Star], "weights hold");
        }

        [Test]
        public void ForcingTheBodyKeepsTheRoundsNebulaAndSide()
        {
            SpaceSkyTuning tuning = new();
            SpaceSkyLook round = SpaceSkyRecipe.Roll(5150, tuning);
            SpaceSkyLook forced = SpaceSkyRecipe.Roll(5150, tuning, SpaceBodyKind.Star);

            Assert.AreEqual(SpaceBodyKind.Star, forced.Body);
            Assert.AreEqual(round.NebulaA, forced.NebulaA);
            Assert.AreEqual(round.BodyDirection, forced.BodyDirection);
        }

        [Test]
        public void AStarBodyLightsFromItsOwnSide()
        {
            SpaceSkyTuning tuning = new() { NoneWeight = 0f, GasGiantWeight = 0f, RockyWeight = 0f, StarWeight = 1f };
            for (int seed = 0; seed < 50; seed++)
            {
                SpaceSkyLook look = SpaceSkyRecipe.Roll(seed, tuning);
                Assert.AreEqual(SpaceBodyKind.Star, look.Body, "only stars are weighted");
                Vector2 body = new Vector2(look.BodyDirection.x, look.BodyDirection.z).normalized;
                Vector2 light = new Vector2(look.KeyLightDirection.x, look.KeyLightDirection.z).normalized;
                Assert.Greater(Vector2.Dot(body, light), 0.999f, $"seed {seed}: the light comes from the star's side");
            }
        }

        [Test]
        public void OpenSpaceIsLitAndSpillsTwoTiles()
        {
            // Open | floor | floor | floor
            SpaceExposureField field = Field(SpaceCell.Open, SpaceCell.Passable, SpaceCell.Passable, SpaceCell.Passable);
            field.Set(-1, 0, SpaceCell.Opaque);
            field.Propagate(2, 0.5f);

            Assert.AreEqual(1f, field.LightAt(0, 0), "open space");
            Assert.AreEqual(0.5f, field.LightAt(1, 0), 1e-4f, "one tile in");
            Assert.AreEqual(0.25f, field.LightAt(2, 0), 1e-4f, "two tiles in");
            Assert.AreEqual(0f, field.LightAt(3, 0), "past the spill");
        }

        [Test]
        public void WallsStopTheSpillAndStayDark()
        {
            // Open | wall | floor | floor: the room behind a hull wall gets nothing, and the wall itself holds 0 so
            // filtering can't carry light through it.
            SpaceExposureField field = Field(SpaceCell.Open, SpaceCell.Opaque, SpaceCell.Passable, SpaceCell.Passable);
            field.Set(-1, 0, SpaceCell.Opaque);
            field.Set(4, 0, SpaceCell.Opaque);
            field.Propagate(2, 0.5f);

            Assert.AreEqual(0f, field.LightAt(1, 0), "the wall");
            Assert.AreEqual(0f, field.LightAt(2, 0), "the room behind it");
        }

        [Test]
        public void WindowsLetStarlightIntoTheRoom()
        {
            // Open | window | floor, walled in on the far side.
            SpaceExposureField field = Field(SpaceCell.Open, SpaceCell.Passable, SpaceCell.Passable, SpaceCell.Opaque);
            field.Set(-1, 0, SpaceCell.Opaque);
            field.Propagate(2, 0.5f);

            Assert.AreEqual(0.5f, field.LightAt(1, 0), 1e-4f, "the window");
            Assert.AreEqual(0.25f, field.LightAt(2, 0), 1e-4f, "the floor inside it");
            Assert.AreEqual(Mathf.RoundToInt(0.25f * 255f), ValueAt(field, 2, 0), "uploaded as bytes, one per tile");
        }

        [Test]
        public void OnlySightBlockingWallsAndDoorsBlockStarlight()
        {
            TileObjectSo wall = Asset(TileObjectGenericType.Wall, blocksVision: true);
            TileObjectSo window = Asset(TileObjectGenericType.Wall, blocksVision: false);
            TileObjectSo airlock = Asset(TileObjectGenericType.Door, blocksVision: true);
            TileObjectSo floor = Asset(TileObjectGenericType.Floor, blocksVision: true);
            try
            {
                Assert.IsTrue(SpaceExposureBuilder.BlocksStarlight(wall), "a wall");
                Assert.IsTrue(SpaceExposureBuilder.BlocksStarlight(airlock), "a solid airlock");
                Assert.IsFalse(SpaceExposureBuilder.BlocksStarlight(window), "a window lets it in");
                Assert.IsFalse(SpaceExposureBuilder.BlocksStarlight(floor), "a floor is lit, not a blocker");
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(airlock);
                Object.DestroyImmediate(floor);
            }
        }

        /// <summary>
        /// A corridor from tile (0, 0) along +x, walled above, below and at the far end (off the field counts as open
        /// space, as round a station).
        /// </summary>
        private static SpaceExposureField Field(params SpaceCell[] row)
        {
            SpaceExposureField field = new();
            field.Reset(-1, -1, row.Length + 2, 3);
            for (int x = -1; x <= row.Length; x++)
            {
                field.Set(x, -1, SpaceCell.Opaque);
                field.Set(x, 1, SpaceCell.Opaque);
            }

            for (int x = 0; x < row.Length; x++)
            {
                field.Set(x, 0, row[x]);
            }

            field.Set(row.Length, 0, SpaceCell.Opaque);
            return field;
        }

        private static byte ValueAt(SpaceExposureField field, int tileX, int tileZ) =>
            field.Values[(tileZ - field.OriginZ) * field.Width + (tileX - field.OriginX)];

        private static TileObjectSo Asset(TileObjectGenericType type, bool blocksVision)
        {
            TileObjectSo asset = ScriptableObject.CreateInstance<TileObjectSo>();
            asset.genericType = type;
            asset.blocksVision = blocksVision;
            return asset;
        }
    }
}
