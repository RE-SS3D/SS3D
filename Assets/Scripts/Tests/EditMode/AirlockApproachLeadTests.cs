using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Furniture;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// <see cref="AirlockApproachLead.Lead"/>: an airlock tests a remote client's moving body ahead of itself, by the
    /// drawn-to-stepped gap plus its step velocity over the queued inputs, the round trip and the leaves' slide, on the
    /// floor and capped.
    /// </summary>
    public class AirlockApproachLeadTests
    {
        private const float TickDelta = 1f / 30f;

        [Test]
        public void AStillBody_GetsNoLead()
        {
            Vector3 lead = AirlockApproachLead.Lead(Vector3.one, Vector3.one, Vector3.zero, 3, TickDelta, 0.25f);

            Assert.AreEqual(Vector3.zero, lead);
        }

        [Test]
        public void ASlowBody_GetsNoLead()
        {
            Vector3 velocity = new(AirlockApproachLead.MinSpeed * 0.9f, 0f, 0f);
            Vector3 lead = AirlockApproachLead.Lead(Vector3.zero, new Vector3(0.05f, 0f, 0f), velocity, 3, TickDelta, 0.25f);

            Assert.AreEqual(Vector3.zero, lead);
        }

        [Test]
        public void AWalkingBody_LeadsAlongItsVelocity()
        {
            Vector3 velocity = new(0f, 0f, 1.5f);
            Vector3 lead = AirlockApproachLead.Lead(Vector3.zero, new Vector3(0f, 0f, 0.05f), velocity, 2, TickDelta, 0.2f);

            float seconds = (2f * TickDelta) + 0.2f + AirlockApproachLead.LeavesClearSeconds;
            Assert.AreEqual(0.05f + (1.5f * seconds), lead.z, 1e-5f);
            Assert.AreEqual(0f, lead.x, 1e-5f);
        }

        [Test]
        public void ARunningBody_IsCapped()
        {
            Vector3 lead = AirlockApproachLead.Lead(Vector3.zero, new Vector3(0.1f, 0f, 0f), new Vector3(4f, 0f, 0f), 3, TickDelta, 0.25f);

            Assert.AreEqual(AirlockApproachLead.MaxMetres, lead.magnitude, 1e-5f);
            Assert.Greater(lead.x, 0f);
        }

        [Test]
        public void ARunnerOnAGoodConnection_GetsNoLeadForTheLeaves()
        {
            // 9 ms, two ticks queued: the door opened 3 m early in the v0.24 playtest.
            Vector3 lead = AirlockApproachLead.Lead(Vector3.zero, Vector3.zero, new Vector3(4f, 0f, 0f), 2, TickDelta, 0.009f);

            Assert.AreEqual(4f * ((2f * TickDelta) + 0.009f), lead.x, 1e-5f);
        }

        [Test]
        public void TheLeavesSlide_IsLedInFull_OnASlowConnection()
        {
            Assert.AreEqual(0f, AirlockApproachLead.SlideSeconds(AirlockApproachLead.SlideFromRoundTripSeconds), 1e-5f);
            Assert.AreEqual(AirlockApproachLead.LeavesClearSeconds, AirlockApproachLead.SlideSeconds(0.15f), 1e-5f);
        }

        [Test]
        public void TheLead_StaysOnTheFloor()
        {
            Vector3 lead = AirlockApproachLead.Lead(Vector3.zero, new Vector3(0f, 0.4f, 0f), new Vector3(1f, -3f, 0f), 0, TickDelta, 0.2f);

            Assert.AreEqual(0f, lead.y);
            Assert.AreEqual(0.2f + AirlockApproachLead.LeavesClearSeconds, lead.x, 1e-5f, "Falling speed counts neither toward the lead nor toward the minimum.");
        }

        [Test]
        public void ABadTickOrRoundTrip_IsBounded([Values(-50L, 1000L)] long queued, [Values(-1f, 30f)] float roundTrip)
        {
            Vector3 lead = AirlockApproachLead.Lead(Vector3.zero, Vector3.zero, new Vector3(1f, 0f, 0f), queued, TickDelta, roundTrip);

            float most = (ReachLead.MaxQueuedTicks * TickDelta) + AirlockApproachLead.MaxRoundTripSeconds + AirlockApproachLead.LeavesClearSeconds;
            Assert.LessOrEqual(lead.x, most + 1e-5f);
            Assert.GreaterOrEqual(lead.x, 0f, "A packet tick behind the stepped one or a negative round trip counts nothing.");
        }
    }
}
