using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// <see cref="FootState.Landed"/>, the footfall footsteps play on: true for exactly the tick a swing comes down, once per
    /// step, and never for feet placed afresh.
    /// </summary>
    public class GaitLandingTests
    {
        private const float Dt = 1f / 60f;

        private static bool FlatFloor(Vector3 point, out Vector3 groundPoint, out Vector3 groundNormal)
        {
            groundPoint = new Vector3(point.x, 0f, point.z);
            groundNormal = Vector3.up;
            return true;
        }

        private static void Tick(GaitGenerator gait, ref Vector3 position, Vector3 velocity)
        {
            position += velocity * Dt;
            gait.Tick(new GaitInput
            {
                RootPosition = position,
                RootYaw = 0f,
                Velocity = velocity,
                DeltaTime = Dt,
            }, FlatFloor);
        }

        [Test]
        public void Walking_EachStepLandsOnce_WhereTheFootIsPlanted()
        {
            GaitGenerator gait = new(new GaitSettings(), 0.15f);
            Vector3 position = Vector3.zero;
            gait.Reset(position, 0f, FlatFloor);
            Vector3 walk = new(0f, 0f, 1.5f);
            int swingsEnded = 0;
            int landings = 0;
            for (int i = 0; i < 240; i++)
            {
                bool leftWasSwinging = gait.Left.IsSwinging;
                bool rightWasSwinging = gait.Right.IsSwinging;
                Tick(gait, ref position, walk);
                foreach ((FootState foot, bool wasSwinging) in new[] { (gait.Left, leftWasSwinging), (gait.Right, rightWasSwinging) })
                {
                    if (wasSwinging && !foot.IsSwinging)
                    {
                        swingsEnded++;
                    }

                    if (foot.Landed)
                    {
                        landings++;
                        Assert.IsFalse(foot.IsSwinging, "A landed foot is down");
                        Assert.AreEqual(foot.PlantPoint, foot.Point, "It landed on its plant");
                    }
                }
            }

            Assert.That(swingsEnded, Is.GreaterThanOrEqualTo(6), "Four seconds of walking takes steps");
            Assert.AreEqual(swingsEnded, landings, "Every step that ends is one landing");
        }

        [Test]
        public void StandingStill_NeverLands()
        {
            GaitGenerator gait = new(new GaitSettings(), 0.15f);
            Vector3 position = Vector3.zero;
            gait.Reset(position, 0f, FlatFloor);
            for (int i = 0; i < 120; i++)
            {
                Tick(gait, ref position, Vector3.zero);
                Assert.IsFalse(gait.Left.Landed || gait.Right.Landed, "No step, no landing");
            }
        }

        [Test]
        public void FeetPlacedAfresh_DoNotCountAsLanding()
        {
            GaitGenerator gait = new(new GaitSettings(), 0.15f);
            Vector3 position = Vector3.zero;
            gait.Reset(position, 0f, FlatFloor);
            Vector3 walk = new(0f, 0f, 1.5f);
            for (int i = 0; i < 240 && !(gait.Left.Landed || gait.Right.Landed); i++)
            {
                Tick(gait, ref position, walk);
            }

            Assert.IsTrue(gait.Left.Landed || gait.Right.Landed, "Walking landed a foot");
            gait.Reset(position, 0f, FlatFloor);
            Assert.IsFalse(gait.Left.Landed || gait.Right.Landed, "A reset is not a step");
        }
    }
}
