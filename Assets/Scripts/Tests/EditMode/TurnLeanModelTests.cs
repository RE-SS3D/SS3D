using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The turn lean (Eiko's character controller port). Running straight with frame-to-frame jitter must not
    /// wobble the bank, and stopping a run must not throw the body far back. A real turn still banks into it.
    /// </summary>
    public class TurnLeanModelTests
    {
        private const float RunSpeed = 4f;

        /// <summary>Uneven frames (as a real frame rate is) and a few millimetres of sideways jitter in the position.</summary>
        private static float FrameTime(int frame) => (1f / 60f) * (frame % 3 == 0 ? 1.4f : frame % 3 == 1 ? 0.7f : 0.9f);

        [Test]
        public void StraightRun_WithJitter_DoesNotWobble()
        {
            TurnLeanModel model = new();
            System.Random random = new(7);
            Vector3 position = Vector3.zero;
            float time = 0f;
            float worstRoll = 0f;
            for (int frame = 0; time < 3f; frame++)
            {
                float dt = FrameTime(frame);
                time += dt;
                position += Vector3.forward * (RunSpeed * dt);
                Vector3 jitter = Vector3.right * (float)((random.NextDouble() - 0.5) * 0.008);
                model.Step(position + jitter, Vector3.forward, dt);
                if (time > 0.5f)
                {
                    worstRoll = Mathf.Max(worstRoll, Mathf.Abs(model.Roll));
                }
            }

            Assert.Less(worstRoll, 1f, "A straight run keeps the body level side to side");
        }

        [Test]
        public void HardStop_LeansBackOnlyALittle_AndSettles()
        {
            TurnLeanModel model = new();
            Vector3 position = Vector3.zero;
            float time = 0f;
            float speed = 0f;
            float lowestPitch = 0f;
            float stopAt = 1.5f;
            for (int frame = 0; time < stopAt + 1.5f; frame++)
            {
                float dt = FrameTime(frame);
                time += dt;
                // Up to a run in 0.1 s, run, then stop in 0.08 s (HumanoidController's ramps).
                speed = time < stopAt
                    ? Mathf.MoveTowards(speed, RunSpeed, RunSpeed / 0.1f * dt)
                    : Mathf.MoveTowards(speed, 0f, RunSpeed / 0.08f * dt);
                position += Vector3.forward * (speed * dt);
                model.Step(position, Vector3.forward, dt);
                if (time > stopAt)
                {
                    lowestPitch = Mathf.Min(lowestPitch, model.Pitch);
                }
            }

            Assert.Greater(lowestPitch, -(model.MaxBrakePitch + 0.5f), "Stopping leans back no more than a few degrees");
            Assert.Less(Mathf.Abs(model.Pitch), 0.5f, "and settles upright");
        }

        [Test]
        public void RunningTurn_BanksIntoTheTurn()
        {
            TurnLeanModel model = new();
            const float radius = 3f;
            float omega = RunSpeed / radius;
            float time = 0f;
            float settledRoll = 0f;
            for (int frame = 0; time < 3f; frame++)
            {
                float dt = FrameTime(frame);
                time += dt;
                float angle = omega * time;
                // Counter-clockwise seen from above: the centre of the turn is on the body's left.
                Vector3 position = new(radius * Mathf.Sin(angle), 0f, radius * (1f - Mathf.Cos(angle)));
                Vector3 forward = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                model.Step(position, forward, dt);
                if (time > 2f)
                {
                    settledRoll = model.Roll;
                }
            }

            Assert.Greater(Mathf.Abs(settledRoll), 3f, "A running turn banks noticeably");
        }

        [Test]
        public void TurningOnTheSpot_DoesNotBank()
        {
            TurnLeanModel model = new();
            for (int frame = 0; frame < 120; frame++)
            {
                float yaw = frame * 6f;
                model.Step(Vector3.zero, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, 1f / 60f);
            }

            Assert.AreEqual(0f, model.Roll, 0.01f, "Facing something while standing is not a turn");
            Assert.AreEqual(0f, model.Pitch, 0.01f);
        }
    }
}
