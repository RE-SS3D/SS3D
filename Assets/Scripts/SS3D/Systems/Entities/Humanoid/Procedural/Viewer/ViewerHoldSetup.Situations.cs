using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>Which carry hand pose the Hand pose tab edits: this item's own, or its hold style's (the preset every item held that way starts from).</summary>
    public enum ViewerPoseTarget
    {
        /// <summary>The bones this item sets over the preset: its own arm, wrist and fingers.</summary>
        Item,
        /// <summary>The hold style's pose in the guide, shared by every item that sits that way and has not set its own.</summary>
        Preset,
    }

    /// <summary>
    /// Every hold has a hand pose, edited the same way. The carry hold's is the hold style's (the hold guide: arm, wrist,
    /// fingers and grip point), which is the preset every item held that way starts from; an item sets its own arm, wrist
    /// and fingers over it, bone by bone, and keeps the preset for the rest (<see cref="HeldItemSituation.Carry"/>). Each
    /// other hold (aimed, thrown from above the head, thrown from below the waist, pointed) has fingers and arm turns (upper
    /// arm, forearm, wrist, on top of what the body does) of the item's own, which stay as the carry hold and the stance
    /// leave them until the item sets some: only the bones set are turned, by how far the body is into that hold, in the
    /// game (<see cref="ProceduralGameBody"/>) and here. A two-handed gun, or the unarmed guard round an item, has one for
    /// the other hand too, the only special case.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        private ViewerPoseTarget _poseTarget = ViewerPoseTarget.Item;

        /// <summary>Whether the carry hold's Hand pose tab edits this item's own bones or the hold style's preset.</summary>
        public ViewerPoseTarget PoseTarget
        {
            get => _poseTarget;
            set
            {
                if (_poseTarget != value)
                {
                    _poseTarget = value;
                    _gizmo.Cancel();
                    _worldCached = false;
                }
            }
        }

        /// <summary>
        /// The situation the hold shown is the grip and hand pose of in the held item poses asset: the carry hold's own bones
        /// while the item's pose is edited, null for the preset (the hold style's pose in the guide).
        /// </summary>
        internal HeldItemSituation? Situation => Context == ViewerHoldContext.Carry
            ? (_poseTarget == ViewerPoseTarget.Item ? HeldItemSituation.Carry : null)
            : Context == ViewerHoldContext.Combat && DualCustomShown ? HeldItemSituation.AimDualWield
            : ViewerHoldModes.SituationOf(Context, OneHandedHold);

        /// <summary>The gun is aimed with one hand (from the hip, or a pistol held out): the combat hold shown is its one-handed variant, with a grip and a hand pose of its own.</summary>
        internal bool OneHandedHold => _edit != null && _edit.OneHanded;

        /// <summary>The hand pose edited is the preset: the hold style's, shared by every item held that way that sets none of its own.</summary>
        internal bool PoseShared => Situation == null;

        /// <summary>The hand pose edited is this item's own carry arm, wrist and fingers over the preset (absolute, not a turn).</summary>
        internal bool EditsCarryItem => Situation == HeldItemSituation.Carry;

        /// <summary>
        /// The hand pose edited is the other hand's, not the hand that holds the item: of a two-handed combat hold, or the hand of
        /// the second gun while each hand has a pose of its own for two guns.
        /// </summary>
        internal bool EditsOtherHandPose => (Situation is HeldItemSituation.Aim or HeldItemSituation.AimDualWield) && _editLeft != WeaponLeft;

        /// <summary>The held style has a pose in the guide to edit (the preset), or there is an item to set bones on (an item's own carry pose needs the preset to lay over too).</summary>
        internal bool PoseEditable => Situation != null ? _edit != null && (!EditsCarryItem || _handPose.PoseOf(_style) != null) : _handPose.PoseOf(_style) != null;

        /// <summary>The item sets fingers of its own in the hold shown (for the hand edited): the rest are as the carry hold and the stance leave them.</summary>
        internal bool HasOwnPose => Situation is { } situation && _edit != null && _edit.HasHandPose(situation, EditsOtherHandPose);

        /// <summary>The hand pose being edited now: the held style's, or the item's fingers in the hold shown (null while it sets none).</summary>
        private HoldGuide.Pose EditedPose()
        {
            return Situation is { } situation ? _edit?.EffectiveHandPoseOf(situation, EditsOtherHandPose) : _handPose.PoseOf(_style);
        }

        /// <summary>Turns one bone of the hand pose being edited (right side local rotation).</summary>
        private void WriteBone(string bone, Quaternion rightLocal)
        {
            if (Situation is { } situation)
            {
                _edit.SetHandBone(situation, EditsOtherHandPose, bone, rightLocal);
                TouchSituation();
            }
            else
            {
                _handPose.SetBone(_style, bone, rightLocal);
            }
        }

        /// <summary>The item's hand poses changed: the poses asset is marked, and a paused body poses one frame so the fingers follow.</summary>
        private void TouchSituation()
        {
            MarkLibraryDirty();
            WakeBody();
        }

        internal static string SituationName(HeldItemSituation situation) => situation switch
        {
            HeldItemSituation.ThrowOver => "throw from above",
            HeldItemSituation.ThrowUnder => "throw from below",
            HeldItemSituation.Point => "point",
            HeldItemSituation.Carry => "carry",
            HeldItemSituation.AimOneHanded => "aim with one hand",
            HeldItemSituation.AimDualWield => "aim with two guns",
            _ => "aim",
        };

        /// <summary>What the fingers do while the item sets none in the hold shown, for the panel.</summary>
        internal string BaseText => Situation switch
        {
            HeldItemSituation.Aim => "THE STANCE'S OWN: THE FINGER BASE CAPTURED WITH THE ITEM",
            HeldItemSituation.AimOneHanded => "THE STANCE'S OWN: THE FINGER BASE OF ITS ONE-HANDED GRIP, NEVER THE TWO-HANDED AIM'S",
            HeldItemSituation.AimDualWield => "THE ONE-HANDED AIM'S POSE (MIRRORED FOR THE SECOND GUN) UNTIL YOU TURN A JOINT OF THIS HAND",
            HeldItemSituation.Point => "THE CARRY HOLD'S FINGERS, AS THEY ARE WHILE THE ARM POINTS",
            HeldItemSituation.ThrowOver => "THE BODY'S OWN FINGERS WHILE THE ARM THROWS",
            HeldItemSituation.ThrowUnder => "THE BODY'S OWN FINGERS WHILE THE ARM THROWS",
            HeldItemSituation.Carry => "THE HOLD STYLE'S PRESET: ITS ARM, WRIST AND FINGERS",
            _ => string.Empty,
        };

        /// <summary>The fingers are left as the carry hold and the stance leave them again (the item sets none in the hold shown, for the hand edited), as an undo step.</summary>
        internal void UseBase()
        {
            if (Situation is not { } situation || _edit == null || !_edit.HasHandPose(situation, EditsOtherHandPose))
            {
                return;
            }

            bool secondary = EditsOtherHandPose;
            Record("hand pose back to base", () =>
            {
                _edit.ClearHandPose(situation, secondary);
                TouchSituation();
            });
        }

        /// <summary>
        /// The item's bones in the hold shown start as the hold style's pose has them (the carry hold's), as an undo step: every
        /// finger bone is set from it (and, for the carry hold's own pose, the arm and the wrist), to tweak from there and to keep
        /// when the preset changes.
        /// </summary>
        internal void StartFromCarry()
        {
            if (Situation is not { } situation || _edit == null)
            {
                return;
            }

            HoldGuide.Pose carry = _handPose.PoseOf(_style);
            if (carry == null)
            {
                Say("The item's hold style has no hand pose in the guide to start from.", ViewerStatusKind.Info);
                return;
            }

            bool secondary = EditsOtherHandPose;
            Record("hand pose from carry", () =>
            {
                foreach (HandPart part in ViewerHandPose.Parts)
                {
                    int index = part.IsFinger || (situation == HeldItemSituation.Carry && !part.IsGrip) ? carry.IndexOf(part.Bone) : -1;
                    if (index >= 0)
                    {
                        _edit.SetHandBone(situation, secondary, part.Bone, carry.Rotations[index]);
                    }
                }

                TouchSituation();
            });
            Say(situation == HeldItemSituation.Carry
                ? "This item's own carry pose starts as its hold style's preset."
                : $"The {SituationName(situation)} fingers start as the carry hold's.", ViewerStatusKind.Info);
        }

        /// <summary>
        /// Every frame, after the arms: each shown hand's fingers in the holds the body is in (aimed by the combat stance, thrown
        /// from above or below by the throw, pointed by the gesture), as far as the body is into them, by the item's own hand
        /// poses, as the game does it.
        /// </summary>
        private void PoseSituationHands()
        {
            if (!_active || _edit == null || _viewer.ProceduralAnimator == null)
            {
                return;
            }

            bool twoHanded = OtherHandInHold;
            // In one hand the hand has the one-handed aim's pose in place of the aim's, as the game's body lays it; with two guns each
            // hand has the pose the item sets for it, when it sets them.
            bool customDual = DualCustomShown;
            HeldItemSituation aim = customDual ? HeldItemSituation.AimDualWield : OneHandedHold ? HeldItemSituation.AimOneHanded : HeldItemSituation.Aim;
            // The hand that holds the weapon first: its arm turns move the weapon that hangs from it, and the other hand reaches its
            // grip on the weapon where it is then, before the turns of its own (or it would reach for where the grip was).
            bool holdingPosed = false;
            foreach (HandSlot hand in _hands)
            {
                if (hand.Socket == null || !ShowsHand(hand.Left) || hand.Left != WeaponLeft)
                {
                    continue;
                }

                PoseSituation(hand, aim, false, SituationWeight(aim, hand.Left));
                PoseSituation(hand, HeldItemSituation.ThrowOver, false, SituationWeight(HeldItemSituation.ThrowOver, hand.Left));
                PoseSituation(hand, HeldItemSituation.ThrowUnder, false, SituationWeight(HeldItemSituation.ThrowUnder, hand.Left));

                // A point poses the arm itself, so its arm turns come inside the gesture (PointArmTurned).
                PoseSituation(hand, HeldItemSituation.Point, false, SituationWeight(HeldItemSituation.Point, hand.Left), HoldGuide.SituationBones.Fingers);
                holdingPosed = true;
            }

            // A weapon placed from the chest or the body does not move with the arm: only one that hangs from the hand has to be followed.
            if (holdingPosed && twoHanded && !Placed)
            {
                _viewer.ProceduralAnimator.ReachSecondaryGrip();
            }

            foreach (HandSlot hand in _hands)
            {
                if (hand.Socket == null || !ShowsHand(hand.Left) || hand.Left == WeaponLeft)
                {
                    continue;
                }

                // The other hand has a pose of its own only in a two-handed hold; with a second gun in it, it has the gun hand's.
                if (twoHanded)
                {
                    PoseSituation(hand, HeldItemSituation.Aim, true, SituationWeight(HeldItemSituation.Aim, hand.Left));
                }
                else if (_twinRoot != null)
                {
                    PoseSituation(hand, aim, customDual, SituationWeight(aim, hand.Left));
                }
            }
        }

        /// <summary>Inside the point gesture, once it has turned the arm: the item's arm turns (upper arm, forearm, wrist) for the point, on top of the gesture's line.</summary>
        private void PointArmTurned()
        {
            if (!_active || _edit == null)
            {
                return;
            }

            foreach (HandSlot hand in _hands)
            {
                if (hand.Socket != null && ShowsHand(hand.Left) && hand.Left == WeaponLeft)
                {
                    PoseSituation(hand, HeldItemSituation.Point, false, SituationWeight(HeldItemSituation.Point, hand.Left), HoldGuide.SituationBones.Arm);
                }
            }
        }

        /// <summary>How far the body is into a situation for a hand, 0 to 1: the weights the game's body poses the item's hand poses by.</summary>
        private float SituationWeight(HeldItemSituation situation, bool left)
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body == null)
            {
                return 0f;
            }

            switch (situation)
            {
                case HeldItemSituation.Aim:
                case HeldItemSituation.AimOneHanded:
                case HeldItemSituation.AimDualWield:
                    return Mathf.Clamp01(body.CombatBlend);
                case HeldItemSituation.ThrowOver:
                    return Mathf.Clamp01(body.ThrowWeight) * Mathf.Clamp01(body.ThrowOverFraction);
                case HeldItemSituation.ThrowUnder:
                    return Mathf.Clamp01(body.ThrowWeight) * (1f - Mathf.Clamp01(body.ThrowOverFraction));
                default:
                    return _point != null && left == (_point.Side == HandSide.Left) ? Mathf.Clamp01(_point.Weight) : 0f;
            }
        }

        private void PoseSituation(HandSlot hand, HeldItemSituation situation, bool other, float weight,
            HoldGuide.SituationBones which = HoldGuide.SituationBones.All)
        {
            if (weight <= 0f)
            {
                return;
            }

            HoldGuide.Pose pose = _edit.EffectiveHandPoseOf(situation, other);
            if (pose == null || pose.Bones.Length == 0)
            {
                return;
            }

            if (!hand.Resolved.TryGetValue(pose, out Transform[] bones) || bones.Length != pose.Bones.Length)
            {
                bones = HoldGuide.Resolve(pose, hand.Bones);
                hand.Resolved[pose] = bones;
            }

            HoldGuide.ApplySituation(pose, bones, hand.Left, weight, hand.Turns, which);
        }
    }
}
