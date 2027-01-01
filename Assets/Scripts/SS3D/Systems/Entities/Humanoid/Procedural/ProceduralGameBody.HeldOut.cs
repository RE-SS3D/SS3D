using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What the hand does to a body with what it holds: an injector's needle (<see cref="IHeldTip"/>) points at the spot it goes into,
    /// on someone else or in the body's own thigh.
    /// </summary>
    public sealed partial class ProceduralGameBody
    {
        /// <summary>How far down the thigh the needle goes in, and how thick the leg is there, metres.</summary>
        private const float DownThigh = 0.35f;
        private const float ThighRadius = 0.075f;

        private HumanoidReachIk _reach;
        private FloorHoldOut _onFloor;
        private float _standoff;
        private bool _aimsTip;

        /// <summary>An interaction started. Only the injection itself points the needle: a shove with the pen in hand is a shove.</summary>
        private void BeginHeldOut(int clip)
        {
            _standoff = clip == InteractionAnimation.Jab ? _held.TipLength() : 0f;
            _aimsTip = _standoff > 0f;
        }

        /// <summary>
        /// A reach starts: true when it is a needle for someone on the floor. The bend is then <see cref="HumanoidReachIk"/>'s, which
        /// <see cref="FloorHoldOut"/> guides to <paramref name="point"/>.
        /// </summary>
        private bool BeginOnFloor(int clip, Vector3 point)
        {
            _onFloor.End();
            float needle = clip == InteractionAnimation.JabOnFloor ? _held.TipLength() : 0f;
            if (needle <= 0f)
            {
                return false;
            }

            _onFloor.Begin(point, needle);
            return true;
        }

        private void EndHeldOut()
        {
            _standoff = 0f;
            _aimsTip = false;
        }

        private void FillHeldOut(ref ProceduralCombatState state)
        {
            state.Standoff = _standoff;
            state.StepsIn = _standoff > 0f;
            _onFloor?.Fill(ref state);
        }

        /// <summary>The needle to the spot it goes into, once the arms are posed; true when it turned the hand.</summary>
        private bool PointNeedle() => _aimsTip && _procedural != null && _held.PointTip(_actionTarget, _procedural.ActionReach);

        /// <summary>A reach posed the arm, after everything else: a needle still points where it goes in.</summary>
        private void PointReachedNeedle()
        {
            if (_procedural == null || _procedural.Rig == null)
            {
                return;
            }

            TwoBoneChain arm = _reach.ReachesWithRightHand ? _procedural.Rig.ArmRight : _procedural.Rig.ArmLeft;
            _onFloor.Posed(_held.Fist.position, arm.End.position);
            if (_reach.Spot == StorageSpot.Thigh)
            {
                JabThigh();
            }
            else if (_onFloor.Needle.HasValue)
            {
                _held.Restore();
                _held.PointTip(_onFloor.Needle.Value, _reach.PosedWeight);
            }
        }

        /// <summary>The needle goes into the leg.</summary>
        private void JabThigh()
        {
            ProceduralRig rig = _procedural.Rig;
            TwoBoneChain leg = _reach.ReachesWithRightHand ? rig.LegRight : rig.LegLeft;
            Vector3 down = leg.Lower.position - leg.Upper.position;
            Vector3 inside = leg.Upper.position + (down * DownThigh);
            Vector3 outward = Vector3.ProjectOnPlane(_held.Fist.position - inside, down).normalized;
            _held.Restore();
            _held.PointTip(inside + (outward * (ThighRadius * rig.BodyScale)), _reach.PosedWeight);
        }
    }
}
