using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;

namespace EditorTests
{
    /// <summary>
    /// A standing body goes Downed through a ragdoll fall (the owner, 2026-12-08: "can we try ragdolling into downed instead"):
    /// the write becomes a collapse, Downed asked again during the fall changes nothing, and the body lies down Downed once its
    /// hips settle, or at the longest fall.
    /// </summary>
    public class DownedRagdollFallTests
    {
        private const float MinSeconds = 0.6f;
        private const float MaxSeconds = 2.5f;
        private const float SettleSpeed = 0.3f;
        private const float Dt = 0.1f;

        private static DownedRagdollFall Fall(bool enabled = true) => new(enabled, MinSeconds, MaxSeconds, SettleSpeed);

        [Test]
        public void StandingBodyGoingDowned_RagdollsFirst_ThenLiesDownOnceItsHipsSettle()
        {
            DownedRagdollFall fall = Fall();
            BodyPresentationState state = BodyPresentationState.Downed;
            Assert.IsTrue(fall.Redirect(ref state, standing: true));
            Assert.AreEqual(BodyPresentationState.Collapsed, state, "A standing body went straight to Downed.");
            Assert.IsTrue(fall.Falling);

            BodyPresentationState again = BodyPresentationState.Downed;
            Assert.IsFalse(fall.Redirect(ref again, standing: false), "Health's Downed during the fall cut it short.");

            // Still before the shortest fall: it keeps falling, however still.
            for (float t = Dt; t < MinSeconds - 0.01f; t += Dt)
            {
                Assert.IsFalse(fall.Settle(0f, Dt), $"The fall lay down after {t:0.0} s.");
            }

            Assert.IsFalse(fall.Settle(SettleSpeed + 0.5f, Dt), "A fall still moving lay down.");
            Assert.IsTrue(fall.Settle(SettleSpeed * 0.5f, Dt), "A settled fall did not lie down.");
            Assert.IsFalse(fall.Falling);

            // The write that lays it down goes through as Downed.
            BodyPresentationState down = BodyPresentationState.Downed;
            Assert.IsTrue(fall.Redirect(ref down, standing: false));
            Assert.AreEqual(BodyPresentationState.Downed, down);
        }

        [Test]
        public void FallThatNeverSettles_LiesDownAtTheLongestFall()
        {
            DownedRagdollFall fall = Fall();
            BodyPresentationState state = BodyPresentationState.Downed;
            fall.Redirect(ref state, standing: true);
            int frames = 0;
            while (!fall.Settle(5f, Dt))
            {
                frames++;
                Assert.Less(frames, 100, "A sliding fall never lay down.");
            }

            Assert.That((frames + 1) * Dt, Is.EqualTo(MaxSeconds).Within(Dt + 1e-4f));
        }

        [Test]
        public void OtherWrites_EndTheFall_AndABodyNotStandingOrWithItOff_GoesDownedAsBefore()
        {
            DownedRagdollFall fall = Fall();
            BodyPresentationState state = BodyPresentationState.Downed;
            fall.Redirect(ref state, standing: true);
            BodyPresentationState up = BodyPresentationState.Locomotion;
            Assert.IsTrue(fall.Redirect(ref up, standing: false), "Healing during the fall was refused.");
            Assert.AreEqual(BodyPresentationState.Locomotion, up);
            Assert.IsFalse(fall.Falling, "Healing during the fall left it falling.");
            Assert.IsFalse(fall.Settle(0f, MaxSeconds), "An ended fall lay down.");

            state = BodyPresentationState.Downed;
            fall.Redirect(ref state, standing: true);
            BodyPresentationState collapsed = BodyPresentationState.Collapsed;
            Assert.IsTrue(fall.Redirect(ref collapsed, standing: false));
            Assert.AreEqual(BodyPresentationState.Collapsed, collapsed);
            Assert.IsFalse(fall.Settle(0f, MaxSeconds), "A body that turned Critical during the fall lay down Downed.");

            BodyPresentationState fromTheFloor = BodyPresentationState.Downed;
            Assert.IsTrue(fall.Redirect(ref fromTheFloor, standing: false));
            Assert.AreEqual(BodyPresentationState.Downed, fromTheFloor, "A body already on the floor ragdolled.");

            DownedRagdollFall off = Fall(enabled: false);
            BodyPresentationState clip = BodyPresentationState.Downed;
            Assert.IsTrue(off.Redirect(ref clip, standing: true));
            Assert.AreEqual(BodyPresentationState.Downed, clip, "With the ragdoll fall off, the body did not play the clip fall.");
            Assert.IsFalse(off.Falling);
        }
    }
}
