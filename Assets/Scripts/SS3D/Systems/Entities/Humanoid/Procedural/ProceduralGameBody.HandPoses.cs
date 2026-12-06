using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The held item's hand poses (<see cref="HeldItemHandPose"/>): while the item is aimed, thrown or pointed, the fingers and
    /// the arm turns (upper arm, forearm, wrist, on top of what the body does) of the hand that holds it (and the other hand's
    /// of a two-handed hold, or of the unarmed guard) take the pose the library has for it in that situation, by how far the
    /// body is into it. An item with none for a situation is left exactly as the carry hold and the stance leave it.
    /// </summary>
    public sealed partial class ProceduralGameBody
    {
        /// <summary>
        /// The situations this body lays, as slots: aimed, thrown above, thrown below, pointed and aimed with one hand (the carry
        /// hold's own bones, between them, are laid by <see cref="HumanoidHoldPoses"/>).
        /// </summary>
        private const int Situations = (int)HeldItemSituation.AimOneHanded + 1;

        /// <summary>The held item's hand poses by situation: the hand that holds it, then the other hand's (null where it has none).</summary>
        private readonly HeldItemHandPose[] _handPoses = new HeldItemHandPose[Situations * 2];
        private readonly HandBones[] _handBones = { new(), new() };
        private bool _hasHandPoses;

        /// <summary>One hand's bones by right-side name, and each pose's bones looked up once.</summary>
        private sealed class HandBones
        {
            internal Dictionary<string, Transform> Bones;
            internal readonly Dictionary<HoldGuide.Pose, Transform[]> Resolved = new();
            internal readonly HoldGuide.ArmTurns Turns = new();
        }

        private void AdoptHandPoses(string itemName)
        {
            _hasHandPoses = false;
            HeldItemPoseLibrary library = _settings.HeldItemPoses;
            if (library == null)
            {
                return;
            }

            for (int situation = 0; situation < Situations; situation++)
            {
                if ((HeldItemSituation)situation == HeldItemSituation.Carry)
                {
                    continue;
                }

                for (int other = 0; other < 2; other++)
                {
                    HeldItemHandPose pose = library.GetHandPoseByName(itemName, (HeldItemSituation)situation, other == 1);
                    _handPoses[(situation * 2) + other] = pose != null && pose.Bones != null && pose.Bones.Length > 0 ? pose : null;
                    _hasHandPoses |= _handPoses[(situation * 2) + other] != null;
                }
            }
        }

        private void ReleaseHandPoses()
        {
            _hasHandPoses = false;
            System.Array.Clear(_handPoses, 0, _handPoses.Length);
        }

        /// <summary>
        /// Once the arms are posed: the held item's fingers in the situation the body is in, each by how far into it the body
        /// is (aimed by the combat stance, thrown from above or below by the throw, pointed by the gesture). The hand that holds
        /// the item and the other hand are posed apart (<paramref name="hands"/>): the item hangs from the first, so the other
        /// hand reaches its grip between the two (<see cref="PlaceHeldItem"/>). True when a hand was posed.
        /// </summary>
        private bool PoseSituationHands(HandsPosed hands)
        {
            if (!_hasHandPoses || _procedural == null || _procedural.Rig == null || _gripItem == null)
            {
                return false;
            }

            float throwWeight = _procedural.ThrowWeight;
            float above = Mathf.Clamp01(_procedural.ThrowOverFraction);
            // Aimed with one hand from the hip is its own situation, with its own fingers and arm turns.
            bool posed = PoseSituation(_procedural.Combat.HipHold ? HeldItemSituation.AimOneHanded : HeldItemSituation.Aim,
                _procedural.CombatBlend * _procedural.CoverWeight, hands: hands);
            posed |= PoseSituation(HeldItemSituation.ThrowOver, throwWeight * above, hands: hands);
            posed |= PoseSituation(HeldItemSituation.ThrowUnder, throwWeight * (1f - above), hands: hands);
            // A point poses the arm itself, so the item's arm turns for it come inside the gesture, after it (PointArmTurned).
            posed |= PoseSituation(HeldItemSituation.Point, PointingWeight(), HoldGuide.SituationBones.Fingers, hands);
            return posed;
        }

        /// <summary>Which of the item's hand poses a call lays: the hand that holds the item, the other hand, or both.</summary>
        private enum HandsPosed
        {
            Both,
            Holding,
            Other,
        }

        private bool PoseSituation(HeldItemSituation situation, float weight, HoldGuide.SituationBones which = HoldGuide.SituationBones.All,
            HandsPosed hands = HandsPosed.Both)
        {
            if (weight <= 0f)
            {
                return false;
            }

            bool posed = hands != HandsPosed.Other && PoseHand(_handPoses[(int)situation * 2], _gripLeft, weight, which);

            // The other hand only has a pose of its own while it holds the item too, or guards beside it (a melee item that is not
            // held as a weapon is held in the unarmed guard, both fists up).
            // (From the hip the other hand is not part of it.)
            if (hands != HandsPosed.Holding && situation != HeldItemSituation.AimOneHanded
                && ((_gripPose != null && _gripPose.HasSecondary) || (situation == HeldItemSituation.Aim && _procedural.Combat.GuardsBothFists)))
            {
                posed |= PoseHand(_handPoses[((int)situation * 2) + 1], !_gripLeft, weight, which);
            }

            return posed;
        }

        /// <summary>Inside the point gesture, once it has turned the arm: the held item's arm turns (upper arm, forearm, wrist) for the point, on top of the gesture's line.</summary>
        private void PointArmTurned()
        {
            if (!_hasHandPoses || _procedural == null || _procedural.Rig == null || _gripItem == null)
            {
                return;
            }

            PoseSituation(HeldItemSituation.Point, PointingWeight(), HoldGuide.SituationBones.Arm);
        }

        private bool PoseHand(HeldItemHandPose handPose, bool left, float weight, HoldGuide.SituationBones which)
        {
            if (handPose == null)
            {
                return false;
            }

            // A body without fingers still turns the arm.
            if (!_procedural.Fingers)
            {
                if (which == HoldGuide.SituationBones.Fingers)
                {
                    return false;
                }

                which = HoldGuide.SituationBones.Arm;
            }

            HandBones hand = _handBones[left ? 1 : 0];
            if (hand.Bones == null)
            {
                hand.Bones = HoldGuide.ArmBones(left ? _procedural.Rig.ArmLeft.Upper : _procedural.Rig.ArmRight.Upper, left);
            }

            HoldGuide.Pose pose = handPose.AsPose();
            if (!hand.Resolved.TryGetValue(pose, out Transform[] bones))
            {
                hand.Resolved[pose] = bones = HoldGuide.Resolve(pose, hand.Bones);
            }

            HoldGuide.ApplySituation(pose, bones, left, weight, hand.Turns, which);
            return true;
        }
    }
}
