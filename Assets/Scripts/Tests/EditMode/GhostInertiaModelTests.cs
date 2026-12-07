using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The ghost's trail (<see cref="GhostInertiaModel"/>): it hangs behind a moving ghost, swings past when the ghost
    /// stops and then settles, swings with a turn on the spot, and ignores teleports.
    /// </summary>
    public class GhostInertiaModelTests
    {
        private const float Dt = 1f / 60f;
        private const float Speed = 8f;

        [Test]
        public void StillGhost_HasNoTrail()
        {
            GhostInertiaModel model = new();
            model.Reset(Vector3.zero, 0f);
            for (int i = 0; i < 120; i++)
            {
                model.Step(Vector3.zero, 0f, Dt);
            }

            Assert.Less(model.Lag.magnitude, 1e-4f);
            Assert.Less(model.Energy, 1e-3f);
        }

        [Test]
        public void MovingGhost_TrailHangsBehind_WithinItsLimit()
        {
            GhostInertiaModel model = new();
            Vector3 position = Vector3.zero;
            model.Reset(position, 0f);
            for (int i = 0; i < 120; i++)
            {
                position += Vector3.forward * (Speed * Dt);
                model.Step(position, 0f, Dt);
            }

            Assert.Less(Vector3.Dot(model.Lag, Vector3.forward), -0.1f, "The trail points back along the way the ghost came");
            Assert.LessOrEqual(model.Lag.magnitude, model.MaxLag + 1e-4f);
            Assert.Greater(model.Energy, 0.5f, "A ghost flying flat out wobbles hard");
        }

        [Test]
        public void StoppingGhost_TrailSwingsPast_ThenSettles()
        {
            GhostInertiaModel model = new();
            Vector3 position = Vector3.zero;
            model.Reset(position, 0f);
            for (int i = 0; i < 90; i++)
            {
                position += Vector3.forward * (Speed * Dt);
                model.Step(position, 0f, Dt);
            }

            float furthestAhead = 0f;
            for (int i = 0; i < 60; i++)
            {
                model.Step(position, 0f, Dt);
                furthestAhead = Mathf.Max(furthestAhead, Vector3.Dot(model.Lag, Vector3.forward));
            }

            Assert.Greater(furthestAhead, 0.05f, "The trail overshoots ahead of a ghost that stops: the wobble");

            for (int i = 0; i < 360; i++)
            {
                model.Step(position, 0f, Dt);
            }

            Assert.Less(model.Lag.magnitude, 0.01f, "Six seconds after stopping the trail has settled");
            Assert.Less(model.Energy, 0.1f);
        }

        [Test]
        public void TurningOnTheSpot_SwingsTheHeadingTrail()
        {
            GhostInertiaModel model = new();
            model.Reset(Vector3.zero, 0f);
            float yaw = 0f;
            float largest = 0f;
            for (int i = 0; i < 30; i++)
            {
                yaw += 360f * Dt;
                model.Step(Vector3.zero, yaw, Dt);
                largest = Mathf.Max(largest, Mathf.Abs(model.YawLag));
            }

            Assert.Greater(largest, 5f);
            Assert.LessOrEqual(largest, model.MaxYawLag + 1e-3f);
            Assert.Less(model.Lag.magnitude, 1e-4f, "Turning does not move the trail's centre");
        }

        [Test]
        public void HeadingAcrossTheWrap_IsNotAFullTurn()
        {
            GhostInertiaModel model = new();
            model.Reset(Vector3.zero, 359f);
            model.Step(Vector3.zero, 1f, Dt);

            Assert.Less(Mathf.Abs(model.YawLag), 3f, "359° to 1° is a 2° turn");
        }

        [Test]
        public void Teleport_LeavesNoTrail()
        {
            GhostInertiaModel model = new();
            model.Reset(Vector3.zero, 0f);
            model.Step(new Vector3(40f, 0f, 0f), 0f, Dt);

            Assert.Less(model.Lag.magnitude, 1e-4f);
            Assert.Less(model.Energy, 1e-3f);
        }

        [Test]
        public void LongFrame_StaysStable()
        {
            GhostInertiaModel model = new();
            Vector3 position = Vector3.zero;
            model.Reset(position, 0f);
            for (int i = 0; i < 20; i++)
            {
                position += Vector3.forward * (Speed * 0.25f);
                model.Step(position, 0f, 0.25f);
            }

            for (int i = 0; i < 20; i++)
            {
                model.Step(position, 0f, 0.25f);
            }

            Assert.That(float.IsNaN(model.Lag.x), Is.False);
            Assert.LessOrEqual(model.Lag.magnitude, model.MaxLag + 1e-4f);
        }
    }
}
