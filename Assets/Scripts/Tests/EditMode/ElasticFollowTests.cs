using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Screens;
using UnityEngine;

namespace SS3D.Tests
{
    /// <summary>
    /// The camera's elastic follow with the game's spring: it runs a little ahead of a running body without lagging at the
    /// start, settles back on it without swinging behind when it stops, never stretches past its limit, keeps its height, goes
    /// along at once when the body is put somewhere else, and comes in to the body while the view turns.
    /// </summary>
    public class ElasticFollowTests
    {
        private const float Dt = 1f / 60f;
        private const float RunSpeed = 4f;
        private const float Loose = 2f;
        private static readonly SpringShape Spring = new(1.3f, 1.2f, 2.4f);
        private static readonly Vector3 Start = new(0f, 1.27f, 0f);

        [Test]
        public void ItStartsOnTheBody()
        {
            ElasticFollow follow = default;

            Assert.That(follow.Step(Start, Loose, Spring, Dt), Is.EqualTo(Start));
        }

        [Test]
        public void ItLeadsARunningBodyAndSettlesBackWhenItStops()
        {
            ElasticFollow follow = default;
            Vector3 body = Start;
            Vector3 point = follow.Step(body, Loose, Spring, Dt);
            float behind = 0f;
            for (float time = 0f; time < 2f; time += Dt)
            {
                body.x += RunSpeed * Dt;
                point = follow.Step(body, Loose, Spring, Dt);
                behind = Mathf.Max(behind, body.x - point.x);
            }

            Assert.That(behind, Is.LessThan(0.15f), "behind the body as it sets off");
            Assert.That(point.x - body.x, Is.InRange(0.15f, 0.3f), "ahead of the running body");

            float ahead = 0f;
            for (float time = 0f; time < 4f; time += Dt)
            {
                point = follow.Step(body, Loose, Spring, Dt);
                ahead = Mathf.Max(ahead, point.x - body.x);
                Assert.That(point.x - body.x, Is.GreaterThan(-0.01f), "it does not swing back behind the body");
                Assert.That(point.y, Is.EqualTo(Start.y).Within(0.0001f), "the height never changes");
            }

            Assert.That(ahead, Is.LessThan(0.4f), "ahead of the body after it stops");
            Assert.That(Vector3.Distance(point, body), Is.LessThan(0.005f), "settled on it");
        }

        [Test]
        public void AFastBodyNeverStretchesItPastTheLimit()
        {
            const float limit = 0.5f;
            ElasticFollow follow = default;
            Vector3 body = Start;

            for (int i = 0; i < 120; i++)
            {
                body.x += 30f * Dt;
                Assert.That(Vector3.Distance(follow.Step(body, limit, Spring, Dt), body), Is.LessThanOrEqualTo(limit + 0.0001f));
            }
        }

        [Test]
        public void ABodyPutElsewhereTakesItAlongAtOnce()
        {
            ElasticFollow follow = default;
            Vector3 body = Start;
            Run(ref follow, ref body, RunSpeed, 1f, Loose);

            body.z += ElasticFollow.TeleportMeters + 1f;

            Assert.That(follow.Step(body, Loose, Spring, Dt), Is.EqualTo(body));
        }

        /// <summary>Running forward as the view has it while turning it: the body stays put on screen, then in the middle.</summary>
        [Test]
        public void TurningTheViewBringsItInToTheBodyWithoutSwingingItAcrossTheScreen()
        {
            const float turnRate = 120f;
            ElasticFollow follow = default;
            Vector3 body = Start;
            Vector3 point = Run(ref follow, ref body, RunSpeed, 2f, Loose);
            float lead = Vector3.Distance(point, body);
            float yaw = 0f;
            float sideways = 0f;

            for (float time = 0f; time < 0.5f; time += Dt)
            {
                yaw += turnRate * Dt;
                body += Quaternion.Euler(0f, yaw, 0f) * Vector3.right * (RunSpeed * Dt);
                follow.Turn(turnRate * Dt, Dt);
                point = follow.Step(body, Loose, Spring, Dt);
                sideways = Mathf.Max(sideways, Mathf.Abs((Quaternion.Euler(0f, -yaw, 0f) * (point - body)).z));
            }

            Assert.That(sideways, Is.LessThan(0.03f), "across the screen while turning");
            Assert.That(Vector3.Distance(point, body), Is.LessThan(0.02f), "centred on the body while turning");

            for (float time = 0f; time < 2f; time += Dt)
            {
                body += Quaternion.Euler(0f, yaw, 0f) * Vector3.right * (RunSpeed * Dt);
                follow.Turn(0f, Dt);
                point = follow.Step(body, Loose, Spring, Dt);
            }

            Assert.That(Vector3.Distance(point, body), Is.EqualTo(lead).Within(0.03f), "ahead again after the turn");
        }

        private static Vector3 Run(ref ElasticFollow follow, ref Vector3 body, float speed, float seconds, float limit)
        {
            Vector3 point = follow.Step(body, limit, Spring, Dt);
            for (float time = 0f; time < seconds; time += Dt)
            {
                body.x += speed * Dt;
                point = follow.Step(body, limit, Spring, Dt);
            }

            return point;
        }
    }
}
