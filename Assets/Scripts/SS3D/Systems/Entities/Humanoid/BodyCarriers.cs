using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>Something a body stands on that carries it along: a running conveyor belt.</summary>
    public interface IBodyCarrier
    {
        /// <summary>
        /// Where a body whose feet are at <paramref name="position"/> is carried, m/s, by how the carrier ran at server tick
        /// <paramref name="seenTick"/>; zero for one that isn't on it. <paramref name="centred"/> is
        /// for a body nobody walks: it drifts to the carrier's middle too.
        /// </summary>
        Vector3 VelocityAt(Vector3 position, uint seenTick, bool centred);
    }

    /// <summary>
    /// What carries bodies, for the movement step. A remote owner predicts its body ahead of the server but sees the belts as
    /// they were, so the server's step and the owner's replays all ask how the belt ran at the input's
    /// <see cref="BodyMoveReplicate.SeenTick"/> (as <see cref="BodyStepHolds"/> does for doors) and agree. Carriers register
    /// while enabled.
    /// </summary>
    public static class BodyCarriers
    {
        /// <summary>How far a body at <paramref name="position"/> is carried in a step of <paramref name="deltaTime"/>.</summary>
        public static Vector3 MoveAt(Vector3 position, uint seenTick, float deltaTime, bool centred = false)
        {
            IReadOnlyList<IBodyCarrier> carriers = SceneRegistry<IBodyCarrier>.All;
            for (int i = 0; i < carriers.Count; i++)
            {
                Vector3 velocity = carriers[i].VelocityAt(position, seenTick, centred);
                if (velocity != Vector3.zero)
                {
                    return velocity * deltaTime;
                }
            }

            return Vector3.zero;
        }

        /// <summary>
        /// The same for <paramref name="body"/>, a standing one. One getting in or out of a seat isn't carried, and neither is the
        /// seat: carried alone, it would come apart from it.
        /// </summary>
        public static Vector3 MoveOf(Transform body, uint seenTick, float deltaTime, bool centred = false) =>
            SeatRegistry.TryGetSeatOf(body.gameObject, out ISeat seat) && seat.Phase != SeatPhase.Seated
                ? Vector3.zero
                : MoveAt(body.position, seenTick, deltaTime, centred);

        /// <summary>
        /// Takes a body that is getting up along, and to the carrier's middle: its walk is off until it stands. False for any
        /// other, and one that nothing carries.
        /// </summary>
        internal static bool TakeRising(Ragdoll ragdoll, CharacterController controller, uint seenTick, float deltaTime, ref BodyMoveState move)
        {
            if (ragdoll == null || !ragdoll.IsGettingUp)
            {
                return false;
            }

            Vector3 from = ragdoll.transform.position;
            if (BodyMover.Slide(controller, MoveAt(from, seenTick, deltaTime, centred: true)) == Vector3.zero)
            {
                return false;
            }

            PaneStep.Hold(ragdoll.transform, from, ref move);
            return true;
        }

        /// <summary>
        /// Owner: tracks when the body's seat phase changes or transitions on a running belt, and fades non-teleport reconcile
        /// jumps via <see cref="BodyRootSmoother.Absorb"/> alongside grid changes and ragdoll get-ups.
        /// </summary>
        internal struct CarryFade
        {
            private SeatPhase _seenPhase;
            private float _seatChangedAt;
            private float _roseCarriedAt;

            public void Reset()
            {
                _seenPhase = SeatPhase.Empty;
                _seatChangedAt = _roseCarriedAt = float.NegativeInfinity;
            }

            public void NoteRose() => _roseCarriedAt = Time.time;

            public void AbsorbIfNeeded(GameObject body, BodyRootSmoother smoother, float gridChangedAt)
            {
                SeatPhase phase = SeatRegistry.TryGetSeatOf(body, out ISeat seat) ? seat.Phase : SeatPhase.Empty;
                if (phase != _seenPhase || (phase != SeatPhase.Empty && phase != SeatPhase.Seated))
                {
                    _seenPhase = phase;
                    _seatChangedAt = Time.time;
                }

                if (Time.time - Mathf.Max(gridChangedAt, Mathf.Max(_roseCarriedAt, _seatChangedAt)) < 1f)
                {
                    smoother.Absorb(body.transform);
                }
            }
        }
    }
}
