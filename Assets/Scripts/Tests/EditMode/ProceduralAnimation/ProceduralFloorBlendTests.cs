using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The floor's blends (the owner, 2026-12-08: "the going to downed animation is very rough"): they ease in and out, and the
    /// pose a blend starts from plays on with the motion it had, slowing, instead of freezing.
    /// </summary>
    public class ProceduralFloorBlendTests
    {
        private const float Dt = 1f / 60f;
        private const float HalfLife = 0.05f;

        [Test]
        public void PoseCarry_PlaysOnTheMotionTheBlendStartsWith_SlowingByItsHalfLife()
        {
            // One bone turning 60°/s about up, the hips moving 0.6 m/s forward.
            Quaternion[] older = { Quaternion.identity };
            Quaternion[] recent = { Quaternion.AngleAxis(1f, Vector3.up) };
            Quaternion[] into = new Quaternion[1];
            PoseCarry carry = new();
            carry.Observe(older, new Vector3(0f, 1f, 0f), Quaternion.identity, Dt);
            carry.Observe(recent, new Vector3(0f, 1f, 0.01f), Quaternion.identity, Dt);
            carry.Begin();

            carry.Advance(Dt, HalfLife);
            Vector3 hips = Vector3.zero;
            Quaternion hipsRotation = Quaternion.identity;
            carry.PlayOn(recent, into, ref hips, ref hipsRotation);
            Vector3 turned = PoseCarry.TurnBetween(recent[0], into[0]);
            float slowing = Mathf.Log(2f) / HalfLife;
            float firstFrame = (1f - Mathf.Exp(-slowing * Dt)) / slowing;
            Assert.That(turned.magnitude * Mathf.Rad2Deg, Is.EqualTo(60f * firstFrame).Within(0.01f), "The first frame did not carry the turn on.");
            Assert.That(Vector3.Angle(turned, Vector3.up), Is.LessThan(0.5f), "The carried turn went another way.");
            Assert.That(60f * firstFrame, Is.GreaterThan(0.8f).And.LessThan(1f), "The first frame did not move on at about the speed it had.");

            // Long after, the motion has run out: it carried half-life / ln 2 seconds' worth.
            carry.Advance(10f, HalfLife);
            hips = new Vector3(0f, 1f, 0.01f);
            carry.PlayOn(recent, into, ref hips, ref hipsRotation);
            float most = HalfLife / Mathf.Log(2f);
            Assert.That(PoseCarry.TurnBetween(recent[0], into[0]).magnitude * Mathf.Rad2Deg, Is.EqualTo(60f * most).Within(0.01f));
            Assert.That(hips.z - 0.01f, Is.EqualTo(0.6f * most).Within(1e-4f), "The hips did not carry on.");
        }

        [Test]
        public void PoseCarry_CapsASnap_AndCarriesNothingWithoutTwoPosesOrAHalfLife()
        {
            Quaternion[] older = { Quaternion.identity };
            Quaternion[] recent = { Quaternion.AngleAxis(30f, Vector3.right) };
            Quaternion[] into = new Quaternion[1];
            Vector3 hips = Vector3.zero;
            Quaternion hipsRotation = Quaternion.identity;

            // 30° in a frame is 1800°/s: carried at the cap.
            PoseCarry carry = new();
            carry.Observe(older, Vector3.zero, Quaternion.identity, Dt);
            carry.Observe(recent, Vector3.zero, Quaternion.identity, Dt);
            carry.Begin();
            carry.Advance(10f, HalfLife);
            carry.PlayOn(recent, into, ref hips, ref hipsRotation);
            float capped = PoseCarry.MaxTurnSpeed * HalfLife / Mathf.Log(2f);
            Assert.That(PoseCarry.TurnBetween(recent[0], into[0]).magnitude, Is.EqualTo(capped).Within(1e-3f), "A snap was carried uncapped.");

            carry.Begin();
            carry.Advance(Dt, 0f);
            carry.PlayOn(recent, into, ref hips, ref hipsRotation);
            Assert.That(Quaternion.Angle(recent[0], into[0]), Is.LessThan(1e-3f), "No half-life still carried.");

            PoseCarry once = new();
            once.Observe(recent, Vector3.zero, Quaternion.identity, Dt);
            once.Begin();
            once.Advance(Dt, HalfLife);
            once.PlayOn(recent, into, ref hips, ref hipsRotation);
            Assert.That(Quaternion.Angle(recent[0], into[0]), Is.LessThan(1e-3f), "One pose seen gave a motion to carry.");
            Assert.AreEqual(Vector3.zero, hips);
        }

        [Test]
        public void FloorBlend_EasesInAndOut_OnTheGamesClock()
        {
            FloorTimeline timeline = new();
            timeline.StartBlend(ProceduralFloorPhase.BlendingDown);
            float step = GetUpAnimation.BlendInSeconds / 10f;
            float[] eased = new float[10];
            for (int i = 1; i < 10; i++)
            {
                timeline.TickBlend(step);
                Assert.That(timeline.Blend, Is.EqualTo(i / 10f).Within(1e-4f), "The blend's clock is not the game's.");
                eased[i] = timeline.EasedBlend;
            }

            Assert.That(eased[1], Is.LessThan(0.05f), "The blend set off at full speed.");
            Assert.That(eased[5], Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(eased[5] - eased[4], Is.GreaterThan(0.1f), "The blend's middle is no quicker than a linear one.");
            Assert.That(1f - eased[9], Is.LessThan(0.05f), "The blend arrived at full speed.");
            Assert.That(eased[9] - eased[8], Is.EqualTo(eased[2] - eased[1]).Within(1e-4f), "The blend does not arrive as it set off.");

            timeline.TickBlend(GetUpAnimation.BlendInSeconds);
            Assert.AreEqual(ProceduralFloorPhase.Lying, timeline.Phase, "The blend did not end on the game's clock.");
        }
    }
}
