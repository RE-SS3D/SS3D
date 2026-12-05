using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// <see cref="ReachLead.Lead"/>: the server's reach origin moves forward by the drawn-to-stepped gap plus the step velocity
    /// over the inputs it holds, on the floor, capped (body network state Phase 4, P4.8).
    /// </summary>
    public class ReachLeadTests
    {
        private const float TickDelta = 1f / 30f;

        [Test]
        public void AStillBody_GetsNoLead()
        {
            Vector3 lead = ReachLead.Lead(Vector3.one, Vector3.one, Vector3.zero, 3, TickDelta);

            Assert.AreEqual(Vector3.zero, lead);
        }

        [Test]
        public void ARunningBody_LeadsByTheDrawGapAndItsQueuedInputs()
        {
            Vector3 velocity = new(3f, 0f, 0f);
            Vector3 lead = ReachLead.Lead(Vector3.zero, new Vector3(0.1f, 0f, 0f), velocity, 2, TickDelta);

            Assert.AreEqual(0.1f + (3f * 2f * TickDelta), lead.x, 1e-5f);
            Assert.AreEqual(0f, lead.z, 1e-5f);
        }

        [Test]
        public void TheLead_StaysOnTheFloor()
        {
            Vector3 lead = ReachLead.Lead(Vector3.zero, new Vector3(0f, 0.4f, 0.1f), new Vector3(0f, -2f, 0f), 2, TickDelta);

            Assert.AreEqual(0f, lead.y);
            Assert.AreEqual(0.1f, lead.z, 1e-5f);
        }

        [Test]
        public void ALongQueueOrABadTick_IsCapped([Values(-50L, 1000L)] long queued)
        {
            Vector3 lead = ReachLead.Lead(Vector3.zero, Vector3.zero, new Vector3(6f, 0f, 0f), queued, TickDelta);

            Assert.LessOrEqual(lead.x, Mathf.Min(ReachLead.MaxMetres, 6f * ReachLead.MaxQueuedTicks * TickDelta) + 1e-5f);
            Assert.GreaterOrEqual(lead.x, 0f, "A packet tick behind the stepped one counts no queue.");
        }

        [Test]
        public void TheLead_NeverPassesTheCap()
        {
            Vector3 lead = ReachLead.Lead(Vector3.zero, new Vector3(2f, 0f, 0f), new Vector3(6f, 0f, 0f), 10, TickDelta);

            Assert.AreEqual(ReachLead.MaxMetres, lead.magnitude, 1e-5f);
        }
    }
}
