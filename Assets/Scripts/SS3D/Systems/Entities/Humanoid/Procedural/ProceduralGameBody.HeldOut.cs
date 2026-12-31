using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Hunger;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What the hand does to a body with what it holds: food and drink go to someone's mouth and stay there while they are fed
    /// (<see cref="Hand.FeedingTo"/>), and an injector's needle (<see cref="IHeldTip"/>) points at the spot it goes into, on someone
    /// else or in the body's own thigh.
    /// </summary>
    public sealed partial class ProceduralGameBody
    {
        /// <summary>The share of itself the food goes into the mouth, so that it touches.</summary>
        private const float Bitten = 0.35f;

        /// <summary>How far down the thigh the needle goes in, and how thick the leg is there, metres.</summary>
        private const float DownThigh = 0.35f;
        private const float ThighRadius = 0.075f;

        private HumanoidReachIk _reach;
        private FloorHoldOut _onFloor;
        private float _standoff;
        private bool _aimsTip;
        /// <summary>Whose mouth the held food goes to; null for any other action.</summary>
        private HumanoidRigReferences _fed;
        /// <summary>A drink's rim goes to the mouth, so the hand stays this far under it, metres.</summary>
        private float _underMouth;

        /// <summary>
        /// An interaction started. Only a meal and the injection itself hold out what is in the hand: a shove with a pen in it is a shove.
        /// </summary>
        private void BeginHeldOut(int clip, Vector3 point)
        {
            if (clip == InteractionAnimation.ToMouth)
            {
                BeginFeeding(point);
            }
            else if (clip == InteractionAnimation.Jab)
            {
                _standoff = _held.TipLength();
                _aimsTip = _standoff > 0f;
            }
        }

        private void BeginFeeding(Vector3 point)
        {
            HumanoidRigReferences rig = SomeoneAt(point);
            if (rig == null)
            {
                return;
            }

            _fed = rig;
            _touchedBone = rig.Head;
            _touchedBody = rig.GetComponent<ProceduralGameBody>();
            Vector3 half = _held.HalfSize();
            // Food is bitten into from its narrower side; a drink is tilted to by its rim.
            _standoff = Mathf.Max(half.x, half.z) * (HoldsFood ? 1f - Bitten : 1f);
            _underMouth = HoldsFood ? 0f : half.y;
        }

        /// <summary>
        /// A reach starts: true when it is a needle or a meal for someone on the floor. The bend is then <see cref="HumanoidReachIk"/>'s,
        /// which <see cref="FloorHoldOut"/> guides to <paramref name="point"/>.
        /// </summary>
        private bool BeginOnFloor(int clip, Vector3 point)
        {
            _onFloor.End();
            float needle = clip == InteractionAnimation.JabOnFloor ? _held.TipLength() : 0f;
            HumanoidRigReferences fed = clip == InteractionAnimation.ToMouthOnFloor ? SomeoneAt(point) : null;
            if (needle <= 0f && fed == null)
            {
                return false;
            }

            Vector3 half = _held.HalfSize();
            _onFloor.Begin(point, fed, fed == null ? needle : HoldsFood ? Mathf.Max(half.x, half.z) * (1f - Bitten) : half.y);
            return true;
        }

        private bool HoldsFood => _hands.SelectedHand.ItemInHand.TryGetComponent(out EdibleItemExtension _);

        /// <summary>Whoever is at <paramref name="point"/>, for what the hand holds; null with nobody there or nothing in the hand.</summary>
        private HumanoidRigReferences SomeoneAt(Vector3 point)
        {
            Hand hand = _hands != null ? _hands.SelectedHand : null;
            Transform head = hand != null && !hand.IsEmpty() ? TouchedBone(InteractionAnimation.ToMouth, point) : null;
            return head != null ? head.GetComponentInParent<HumanoidRigReferences>() : null;
        }

        private void EndHeldOut()
        {
            _standoff = 0f;
            _aimsTip = false;
            _fed = null;
            _underMouth = 0f;
        }

        private void FillHeldOut(ref ProceduralCombatState state)
        {
            Hand hand = _hands != null ? _hands.SelectedHand : null;
            state.Standoff = _standoff;
            state.StepsIn = _standoff > 0f;
            bool feeding = hand != null && hand.FeedingTo != null;
            state.HoldsReach = _fed != null && feeding;
            _onFloor?.Fill(ref state, feeding);
        }

        /// <summary>The mouth of whoever is fed, <paramref name="head"/> being where their head shows.</summary>
        private Vector3 FedMouth(Vector3 head) =>
            Mouth.At(head, _fed.Chest.position, _fed.transform) + (Vector3.down * _underMouth);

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
