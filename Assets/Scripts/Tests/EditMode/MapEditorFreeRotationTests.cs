using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.UI;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Dragging turns items, and furniture marked to turn, off the grid: a heading splits into the nearest side and the
    /// turn off it, the server only takes the turn where it makes sense, and the turn is saved. A dragged line of booths
    /// faces across itself so they join. The palette's variant
    /// sub-grid (even counts in a grid, odd counts round a circle) lives here too: pure arithmetic.
    /// </summary>
    public sealed class MapEditorFreeRotationTests
    {
        [TestCase(0f, Direction.North, 0f)]
        [TestCase(90f, Direction.East, 0f)]
        [TestCase(180f, Direction.South, 0f)]
        [TestCase(270f, Direction.West, 0f)]
        [TestCase(30f, Direction.North, 30f)]
        [TestCase(60f, Direction.East, -30f)]
        [TestCase(120f, Direction.East, 30f)]
        [TestCase(350f, Direction.North, -10f)]
        [TestCase(-20f, Direction.North, -20f)]
        [TestCase(725f, Direction.North, 5f)]
        public void SplitHeading_GivesTheNearestSideAndTheTurnOffIt(float heading, Direction side, float turn)
        {
            (Direction direction, float yaw) = MapEditorPlacementRules.SplitHeading(heading);

            Assert.AreEqual(side, direction);
            Assert.AreEqual(turn, yaw, 0.001f);
            Assert.LessOrEqual(Mathf.Abs(yaw), MapEditorPlacementRules.MaxYawOffset);
        }

        [Test]
        public void SplitHeading_ComposesBackToTheHeading()
        {
            for (float heading = 0f; heading < 360f; heading += 7.5f)
            {
                (Direction direction, float yaw) = MapEditorPlacementRules.SplitHeading(heading);
                float composed = TileHelper.GetRotationAngle(direction) + yaw;

                Assert.AreEqual(0f, Mathf.DeltaAngle(heading, composed), 0.001f, $"heading {heading}");
            }
        }

        [Test]
        public void ATileThatMayNotTurn_IsPlacedSquare()
        {
            Assert.AreEqual(0f, MapEditorPlacementRules.SanitizeYaw(null, 30f));
        }

        [Test]
        public void FurnitureNotMarkedToTurn_IsPlacedSquare()
        {
            TileObjectSo tile = ScriptableObject.CreateInstance<TileObjectSo>();
            tile.layer = TileLayer.FurnitureBase;
            try
            {
                Assert.IsFalse(MapEditorPlacementRules.AllowsFreeRotation(tile));
                Assert.AreEqual(0f, MapEditorPlacementRules.SanitizeYaw(tile, 30f));
            }
            finally
            {
                Object.DestroyImmediate(tile);
            }
        }

        // The owner's calls (2026-12-02): one-offs such as consoles turn; fixed or big structures and atmos machines don't.
        [TestCase("Generic/Seats/Chairs/OfficeChairVariants/OfficeChair", true)]
        [TestCase("Storage/Lockers/Locker", true)]
        [TestCase("Machines/Supply/CargoOrderingConsole", true)]
        [TestCase("Machines/General/StationComputer", true)]
        [TestCase("Generic/Sink", false)]
        [TestCase("Machines/Medical/SleeperBed", false)]
        [TestCase("Machines/Medical/Cryotube", false)]
        [TestCase("Machines/Atmos/AtmosInjector", false)]
        [TestCase("Machines/Atmos/Scrubber", false)]
        [TestCase("Machines/General/Tanks/WaterTank", false)]
        [TestCase("Generic/Seats/DinnerBooth", false)]
        public void FreeRotationFlag_FollowsWhatTheFurnitureIs(string path, bool turns)
        {
            TileObjectSo tile = UnityEditor.AssetDatabase.LoadAssetAtPath<TileObjectSo>(
                $"Assets/Content/Data/TileMap/Resources/Furniture/{path}.asset");

            Assert.IsNotNull(tile, path);
            Assert.AreEqual(turns, tile.freeRotation, path);
        }

        // A line of booths faces across itself; a facing that already does is kept, else it turns a quarter clockwise.
        [TestCase(Direction.North, 0, 4, Direction.East)]
        [TestCase(Direction.South, 0, -3, Direction.West)]
        [TestCase(Direction.East, 0, 4, Direction.East)]
        [TestCase(Direction.North, 5, 1, Direction.North)]
        [TestCase(Direction.East, -5, 0, Direction.South)]
        [TestCase(Direction.West, 3, 0, Direction.North)]
        [TestCase(Direction.North, 0, 0, Direction.North)]
        [TestCase(Direction.North, 2, 2, Direction.North)]
        [TestCase(Direction.NorthEast, 0, 4, Direction.NorthEast)]
        public void BoothLine_FacesAcrossItself(Direction held, int dx, int dz, Direction expected)
        {
            Vector2Int start = new(2, 3);
            Assert.AreEqual(expected, MapEditorPlacementRules.FacingAcrossLine(held, start, start + new Vector2Int(dx, dz)));
        }

        [TestCase(float.NaN, 0f)]
        [TestCase(float.PositiveInfinity, 0f)]
        [TestCase(37.04f, 37f)]
        [TestCase(-190f, 170f)]
        [TestCase(720f, 0f)]
        public void AnItemsYaw_IsFiniteAndWithinHalfATurn(float sent, float expected)
        {
            Assert.AreEqual(expected, MapEditorPlacementRules.SanitizeItemYaw(sent), 0.001f);
        }

        [Test]
        public void SavedTile_KeepsItsTurn_AndReadsOldSavesAsSquare()
        {
            SavedPlacedTileObject saved = new() { tileObjectSOName = "Chair", dir = Direction.East, yaw = -25f };

            SavedPlacedTileObject loaded = JsonUtility.FromJson<SavedPlacedTileObject>(JsonUtility.ToJson(saved));
            Assert.AreEqual(-25f, loaded.yaw, 0.001f);

            const string oldSave = "{\"tileObjectSOName\":\"Chair\",\"origin\":{\"x\":1,\"y\":2},\"dir\":2}";
            Assert.AreEqual(0f, JsonUtility.FromJson<SavedPlacedTileObject>(oldSave).yaw);
        }

        [TestCase(1, 1)]
        [TestCase(2, 2)]
        [TestCase(3, 3)]
        [TestCase(4, 4)]
        [TestCase(5, 5)]
        [TestCase(6, 6)]
        [TestCase(7, 7)]
        [TestCase(9, 9)]
        public void VariantLayout_PlacesEveryVariantInsideTheSlotWithoutOverlap(int count, int expected)
        {
            const float inner = 116f;
            MapEditorVariantCell[] cells = MapEditorVariantLayout.Layout(count, inner);

            Assert.AreEqual(expected, cells.Length);
            for (int i = 0; i < cells.Length; i++)
            {
                Assert.GreaterOrEqual(cells[i].X, -0.01f, $"{count}: cell {i} left");
                Assert.GreaterOrEqual(cells[i].Y, -0.01f, $"{count}: cell {i} top");
                Assert.LessOrEqual(cells[i].X + cells[i].Size, inner + 0.01f, $"{count}: cell {i} right");
                Assert.LessOrEqual(cells[i].Y + cells[i].Size, inner + 0.01f, $"{count}: cell {i} bottom");

                for (int j = i + 1; j < cells.Length; j++)
                {
                    bool apart = cells[i].X + cells[i].Size <= cells[j].X + 0.01f || cells[j].X + cells[j].Size <= cells[i].X + 0.01f
                                 || cells[i].Y + cells[i].Size <= cells[j].Y + 0.01f || cells[j].Y + cells[j].Size <= cells[i].Y + 0.01f;
                    Assert.IsTrue(apart, $"{count}: cells {i} and {j} overlap");
                }
            }
        }

        [Test]
        public void VariantLayout_EvenCountsAreAGrid_OddCountsARing()
        {
            Assert.IsFalse(MapEditorVariantLayout.IsRing(2));
            Assert.IsFalse(MapEditorVariantLayout.IsRing(4));
            Assert.IsTrue(MapEditorVariantLayout.IsRing(3));
            Assert.IsTrue(MapEditorVariantLayout.IsRing(5));

            // Four fill a square, two rows of two.
            MapEditorVariantCell[] four = MapEditorVariantLayout.Layout(4, 116f);
            Assert.AreEqual(four[0].Y, four[1].Y, 0.01f);
            Assert.AreEqual(four[2].Y, four[3].Y, 0.01f);
            Assert.AreEqual(four[0].X, four[2].X, 0.01f);
            Assert.Greater(four[2].Y, four[0].Y);
        }
    }
}
