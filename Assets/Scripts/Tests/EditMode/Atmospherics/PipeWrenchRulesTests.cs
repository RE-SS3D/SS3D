using NUnit.Framework;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile;

namespace EditorTests.Atmospherics
{
    /// <summary>The three pressure steps of wrenching a pipe out, the throw, and where a pipe fits (pipe-wrenching plan).</summary>
    public sealed class PipeWrenchRulesTests
    {
        private const float Room = 101.325f;

        [Test]
        public void UpTo2AtmAboveTheRoom_ItComesLooseQuietly()
        {
            Assert.That(PipeWrenchRules.Outcome(Room + 200f, Room, torn: false), Is.EqualTo(PipeWrenchOutcome.Loose));
            Assert.IsFalse(PipeWrenchRules.Warns(Room + 200f, Room));
            Assert.That(PipeWrenchRules.ThrowSpeed(Room + 200f, Room), Is.Zero);
        }

        [Test]
        public void ItIsTheDifferenceThatCounts_NotTheLine()
        {
            Assert.That(PipeWrenchRules.Outcome(250f, 0f, torn: false), Is.EqualTo(PipeWrenchOutcome.Thrown), "into vacuum");
            Assert.That(PipeWrenchRules.Outcome(250f, 200f, torn: false), Is.EqualTo(PipeWrenchOutcome.Loose), "into a pressurised room");
        }

        [Test]
        public void Above2Atm_ItWarnsAndThrows()
        {
            Assert.IsTrue(PipeWrenchRules.Warns(Room + 300f, Room));
            Assert.That(PipeWrenchRules.Outcome(Room + 300f, Room, torn: false), Is.EqualTo(PipeWrenchOutcome.Thrown));
            Assert.That(PipeWrenchRules.ThrowSpeed(Room + 300f, Room), Is.GreaterThan(0f));
        }

        [Test]
        public void PastTheRating_ItBursts_UnlessItAlreadyHas()
        {
            float over = PipeStress.RatingKpa + 1f;
            Assert.That(PipeWrenchRules.Outcome(over, Room, torn: false), Is.EqualTo(PipeWrenchOutcome.Burst));
            Assert.That(PipeWrenchRules.Outcome(over, Room, torn: true), Is.EqualTo(PipeWrenchOutcome.Thrown));
        }

        [Test]
        public void TheThrowGrowsWithPressure_UpToAPumpsOutlet()
        {
            float low = PipeWrenchRules.ThrowSpeed(Room + 300f, Room);
            float mid = PipeWrenchRules.ThrowSpeed(Room + 2000f, Room);
            float cap = PipeWrenchRules.ThrowSpeed(Room + PipeWrenchRules.ThrowCapKpa, Room);
            Assert.That(mid, Is.GreaterThan(low));
            Assert.That(cap, Is.GreaterThan(mid));
            Assert.That(PipeWrenchRules.ThrowSpeed(Room + 20000f, Room), Is.EqualTo(cap), "capped");
            Assert.That(cap, Is.EqualTo(PipeWrenchRules.FastestThrow));
        }

        [Test]
        public void APipeFitsOnBarePlating_AndASurfacePipeOnAFloor()
        {
            Assert.That(PipeWrenchRules.FitProblem(true, null, underfloor: true, layerTaken: false), Is.EqualTo(PipeFitProblem.None));
            Assert.That(PipeWrenchRules.FitProblem(true, TileObjectGenericType.Floor, underfloor: false, layerTaken: false),
                Is.EqualTo(PipeFitProblem.None));
        }

        [Test]
        public void EachRefusalHasItsReason()
        {
            Assert.That(PipeWrenchRules.FitProblem(false, null, true, false), Is.EqualTo(PipeFitProblem.NoPlating));
            Assert.That(PipeWrenchRules.FitProblem(true, TileObjectGenericType.Wall, false, false), Is.EqualTo(PipeFitProblem.InWall));
            Assert.That(PipeWrenchRules.FitProblem(true, TileObjectGenericType.Door, true, false), Is.EqualTo(PipeFitProblem.InWall));
            Assert.That(PipeWrenchRules.FitProblem(true, TileObjectGenericType.Floor, true, false), Is.EqualTo(PipeFitProblem.FloorInTheWay));
            Assert.That(PipeWrenchRules.FitProblem(true, null, true, true), Is.EqualTo(PipeFitProblem.LayerTaken));
        }

        [Test]
        public void APipeInAWallOrUnderADoor_StaysPut()
        {
            Assert.That(PipeWrenchRules.CellProblem(TileObjectGenericType.Wall, false), Is.EqualTo(PipeFitProblem.InWall));
            Assert.That(PipeWrenchRules.CellProblem(TileObjectGenericType.Door, true), Is.EqualTo(PipeFitProblem.InWall));
            Assert.That(PipeWrenchRules.CellProblem(null, true), Is.EqualTo(PipeFitProblem.None));
        }
    }
}
