using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    // Guards: the procedural body does not jump in one frame when a source it follows does: the stride clock, the side an aim
    // behind the body is on, a correction step the walk takes over · Not cheaper because: pure rules
    public class PoseJumpTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void JumpFade_FollowsExactly_ThenCrossesAJumpWithoutLeavingItsRange()
        {
            JumpFade fade = default;
            Assert.AreEqual(1f, fade.Step(1f, true, 0.2f, Dt), "nothing shown yet: taken as it is");
            Assert.AreEqual(0.9f, fade.Step(0.9f, false, 0.2f, Dt));

            float last = 0.9f;
            for (int i = 0; i < 20; i++)
            {
                float shown = fade.Step(-1f, i == 0, 0.2f, Dt);
                Assert.Less(Mathf.Abs(shown - last), 0.3f, $"frame {i}");
                Assert.That(shown, Is.InRange(-1f, 0.9f));
                last = shown;
            }

            Assert.AreEqual(-1f, last, 1e-4f);
        }

        [Test]
        public void TurnSide_KeepsItsSideBehind_UnlessTheBodyTurnsTheOtherWay()
        {
            TurnSide side = default;
            Assert.AreEqual(170f, side.Keep(170f, 0f));
            Assert.AreEqual(178f, side.Keep(-178f, 0f), "just past straight behind: still round the right");
            Assert.AreEqual(-178f, side.Keep(-178f, -200f), "the body turns left to it");
            Assert.AreEqual(-150f, side.Keep(-150f, 0f));
            Assert.AreEqual(160f, side.Keep(160f, 0f), "somewhere else at once: the nearer way");
        }

        [Test]
        public void ACorrectionStepTheWalkTakesOver_RisesIntoTheStrideFromNothing()
        {
            FootState foot = new(-1f);
            foot.StartSwing(false);
            foot.SwingProgress = 0.45f;
            Assert.AreEqual(0f, foot.StrideArc);

            foot.JoinStride();
            float last = foot.StrideArc;
            Assert.AreEqual(0f, last, 1e-4f);
            for (float progress = 0.45f; progress <= 1f; progress += 0.05f)
            {
                foot.SwingProgress = progress;
                Assert.Less(Mathf.Abs(foot.StrideArc - last), 0.35f, $"at {progress:0.00}");
                last = foot.StrideArc;
            }
        }

        [Test]
        public void AStumbleInAStrideStep_LetsTheArcDownFromWhereItWas()
        {
            FootState foot = new(1f);
            foot.StartSwing(true);
            foot.SwingProgress = 0.5f;
            float before = foot.StrideArc;
            Assert.AreEqual(1f, before, 1e-4f);

            foot.StartSwing(false);
            foot.SwingProgress = 0f;
            Assert.AreEqual(before, foot.StrideArc, 1e-4f);
            foot.SwingProgress = 0.5f;
            Assert.AreEqual(0f, foot.StrideArc, 1e-4f);
        }
    }
}
