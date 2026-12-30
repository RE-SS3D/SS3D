using NUnit.Framework;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture.LockerHiding;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests
{
    // Guards: people in lockers (inventory-storage.md §8): how many fit, who goes in when the door shuts, what counts as before it, what keeps it shut and for how long, what a shove does, the way in, and what is heard through the door (comms.md §3)
    public class LockerHideRulesTests
    {
        [Test]
        public void ThreePeopleFit()
        {
            Assert.IsTrue(LockerHideRules.HasRoom(2));
            Assert.IsFalse(LockerHideRules.HasRoom(3));
        }

        [TestCase(BodyPresentationState.Locomotion, false, ExpectedResult = true, TestName = "On their feet")]
        [TestCase(BodyPresentationState.Locomotion, true, ExpectedResult = false, TestName = "On their feet, but another stands there")]
        [TestCase(BodyPresentationState.Downed, false, ExpectedResult = false, TestName = "Downed, awake and lying")]
        [TestCase(BodyPresentationState.Collapsed, false, ExpectedResult = false, TestName = "Knocked down")]
        [TestCase(BodyPresentationState.Dead, false, ExpectedResult = false, TestName = "Dead")]
        public bool WhoStillStandsInItOnceItOpens(BodyPresentationState presentation, bool taken) => LockerHideRules.StaysIn(presentation, taken);

        [TestCase(0f, 0.09f, ExpectedResult = true, TestName = "Standing in it")]
        [TestCase(0.2f, 0.45f, ExpectedResult = true, TestName = "In its mouth")]
        [TestCase(0f, 0.6f, ExpectedResult = false, TestName = "Before it, where whoever shuts it stands")]
        [TestCase(0.6f, 0f, ExpectedResult = false, TestName = "Against its side")]
        public bool WhoGoesInWhenTheDoorShuts(float x, float z) => LockerHideRules.IsInTile(new Vector3(x, 0f, z));

        [TestCase(0f, 0.8f, ExpectedResult = true, TestName = "Before the door")]
        [TestCase(0.5f, 0.6f, ExpectedResult = true, TestName = "A step to the side of the door")]
        [TestCase(0.8f, 0.2f, ExpectedResult = false, TestName = "Beside the locker")]
        [TestCase(0f, -0.8f, ExpectedResult = false, TestName = "Behind the locker")]
        public bool WhatCountsAsInFront(float x, float z) => LockerHideRules.IsInFront(new Vector3(x, 0f, z));

        [TestCase(false, false, false, ExpectedResult = LockerBar.None)]
        [TestCase(true, false, false, ExpectedResult = LockerBar.Locked)]
        [TestCase(true, true, false, ExpectedResult = LockerBar.Wrapped, TestName = "The paper comes off before the lock")]
        [TestCase(true, true, true, ExpectedResult = LockerBar.InPipe, TestName = "In a pipe nothing else matters")]
        public LockerBar WhatBarsTheDoor(bool locked, bool wrapped, bool inPipe) => LockerHideRules.Bar(locked, wrapped, inPipe);

        [Test]
        public void ALockTakesTwoMinutes_PaperFiveSeconds_AndAPipeCantBeForced()
        {
            Assert.AreEqual(120f, LockerHideRules.BreakOutSeconds(LockerBar.Locked));
            Assert.AreEqual(5f, LockerHideRules.BreakOutSeconds(LockerBar.Wrapped));
            Assert.IsTrue(float.IsPositiveInfinity(LockerHideRules.BreakOutSeconds(LockerBar.InPipe)));
        }

        [TestCase(true, LockerBar.None, true, ExpectedResult = LockerShove.GoesIn, TestName = "Into an open one")]
        [TestCase(true, LockerBar.None, false, ExpectedResult = LockerShove.KnockDown, TestName = "Against its side")]
        [TestCase(false, LockerBar.None, true, ExpectedResult = LockerShove.BurstsOpen, TestName = "Against a shut one")]
        [TestCase(false, LockerBar.Locked, true, ExpectedResult = LockerShove.KnockDown, TestName = "Against a locked one")]
        public LockerShove WhatAShoveDoes(bool open, LockerBar bar, bool inFront) => LockerHideRules.Shoved(open, bar, inFront);

        [TestCase(0f, 0.09f, 180f, TestName = "Already in it, facing its back")]
        [TestCase(0.1f, 0.45f, 180f, TestName = "In its mouth")]
        [TestCase(0.05f, 0.2f, 20f, TestName = "Already in it, facing out")]
        [TestCase(0f, 0.95f, 0f, TestName = "Shoved in from before it")]
        [TestCase(0f, 1.8f, 180f, TestName = "Dragged in from behind whoever drags them")]
        [TestCase(-0.9f, -0.2f, 90f, TestName = "Dragged in from beside it")]
        public void TheWayIn_EndsInItFacingOut_AndGoesThroughTheMouth(float x, float z, float yaw)
        {
            Vector3 from = new(x, 0f, z);
            LockerWayIn way = new(from, yaw);
            Assert.That(way.Seconds, Is.InRange(0.35f, 1f), "A moment, not more");
            Assert.Less(Vector3.Distance(way.At(0f), from), 0.001f, "From where they are");
            Assert.AreEqual(0f, Mathf.DeltaAngle(yaw, way.YawAt(0f)), 0.01f);
            Assert.Less(Vector3.Distance(way.At(1f), LockerHideRules.Stand), 0.001f, "to where they stand in it");
            Assert.AreEqual(0f, way.YawAt(1f), 0.01f, "facing out");
            for (float share = 0f; share <= 1f; share += 0.02f)
            {
                Vector3 at = way.At(share);
                Assert.IsFalse(Mathf.Abs(at.z) < 0.31f && Mathf.Abs(at.x) is > 0.12f and < 0.5f, $"Not through its sides, at {at}");
                Assert.IsFalse(z > 1.25f && Mathf.Abs(at.z - 1f) < 0.1f && Mathf.Abs(at.x) < 0.45f, $"Round whoever drags them, at {at}");
            }
        }

        [Test]
        public void SomeoneInItWhoFacesOut_OnlyShufflesBack()
        {
            LockerWayIn way = new(new Vector3(0.05f, 0f, 0.2f), 20f);
            for (float share = 0f; share <= 1f; share += 0.05f)
            {
                Assert.That(way.At(share).z, Is.InRange(LockerHideRules.Stand.z - 0.001f, 0.201f), "Not out of it first");
            }
        }

        [Test]
        public void ForcingTheDoorIsNeverAPlainClick_AndTakesNoHands()
        {
            Assert.IsTrue(typeof(IMenuOnlyInteraction).IsAssignableFrom(typeof(LockerBreakOutInteraction)));
            Assert.IsTrue(typeof(IHandsFreeInteraction).IsAssignableFrom(typeof(LockerBreakOutInteraction)));
            Assert.IsTrue(typeof(IAnyIntentInteraction).IsAssignableFrom(typeof(LockerBreakOutInteraction)));
        }

        [TestCase(4.5f, ExpectedResult = AudibilityTier.Clear)]
        [TestCase(6.5f, ExpectedResult = AudibilityTier.Muffled)]
        [TestCase(8f, ExpectedResult = AudibilityTier.Inaudible)]
        public AudibilityTier SpeechThroughALockersDoorCarriesHalfAsFar(float distance)
        {
            LocalSpeechConfig config = AssetDatabase.LoadAssetAtPath<LocalSpeechConfig>("Assets/Content/Systems/UI/Comms/LocalSpeechBubbles/LocalSpeechConfig.asset");
            return LocalSpeechListener.Classify(LocalSpeechListener.DistanceHeard(distance, true), false, config.RangeOf(SpeechMode.Speak));
        }

        // A body the round spawned has a negative id in the Editor, and its garbled lines came through in full.
        [Test]
        public void WhatIsGarbledNeverReadsInFull()
        {
            const string line = "Don't open it, I'm hiding in here.";
            for (int seed = -500; seed <= 500; seed++)
            {
                int kept = TextGarbler.Garble(line, seed * 4294967).Where((character, i) => char.IsLetter(character) && character == line[i]).Count();
                Assert.Less(kept, line.Count(char.IsLetter) * 0.75f, $"seed {seed * 4294967}");
            }
        }

        [Test]
        public void TheDoorIsBetweenInsideAndOutside_NotBetweenTwoInTheSameLocker()
        {
            GameObject hider = new("Hider");
            GameObject other = new("Other");
            try
            {
                Assert.IsFalse(StowRegistry.IsDoorBetween(hider, other), "nobody is shut in");
                StowRegistry.Set(hider, new Shut(Vector3.zero));
                Assert.IsTrue(StowRegistry.IsDoorBetween(hider, other));
                Assert.IsTrue(StowRegistry.IsDoorBetween(other, hider));
                StowRegistry.Set(other, new Shut(Vector3.zero));
                Assert.IsFalse(StowRegistry.IsDoorBetween(hider, other), "the same locker");
                StowRegistry.Set(other, new Shut(Vector3.right));
                Assert.IsTrue(StowRegistry.IsDoorBetween(hider, other), "the one beside it");
            }
            finally
            {
                StowRegistry.Clear(hider);
                StowRegistry.Clear(other);
                Object.DestroyImmediate(hider);
                Object.DestroyImmediate(other);
            }
        }

        [Test]
        public void SomeoneShutIn_DragsNobody()
        {
            GameObject dragger = new("Dragger");
            try
            {
                Assert.IsTrue(DragRules.CanDraggerAct(dragger.transform));
                StowRegistry.Set(dragger, new Shut(Vector3.zero));
                Assert.IsFalse(DragRules.CanDraggerAct(dragger.transform));
            }
            finally
            {
                StowRegistry.Clear(dragger);
                Object.DestroyImmediate(dragger);
            }
        }

        private sealed class Shut : IResistStow
        {
            public Shut(Vector3 position) => Position = position;

            public bool InPipe => false;

            public bool InTheOpen => false;

            public bool Stasis => false;

            public bool UnderCover => true;

            public bool IsBarred => false;

            public Vector3 Position { get; }

            public void OwnerInput(bool moving, bool runHeld, float deltaTime)
            {
            }

            public void AskOut()
            {
            }

            public IBreakOutInteraction BreakOut() => null;
        }
    }
}
