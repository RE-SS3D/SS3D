#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using FishNet.Managing;
using FishNet.Managing.Transporting;
using SS3D.Networking;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Server: where a body a remote client runs is heading, for <see cref="AirLockOpener"/>'s proximity check. The
    /// server's copy of that body trails the client by the one-way delay and the inputs it holds but hasn't stepped, and the
    /// open state takes another one-way trip back, so a door that opens when the server's copy reaches it is still shut on
    /// the client: the client bumps the leaves while the server's copy walks through, and the next correction snaps it
    /// across. The door is tested from the body plus this lead as well, so it opens about as early as the client needs it.
    /// The lead lies along the server's own step velocity, like <see cref="ReachLead"/> (whose inputs it reads), so a body
    /// standing still or creeping gets none, and the client can't claim one without moving that fast on the server.
    /// </summary>
    public static class AirlockApproachLead
    {
        /// <summary>
        /// The most the proximity point is moved forward (metres): what a body running at 4 m/s needs at about a 150 ms round
        /// trip. mppm:airlock-approach measured it there: capped at 2 m the client still waited 0.42 s at sliding leaves and
        /// was snapped 53 cm; at 3.5 m the leaves were clear when it arrived. A longer round trip still bumps a little; the cap
        /// keeps a door from opening for someone running past it a room away.
        /// </summary>
        public const float MaxMetres = 3.5f;

        /// <summary>Below this step speed (m/s) there is no lead: half a walk, so a shuffle or a push changes nothing.</summary>
        public const float MinSpeed = 0.75f;

        /// <summary>
        /// Seconds from the open command until a standard airlock's leaves let a body through: <c>AirlockOpening.anim</c>
        /// holds them still for 0.17 s, and the 0.5 m gap a body's 0.25 m capsule needs opens at 0.65 s (the double airlock's
        /// at 0.47 s; measured on the prefabs' leaf colliders, 2026-12-08).
        /// </summary>
        public const float LeavesClearSeconds = 0.65f;

        /// <summary>
        /// The leaves' slide is led by nothing up to the first of these round trips and in full from the second (seconds). On
        /// a good connection the client waits at sliding leaves as a host does, and the server's copy waits with it; led in
        /// full there, the door opened 3 m ahead of a runner at 9 ms (v0.24 playtest, the owner, 2026-12-10).
        /// </summary>
        public const float SlideFromRoundTripSeconds = 0.05f;
        public const float SlideFullRoundTripSeconds = 0.15f;

        /// <summary>The most round trip counted (seconds): a stalled or spiking peer can't stretch the lead further.</summary>
        public const float MaxRoundTripSeconds = 0.5f;

        /// <summary>Server: true while mppm:airlock-approach runs its no-lead pass, to show the bump the lead removes.</summary>
        internal static bool SuppressedForTests { get; set; }

        /// <summary>
        /// The lead on the floor: from the drawn root to the stepped one, then the step velocity over the inputs the server
        /// holds, the round trip and, on a slow connection, the leaves' slide. Zero below <see cref="MinSpeed"/>. Pure, so EditMode tests it
        /// (<c>AirlockApproachLeadTests</c>).
        /// </summary>
        public static Vector3 Lead(Vector3 drawn, Vector3 stepped, Vector3 stepVelocity, long queuedTicks, float tickDelta, float roundTripSeconds)
        {
            if (!IsMoving(stepVelocity))
            {
                return Vector3.zero;
            }

            Vector3 velocity = new(stepVelocity.x, 0f, stepVelocity.z);

            float seconds = (Math.Clamp(queuedTicks, 0L, ReachLead.MaxQueuedTicks) * tickDelta)
                + Mathf.Clamp(roundTripSeconds, 0f, MaxRoundTripSeconds)
                + SlideSeconds(roundTripSeconds);
            Vector3 lead = stepped - drawn + (velocity * seconds);
            lead.y = 0f;
            return Vector3.ClampMagnitude(lead, MaxMetres);
        }

        private static bool IsMoving(Vector3 stepVelocity) =>
            (stepVelocity.x * stepVelocity.x) + (stepVelocity.z * stepVelocity.z) >= MinSpeed * MinSpeed;

        /// <summary>How much of the leaves' slide a round trip this long leads by (seconds).</summary>
        public static float SlideSeconds(float roundTripSeconds) =>
            LeavesClearSeconds * Mathf.InverseLerp(SlideFromRoundTripSeconds, SlideFullRoundTripSeconds, roundTripSeconds);

        /// <summary>
        /// The lead for <paramref name="body"/> now. Zero off the server, for a body no client owns, for the host's own
        /// and for anything that isn't a stepped body: those keep the plain check. The same for every door, so work it out
        /// once per body (<see cref="AirLockApproach"/>).
        /// </summary>
        public static Vector3 ServerLeadFor(Component body)
        {
            if (SuppressedForTests)
            {
                return Vector3.zero;
            }

            HumanoidLivingController living = body != null ? body.GetComponent<HumanoidLivingController>() : null;
            // Standing still first: the round trip behind it is read through reflection.
            if (living == null || !living.IsServerInitialized || !living.Owner.IsValid || living.IsOwner || !IsMoving(living.StepVelocity))
            {
                return Vector3.zero;
            }

            // Read here rather than through a counter on the controller, as ReachLead does: one tick more than the gap
            // between the newest packet and the last stepped input.
            long queued = (long)living.Owner.PacketTick.LastRemoteTick - living.ServerStepInputTick + 1;
            return Lead(living.transform.position, living.ServerRoot, living.StepVelocity, queued, (float)living.TimeManager.TickDelta,
                RoundTripSeconds(living.NetworkManager, living.Owner));
        }

        /// <summary>
        /// The owner's round trip: the transport's reading, plus FishNet's latency simulator when it runs. The simulator
        /// delays what FishNet sends above the transport, so the transport's own pings never see it; the walking harness
        /// (<c>ServerWalkingAutomation</c>) sets the same delay on both peers, so this side's counts twice.
        /// </summary>
        private static float RoundTripSeconds(NetworkManager network, FishNet.Connection.NetworkConnection owner)
        {
            int? transportMs = TransportRoundTrip.ToClient(network, owner);
            float ms = transportMs ?? 0;
            LatencySimulator simulator = network != null ? network.TransportManager.LatencySimulator : null;
            if (simulator != null && simulator.GetEnabled())
            {
                ms += 2f * simulator.GetLatency();
            }

            return ms / 1000f;
        }
    }
}
