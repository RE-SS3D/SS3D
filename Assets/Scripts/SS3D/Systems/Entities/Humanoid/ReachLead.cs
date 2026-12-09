using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server: how far ahead of the body the server draws its moving owner was when it sent a request
    /// (Documents/architecture/systems/body-network.md Phase 4, P4.8; tech-debt P1.9). A request arrives with the
    /// owner's input of the same tick, but the server steps that input only after the ones queued before it, and draws the
    /// body a tick behind its step. A reach check that fails from where the server draws the body is tried again from there
    /// plus the lead (<c>RangeLimit.InReach</c>; <c>Hand</c> offers it to interactions as
    /// <see cref="SS3D.Interactions.Interfaces.IInteractionReachLead"/>). The lead lies along the server's own step velocity,
    /// so standing still gives none and the owner can't claim one without moving that fast on the server; it is capped at
    /// <see cref="MaxMetres"/>.
    /// </summary>
    public static class ReachLead
    {
        /// <summary>The most a reach origin is moved forward (metres).</summary>
        public const float MaxMetres = 0.5f;

        /// <summary>The most queued inputs counted: a stalled or lying packet tick can't stretch the lead further.</summary>
        public const int MaxQueuedTicks = 10;

        /// <summary>
        /// The lead on the floor: from the drawn root to the stepped one, plus the step velocity over the inputs the server
        /// holds but hasn't stepped. Pure, so EditMode tests it (<c>ReachLeadTests</c>).
        /// </summary>
        public static Vector3 Lead(Vector3 drawn, Vector3 stepped, Vector3 stepVelocity, long queuedTicks, float tickDelta)
        {
            Vector3 lead = stepped - drawn + (stepVelocity * (Math.Clamp(queuedTicks, 0L, MaxQueuedTicks) * tickDelta));
            lead.y = 0f;
            return Vector3.ClampMagnitude(lead, MaxMetres);
        }

        /// <summary>
        /// The lead for a request <paramref name="source"/> (a hand, or anything on a body) makes now. Zero off the server,
        /// for a body no client owns, for the host's own and for anything that isn't a stepped body.
        /// </summary>
        public static Vector3 ServerLeadFor(Component source)
        {
            if (!TryServerStepped(source, out HumanoidLivingController living))
            {
                return Vector3.zero;
            }

            // One tick more than the gap between the newest packet and the last stepped input: measured in mppm:server-walking,
            // the origin otherwise trailed the running owner by a tick's travel (12–16 cm) on the frame a packet arrives,
            // which is when its request is checked. Overshoot only adds slack.
            long queued = QueuedInputs(living) + 1;
            return Lead(living.transform.position, living.ServerRoot, living.StepVelocity, queued, (float)living.TimeManager.TickDelta);
        }

        /// <summary>
        /// Server: the owner's inputs not stepped yet for the body <paramref name="source"/> is on (refusal lines), or -1 where
        /// <see cref="ServerLeadFor"/> gives no lead.
        /// </summary>
        public static long ServerQueuedInputsFor(Component source)
        {
            return TryServerStepped(source, out HumanoidLivingController living) ? QueuedInputs(living) : -1L;
        }

        /// <summary>Server: the owner's inputs (by its newest packet's tick) not stepped yet; the server's body trails by these.</summary>
        internal static long QueuedInputs(HumanoidLivingController living) =>
            (long)living.Owner.PacketTick.LastRemoteTick - living.ServerStepInputTick;

        /// <summary>The body <paramref name="source"/> is on, when this server steps it for a remote owner.</summary>
        private static bool TryServerStepped(Component source, out HumanoidLivingController living)
        {
            living = source != null ? source.GetComponentInParent<HumanoidLivingController>() : null;
            return living != null && living.IsServerInitialized && living.Owner.IsValid && !living.IsOwner;
        }

        /// <summary>
        /// Whether <paramref name="inRange"/> holds from <paramref name="origin"/>, or from it plus the server's lead for
        /// <paramref name="source"/> (the same rule as <c>RangeLimit.InReach</c>).
        /// </summary>
        public static bool InReach(Component source, Vector3 origin, Func<Vector3, bool> inRange)
        {
            if (inRange(origin))
            {
                return true;
            }

            Vector3 lead = ServerLeadFor(source);
            return lead != Vector3.zero && inRange(origin + lead);
        }
    }
}
