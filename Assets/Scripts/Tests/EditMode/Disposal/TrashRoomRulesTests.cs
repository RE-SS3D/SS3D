using NUnit.Framework;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests.Disposal
{
    /// <summary>The trash room's sums: which way a belt carries what lies on it, what the recycler pays and how hard the driver throws.</summary>
    public class TrashRoomRulesTests
    {
        [Test]
        public void ABeltFedFromOneSideBends_AndOneFedFromBehindOrBothSidesRunsStraight()
        {
            Assert.AreEqual(ConveyorBend.FromLeft, ConveyorRules.BendOf(false, true, false));
            Assert.AreEqual(ConveyorBend.FromRight, ConveyorRules.BendOf(false, false, true));
            Assert.AreEqual(ConveyorBend.Straight, ConveyorRules.BendOf(false, true, true));
            Assert.AreEqual(ConveyorBend.Straight, ConveyorRules.BendOf(true, true, false));
            Assert.AreEqual(ConveyorBend.Straight, ConveyorRules.BendOf(false, false, false));
        }

        [Test]
        public void EveryShapeSurvivesTheNetwork()
        {
            foreach (ConveyorBend bend in new[] { ConveyorBend.Straight, ConveyorBend.FromLeft, ConveyorBend.FromRight })
            {
                foreach (bool fed in new[] { false, true })
                {
                    ConveyorShape shape = new(bend, fed, !fed);
                    ConveyorShape back = ConveyorShape.Unpack(shape.Packed);
                    Assert.AreEqual((shape.Bend, shape.Fed, shape.Feeds), (back.Bend, back.Fed, back.Feeds));
                }
            }
        }

        [TestCase(ConveyorBend.Straight, 0f, -0.49f)]
        [TestCase(ConveyorBend.FromLeft, -0.49f, 0f)]
        [TestCase(ConveyorBend.FromRight, 0.49f, 0f)]
        public void AThingRidesFromTheWayInToTheFront(ConveyorBend bend, float x, float y)
        {
            Vector2 at = new(x, y);
            const float step = 0.02f;
            for (float seconds = 0f; seconds < 2f && ConveyorRules.IsOn(at); seconds += step)
            {
                at += ConveyorRules.Flow(bend, at, 1, centred: true) * step;
            }

            Assert.Greater(at.y, 0.5f, "it leaves over the front edge");
            Assert.Less(Mathf.Abs(at.x), 0.15f, "and near the belt's middle, onto the next one");
        }

        [Test]
        public void AThingOnTheSeamOfTwoBeltsIsOnBoth()
        {
            // What a belt far from the station's middle makes of a point on its edge.
            Assert.IsTrue(ConveyorRules.IsOn(new Vector2(0f, 0.50001f)));
            Assert.IsTrue(ConveyorRules.IsOn(new Vector2(0f, -0.50001f)));
            Assert.IsFalse(ConveyorRules.IsOn(new Vector2(0f, 0.51f)));
        }

        [Test]
        public void AStoppedBeltCarriesNothing_AndABackwardsOneCarriesTheOtherWay()
        {
            Vector2 at = new(0.1f, 0.1f);
            Assert.AreEqual(Vector2.zero, ConveyorRules.Flow(ConveyorBend.Straight, at, 0, centred: true));
            Assert.AreEqual(-ConveyorRules.Flow(ConveyorBend.FromLeft, at, 1, centred: false),
                ConveyorRules.Flow(ConveyorBend.FromLeft, at, -1, centred: false));
        }

        [Test]
        public void ANewSpeedCounts_OnceTheOwnerHasSeenItsTick()
        {
            ConveyorRun run = default(ConveyorRun).Then(1f, 50).Then(-0.25f, 200);
            Assert.AreEqual(1f, run.At(199));
            Assert.AreEqual(-0.25f, run.At(200));
        }

        [Test]
        public void ALeverThrownTwiceWithinTheOwnersLag_IsRememberedStepByStep()
        {
            ConveyorRun run = default(ConveyorRun).Then(1f, 200).Then(0f, 203).Then(-1f, 206).Then(-0.5f, 206);
            Assert.AreEqual(0f, run.At(199), "it stood still");
            Assert.AreEqual(1f, run.At(202));
            Assert.AreEqual(0f, run.At(205));
            Assert.AreEqual(-0.5f, run.At(206));
            for (uint tick = 300; tick < 400; tick++)
            {
                run = run.Then(tick % 2, tick);
            }

            Assert.AreEqual(0f, run.At(399 - 15), "as far back as an owner may claim");
            Assert.LessOrEqual(run.Earlier.Length, 17, "and no longer list than that needs");
        }

        [Test]
        public void ThingsTurnWithABend_AndNotOnAStraightBelt()
        {
            Assert.AreEqual(0f, ConveyorRules.Turn(ConveyorBend.Straight, 1));
            Assert.AreEqual(-ConveyorRules.Turn(ConveyorBend.FromLeft, 1), ConveyorRules.Turn(ConveyorBend.FromRight, 1), 0.001f);
            Assert.AreEqual(-ConveyorRules.Turn(ConveyorBend.FromRight, 1), ConveyorRules.Turn(ConveyorBend.FromRight, -1), 0.001f);
        }

        [TestCase(Direction.North, ConveyorBend.Straight, false, Direction.North)]
        [TestCase(Direction.North, ConveyorBend.Straight, true, Direction.South)]
        [TestCase(Direction.North, ConveyorBend.FromLeft, false, Direction.North)]
        [TestCase(Direction.North, ConveyorBend.FromLeft, true, Direction.West)]
        [TestCase(Direction.North, ConveyorBend.FromRight, true, Direction.East)]
        [TestCase(Direction.East, ConveyorBend.FromLeft, true, Direction.North)]
        [TestCase(Direction.East, ConveyorBend.FromRight, true, Direction.South)]
        public void AReversedBend_SendsOutTheSideItIsFedFrom(Direction faces, ConveyorBend bend, bool inverted, Direction expected) =>
            Assert.AreEqual(expected, ConveyorRules.Forwards(faces, bend, inverted));

        [Test]
        public void TwoSheetsInMakeOneSheetOut()
        {
            MaterialAmounts sheet = new(1f);
            MaterialAmounts stored = default(MaterialAmounts).Plus(sheet, RecyclerRules.Yield);
            Assert.AreEqual(0, MaterialAmounts.TakeSheets(ref stored.Steel));
            stored = stored.Plus(sheet, RecyclerRules.Yield);
            Assert.AreEqual(1, MaterialAmounts.TakeSheets(ref stored.Steel));
            Assert.AreEqual(0f, stored.Steel, 0.001f);
        }

        [Test]
        public void MorePowerThrowsHarder_WithinItsLimits()
        {
            for (float power = MassDriverRules.LowestPower; power < MassDriverRules.HighestPower; power *= 2f)
            {
                Assert.Less(MassDriverRules.SpeedFor(power) * 1.2f, MassDriverRules.SpeedFor(power * 2f), $"twice {power}");
            }

            Assert.AreEqual(MassDriverRules.SpeedFor(MassDriverRules.HighestPower), MassDriverRules.SpeedFor(1000f));
            Assert.AreEqual(MassDriverRules.SpeedFor(MassDriverRules.LowestPower), MassDriverRules.SpeedFor(0f));
        }
    }
}
