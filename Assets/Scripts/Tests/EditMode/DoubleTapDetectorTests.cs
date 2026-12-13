using NUnit.Framework;
using SS3D.Systems.Inputs;

namespace SS3D.Tests.EditMode
{
    /// <summary>F twice quickly takes the other hand to a two-handed gun; one press stays the intent toggle it always was.</summary>
    public class DoubleTapDetectorTests
    {
        private const float Window = DoubleTapDetector.WindowSeconds;

        [Test]
        public void AFirstPress_IsNeverADoubleTap()
        {
            DoubleTapDetector detector = default;

            Assert.IsFalse(detector.Tap(0f), "even at the clock's start, where a zeroed timestamp would read as a recent press");
            Assert.IsFalse(new DoubleTapDetector().Tap(1234f));
        }

        [Test]
        public void ASecondPressWithinTheWindow_IsADoubleTap()
        {
            DoubleTapDetector detector = default;
            detector.Tap(10f);

            Assert.IsTrue(detector.Tap(10f + (Window * 0.5f)));
        }

        [Test]
        public void ASecondPressAtTheWindowsEdge_StillCounts()
        {
            DoubleTapDetector detector = default;
            detector.Tap(10f);

            Assert.IsTrue(detector.Tap(10f + Window - 0.001f));
        }

        [Test]
        public void ASecondPressAfterTheWindow_IsOnlyANewFirstPress()
        {
            DoubleTapDetector detector = default;
            detector.Tap(10f);

            Assert.IsFalse(detector.Tap(10f + Window + 0.01f), "two presses a second apart are two toggles, not a double tap");
            Assert.IsTrue(detector.Tap(10f + Window + 0.05f), "but that late press starts a window of its own");
        }

        [Test]
        public void ADoubleTap_UsesUpItsPair()
        {
            DoubleTapDetector detector = default;
            detector.Tap(5f);
            Assert.IsTrue(detector.Tap(5.1f));

            Assert.IsFalse(detector.Tap(5.2f), "a third press quickly after is a first press, not a second double tap");
            Assert.IsTrue(detector.Tap(5.3f), "and the press after it completes that pair");
        }

        [Test]
        public void TheWindow_IsAHumanDoubleTap_NotALongPause()
        {
            Assert.That(Window, Is.InRange(0.2f, 0.4f));
        }

        [Test]
        public void APress_WithNothingToDouble_ActsAtOnce_AndHoldsNothingBack()
        {
            DoubleTapDetector detector = default;

            Assert.AreEqual(TapKind.Single, detector.Press(3f, false));
            Assert.IsFalse(detector.IsHeld, "a key whose second press would mean nothing never waits for one");
            Assert.IsFalse(detector.TakeExpired(3f + Window + 1f));
        }

        [Test]
        public void APress_WithADoublePossible_IsHeldBack_NotActedOn()
        {
            DoubleTapDetector detector = default;

            Assert.AreEqual(TapKind.Held, detector.Press(3f, true), "F must not change the intent yet: a second press may follow");
            Assert.IsTrue(detector.IsHeld);
        }

        [Test]
        public void ASecondPress_WithinTheWindowOfAHeldOne_IsTheDouble_AndTheFirstNeverActs()
        {
            DoubleTapDetector detector = default;
            detector.Press(3f, true);

            Assert.AreEqual(TapKind.Double, detector.Press(3.1f, true));
            Assert.IsFalse(detector.IsHeld, "both presses are used up");
            Assert.IsFalse(detector.TakeExpired(3f + Window + 1f), "the held press was spent by the double, it never turns into a single");
        }

        [Test]
        public void AHeldPress_ThatRunsOutItsWindow_ActsOnceAsASinglePress()
        {
            DoubleTapDetector detector = default;
            detector.Press(3f, true);

            Assert.IsFalse(detector.TakeExpired(3f + (Window * 0.5f)), "still inside the window: keep waiting");
            Assert.IsTrue(detector.TakeExpired(3f + Window + 0.01f), "the window ran out: it was one press");
            Assert.IsFalse(detector.TakeExpired(3f + Window + 0.02f), "and it acts once");
            Assert.IsFalse(detector.IsHeld);
        }

        [Test]
        public void ALatePress_AfterAHeldOnesWindow_StartsAWindowOfItsOwn()
        {
            DoubleTapDetector detector = default;
            detector.Press(3f, true);

            Assert.AreEqual(TapKind.Held, detector.Press(3f + Window + 0.05f, true), "two presses a second apart are two toggles, not a double tap");
        }

        [Test]
        public void ASecondPress_WithNothingToDoubleAnymore_StillCompletesTheDouble_OfTheHeldOne()
        {
            DoubleTapDetector detector = default;
            detector.Press(3f, true);

            Assert.AreEqual(TapKind.Double, detector.Press(3.05f, false), "the owner decides what a double does; the detector only times the pair");
        }

        [Test]
        public void Clear_ForgetsAHeldPress_WithoutActingOnIt()
        {
            DoubleTapDetector detector = default;
            detector.Press(3f, true);

            detector.Clear();

            Assert.IsFalse(detector.IsHeld);
            Assert.IsFalse(detector.TakeExpired(3f + Window + 1f));
            Assert.AreEqual(TapKind.Held, detector.Press(3.05f, true), "a press after a clear is a first press");
        }
    }
}
