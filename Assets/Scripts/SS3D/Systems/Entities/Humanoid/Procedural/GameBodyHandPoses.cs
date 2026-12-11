using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The held item's hand poses (<see cref="HeldItemHandPose"/>): while the item is aimed, thrown or pointed, the fingers and
    /// the arm turns (upper arm, forearm, wrist, on top of what the body does) of the hand that holds it (and the other hand's
    /// of a two-handed hold, or of the unarmed guard) take the pose the library has for it in that situation, by how far the
    /// body is into it. An item with none for a situation is left exactly as the carry hold and the stance leave it.
    /// </summary>
    internal sealed class GameBodyHandPoses
    {
        /// <summary>
        /// The situations this body lays, as slots: aimed, thrown above, thrown below, pointed, aimed with one hand and two guns
        /// aimed at once (the carry hold's own bones, between them, are laid by <see cref="HumanoidHoldPoses"/>).
        /// </summary>
        private const int Situations = (int)HeldItemSituation.AimDualWield + 1;

        /// <summary>The held item's hand poses by situation: the hand that holds it, then the other hand's (null where it has none).</summary>
        private readonly HeldItemHandPose[] _poses = new HeldItemHandPose[Situations * 2];
        private readonly HandBones[] _bones = { new(), new() };
        private readonly GameObject _body;
        private readonly ProceduralHumanoidAnimator _procedural;
        private readonly ProceduralAnimationSettings _settings;
        private HumanoidPointGesture _pointGesture;
        private GameObject _item;
        private bool _left;
        /// <summary>The held item's aim grip (null with none): whether the other hand holds it too.</summary>
        private HeldItemPose _grip;
        private bool _hasPoses;
        /// <summary>The held item gives each hand its own pose while two guns are aimed (<see cref="HeldItemDualWield.Custom"/>), not the one-handed aim's mirrored.</summary>
        private bool _dualCustom;

        /// <summary>One hand's bones by right-side name, and each pose's bones looked up once.</summary>
        private sealed class HandBones
        {
            internal Dictionary<string, Transform> Bones;
            internal readonly Dictionary<HoldGuide.Pose, Transform[]> Resolved = new();
            internal readonly HoldGuide.ArmTurns Turns = new();
        }

        internal GameBodyHandPoses(GameObject body, ProceduralHumanoidAnimator procedural, ProceduralAnimationSettings settings)
        {
            _body = body;
            _procedural = procedural;
            _settings = settings;
        }

        /// <summary>Which of the item's hand poses a call lays: the hand that holds the item, the other hand, or both.</summary>
        internal enum HandsPosed
        {
            Both,
            Holding,
            Other,
        }

        /// <summary>Where the hands sit while two guns are aimed, over the body's own dual wield settings (<see cref="HeldItemDualWield.Offset"/>).</summary>
        internal Vector3 DualOffset { get; private set; }

        /// <summary>Takes the poses the library has for <paramref name="item"/>, held in the <paramref name="left"/> or right hand by <paramref name="grip"/>.</summary>
        internal void Adopt(GameObject item, bool left, HeldItemPose grip)
        {
            _item = item;
            _left = left;
            _grip = grip;
            _hasPoses = false;
            _dualCustom = false;
            DualOffset = Vector3.zero;
            HeldItemPoseLibrary library = _settings.HeldItemPoses;
            if (library == null)
            {
                return;
            }

            if (library.TryGetDualWieldByName(item.name, out HeldItemDualWield dual))
            {
                _dualCustom = dual.Custom;
                DualOffset = dual.Offset;
            }

            for (int situation = 0; situation < Situations; situation++)
            {
                if ((HeldItemSituation)situation == HeldItemSituation.Carry)
                {
                    continue;
                }

                for (int other = 0; other < 2; other++)
                {
                    HeldItemHandPose pose = library.GetHandPoseByName(item.name, (HeldItemSituation)situation, other == 1);
                    _poses[(situation * 2) + other] = pose != null && pose.Bones != null && pose.Bones.Length > 0 ? pose : null;
                    _hasPoses |= _poses[(situation * 2) + other] != null;
                }
            }
        }

        /// <summary>The item left the hand: no poses.</summary>
        internal void Release()
        {
            _item = null;
            _grip = null;
            _hasPoses = false;
            _dualCustom = false;
            DualOffset = Vector3.zero;
            System.Array.Clear(_poses, 0, _poses.Length);
        }

        /// <summary>
        /// Once the arms are posed: the held item's fingers in the situation the body is in, each by how far into it the body
        /// is (aimed by the combat stance, thrown from above or below by the throw, pointed by the gesture). The hand that holds
        /// the item and the other hand are posed apart (<paramref name="hands"/>): the item hangs from the first, so the other
        /// hand reaches its grip between the two (<c>ProceduralGameBody.PlaceHeldItem</c>). True when a hand was posed.
        /// </summary>
        internal bool Pose(HandsPosed hands)
        {
            if (!_hasPoses || _procedural == null || _procedural.Rig == null || _item == null)
            {
                return false;
            }

            float throwWeight = _procedural.ThrowWeight;
            float above = Mathf.Clamp01(_procedural.ThrowOverFraction);
            // Aimed with one hand (from the hip, or a pistol held out, the other hand busy) is its own situation, with its own fingers
            // and arm turns; so is two guns when the item sets each hand's pose (else the one-handed's twice); lowered, the one aimed in.
            HeldItemSituation aim = !_procedural.GunHold.GunInOneHand ? HeldItemSituation.Aim
                : _dualCustom && _procedural.GunHold.DualWield ? HeldItemSituation.AimDualWield : HeldItemSituation.AimOneHanded;
            bool posed = PoseSituation(aim, _procedural.CombatBlend * _procedural.CoverWeight, hands: hands);
            posed |= PoseSituation(HeldItemSituation.ThrowOver, throwWeight * above, hands: hands);
            posed |= PoseSituation(HeldItemSituation.ThrowUnder, throwWeight * (1f - above), hands: hands);
            // A point poses the arm itself, so the item's arm turns for it come inside the gesture, after it (PointArmTurned).
            posed |= PoseSituation(HeldItemSituation.Point, PointingWeight(), HoldGuide.SituationBones.Fingers, hands);
            return posed;
        }

        private bool PoseSituation(HeldItemSituation situation, float weight, HoldGuide.SituationBones which = HoldGuide.SituationBones.All,
            HandsPosed hands = HandsPosed.Both)
        {
            if (weight <= 0f)
            {
                return false;
            }

            // A custom dual wield pose that is not set for a hand is the one-handed aim's.
            HeldItemHandPose oneHanded = _poses[(int)HeldItemSituation.AimOneHanded * 2];
            HeldItemHandPose holding = _poses[(int)situation * 2];
            if (situation == HeldItemSituation.AimDualWield)
            {
                holding ??= oneHanded;
            }

            bool posed = hands != HandsPosed.Other && PoseHand(holding, _left, weight, which);

            // A second gun in the other hand is held as the first, mirrored: the same fingers and arm turns, laid with the first's, so
            // the second gun hangs from that arm after it has turned (see ProceduralGameBody.PlaceHeldItem); or by the pose the item sets for that hand.
            bool oneHandAim = situation == HeldItemSituation.AimOneHanded || situation == HeldItemSituation.AimDualWield;
            if (hands != HandsPosed.Other && oneHandAim && _procedural.GunHold.DualWield)
            {
                HeldItemHandPose twin = situation == HeldItemSituation.AimDualWield ? _poses[((int)situation * 2) + 1] ?? oneHanded : holding;
                posed |= PoseHand(twin, !_left, weight, which);
            }

            // The other hand only has a pose of its own while it holds the item too, or guards beside it (a melee item that is not
            // held as a weapon is held in the unarmed guard, both fists up).
            // (From the hip the other hand is not part of it.)
            if (hands != HandsPosed.Holding && !oneHandAim
                && ((_grip != null && _grip.HasSecondary) || (situation == HeldItemSituation.Aim && _procedural.Combat.GuardsBothFists)))
            {
                posed |= PoseHand(_poses[((int)situation * 2) + 1], !_left, weight, which);
            }

            return posed;
        }

        /// <summary>How far the arm of the hand that holds the item is into a point, 0 to 1.</summary>
        internal float PointingWeight()
        {
            if (_pointGesture == null)
            {
                _pointGesture = _body.GetComponent<HumanoidPointGesture>();
                if (_pointGesture != null)
                {
                    _pointGesture.ArmTurned += PointArmTurned;
                }
            }

            if (_pointGesture == null || (_pointGesture.Side == HandSide.Left) != _left)
            {
                return 0f;
            }

            return Mathf.Clamp01(_pointGesture.Weight);
        }

        /// <summary>The body goes: lets go of the point gesture.</summary>
        internal void Unsubscribe()
        {
            if (_pointGesture != null)
            {
                _pointGesture.ArmTurned -= PointArmTurned;
            }
        }

        /// <summary>Inside the point gesture, once it has turned the arm: the held item's arm turns (upper arm, forearm, wrist) for the point, on top of the gesture's line.</summary>
        private void PointArmTurned()
        {
            if (!_hasPoses || _procedural == null || _procedural.Rig == null || _item == null)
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

            HandBones hand = _bones[left ? 1 : 0];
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
