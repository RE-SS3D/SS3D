using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Hand pose tab: the parts of the hand pose of the hold shown (the grip point, the arm, each finger joint), and the edits
    /// of them, from the numbers, the finger bend, the gizmo and the panel's buttons. The carry hold's pose is the hold style's
    /// preset (the hold guide), or this item's own bones over it; every other hold's is this item's own fingers and arm turns
    /// (on top of what the body does). Which one is the target's (<see cref="ViewerHoldTarget.Situation"/>).
    /// </summary>
    internal sealed class ViewerHoldPoseEditor
    {
        private readonly ViewerHoldSetup _setup;

        private HandPart _part = ViewerHandPose.Parts[3];

        internal ViewerHoldPoseEditor(ViewerHoldSetup setup)
        {
            _setup = setup;
        }

        private ViewerHoldEdit Edit => _setup.Edit;

        private HoldStyle Style => _setup.Style;

        /// <summary>The part of the hand pose being edited (a finger joint, when the hold edited has only fingers to turn and the part picked before was not one).</summary>
        internal HandPart SelectedPart
        {
            get
            {
                if (!PartAvailable(_part))
                {
                    foreach (HandPart part in ViewerHandPose.Parts)
                    {
                        if (PartAvailable(part))
                        {
                            _part = part;
                            break;
                        }
                    }
                }

                return _part;
            }
        }

        /// <summary>The item sets fingers of its own in the hold shown (for the hand edited): the rest are as the carry hold and the stance leave them.</summary>
        internal bool HasOwnPose
        {
            get
            {
                ViewerHoldTarget target = _setup.Target;
                return target.Situation is { } situation && Edit != null && Edit.HasHandPose(situation, target.EditsOtherHandPose);
            }
        }

        /// <summary>The hand pose shown has unsaved changes: the preset, or the item's own pose in the hold shown.</summary>
        internal bool Dirty
        {
            get
            {
                ViewerHoldTarget target = _setup.Target;
                return target.PoseShared ? _setup.Bench.HandPoses.IsDirty(Style)
                    : target.Situation is { } situation && Edit != null && Edit.HandPoseDirty(situation, target.EditsOtherHandPose);
            }
        }

        /// <summary>What the fingers do while the item sets none in the hold shown, for the panel.</summary>
        internal string BaseText => _setup.Target.Situation switch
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

        /// <summary>Picks the part of the hand pose to turn; the gizmo goes to it.</summary>
        internal void SelectPart(HandPart part)
        {
            if (part != null && PartAvailable(part))
            {
                _part = part;
                _setup.PicksChanged();
            }
        }

        /// <summary>
        /// The rig has the part's bone, and the hold edited has it to turn: the preset has the grip point, the arm and the fingers,
        /// an item's own carry pose the arm and the fingers (its grip is the item's, on the other tab), every other hold's the
        /// fingers and the arm (as turns on top of the body's), except while two guns are shown as the one-handed hold mirrored:
        /// the arm turns are those of the arms as one gun held out places them, so they are edited with one gun shown, or with two
        /// guns set to a pose for each hand (<see cref="ViewerHoldEdit.DualCustom"/>).
        /// </summary>
        internal bool PartAvailable(HandPart part)
        {
            ViewerHoldTarget target = _setup.Target;
            ViewerHoldHand right = _setup.Bench.HandOf(false);
            return (part.IsGrip || (right.Bones != null && right.Bones.ContainsKey(part.Bone)))
                && (target.PoseShared || (!part.IsGrip && (target.EditsCarryItem || part.IsFinger || (part.IsArm && !(target.DualWield && !target.Facts.DualCustom)))));
        }

        /// <summary>The part is an arm bone of a hold other than carrying: its rotation is a turn on top of what the body does (the stance's reach, the throw's keys, the gesture's line), not a pose.</summary>
        internal bool IsArmTurn(HandPart part) => part != null && part.IsArm && !_setup.Target.PoseShared && !_setup.Target.EditsCarryItem;

        /// <summary>The hand pose being edited now: the held style's, or the item's fingers in the hold shown (null while it sets none).</summary>
        internal HoldGuide.Pose EditedPose()
        {
            ViewerHoldTarget target = _setup.Target;
            return target.Situation is { } situation ? Edit?.EffectiveHandPoseOf(situation, target.EditsOtherHandPose) : _setup.Bench.HandPoses.PoseOf(Style);
        }

        /// <summary>
        /// A part's local rotation in the pose, the right side's: the pose's own; for an item's own carry pose, else the preset's it
        /// is laid over; else what the body has the bone at (the edited hand's, mirrored back for the left).
        /// </summary>
        internal bool TryGetPartRotation(HandPart part, out Quaternion rightLocal)
        {
            rightLocal = Quaternion.identity;
            if (part == null || part.IsGrip || !_setup.Target.PoseEditable)
            {
                return false;
            }

            HoldGuide.Pose pose = EditedPose();
            int index = pose?.IndexOf(part.Bone) ?? -1;
            if (index >= 0)
            {
                rightLocal = pose.Rotations[index];
                return true;
            }

            // An arm bone with no turn of its own is not turned.
            if (IsArmTurn(part))
            {
                return true;
            }

            HoldGuide.Pose preset = _setup.Target.EditsCarryItem ? _setup.Bench.HandPoses.PoseOf(Style) : null;
            int presetIndex = preset?.IndexOf(part.Bone) ?? -1;
            if (presetIndex >= 0)
            {
                rightLocal = preset.Rotations[presetIndex];
                return true;
            }

            ViewerHoldHand hand = _setup.EditedHand;
            Transform bone = hand.BoneOf(part);
            if (bone == null)
            {
                return false;
            }

            rightLocal = hand.Left ? HoldGuide.MirrorRotation(bone.localRotation) : bone.localRotation;
            return true;
        }

        /// <summary>Turns a part of the pose to <paramref name="rightLocal"/> (the right side's local rotation; the left arm takes it mirrored).</summary>
        internal void SetPartRotation(HandPart part, Quaternion rightLocal)
        {
            if (part != null && !part.IsGrip && _setup.Target.PoseEditable)
            {
                _setup.Record("part rotation", () => WriteBone(part.Bone, rightLocal), true);
            }
        }

        /// <summary>The grip point's place under the hand bone, the right side's, or false when the hold has none to move (only the carry hold's pose has one: every other hold's grip is the item's).</summary>
        internal bool TryGetGripPoint(out Vector3 position)
        {
            HoldGuide.Pose pose = _setup.Target.PoseShared ? _setup.Bench.HandPoses.PoseOf(Style) : null;
            position = pose != null ? pose.GripPosition : Vector3.zero;
            return pose != null;
        }

        /// <summary>Moves the pose's grip point to <paramref name="position"/> (local to the right hand bone).</summary>
        internal void SetGripPoint(Vector3 position)
        {
            if (_setup.Target.PoseShared && _setup.Target.PoseEditable)
            {
                _setup.Record("grip point", () => _setup.Bench.HandPoses.SetGripPosition(Style, position), true);
            }
        }

        /// <summary>One part back to the saved pose.</summary>
        internal void RevertPart(HandPart part)
        {
            ViewerHoldTarget target = _setup.Target;
            if (part == null || !target.PoseEditable)
            {
                return;
            }

            _setup.Record("reset part", () =>
            {
                if (target.Situation is { } situation)
                {
                    if (!part.IsGrip)
                    {
                        Edit.RevertHandBone(situation, target.EditsOtherHandPose, part.Bone);
                        _setup.WakeBody();
                    }
                }
                else if (part.IsGrip)
                {
                    _setup.Bench.HandPoses.RevertGrip(Style);
                }
                else
                {
                    _setup.Bench.HandPoses.RevertBone(Style, part.Bone);
                }
            });
        }

        /// <summary>
        /// Bends a finger by <paramref name="degrees"/> more (closing for a positive amount): each of its joints turns about
        /// the axis it closes about. The right side's bones are set, so the left hand takes the same bend.
        /// </summary>
        internal void CurlFinger(int finger, float degrees)
        {
            if (!_setup.Target.PoseEditable || finger < 0 || finger >= ViewerHandPose.Fingers.Length)
            {
                return;
            }

            bool nothingToBend = true;
            for (int joint = 1; joint <= HumanoidBoneNames.FingerJoints && nothingToBend; joint++)
            {
                HandPart part = FindPart(ViewerHandPose.FingerLabels[finger], joint);
                nothingToBend = part == null || !PartAvailable(part);
            }

            if (nothingToBend)
            {
                return;
            }

            _setup.Record("finger bend", () =>
            {
                for (int joint = 1; joint <= HumanoidBoneNames.FingerJoints; joint++)
                {
                    HandPart part = FindPart(ViewerHandPose.FingerLabels[finger], joint);
                    if (part == null || !PartAvailable(part) || !TryGetPartRotation(part, out Quaternion current))
                    {
                        continue;
                    }

                    // The fingers close about their bone's -X; the thumb's tip closes about +Z (read from the guide's own poses).
                    bool thumb = finger == 0;
                    if (thumb && joint == 1)
                    {
                        continue;
                    }

                    Vector3 axis = thumb && joint == 3 ? Vector3.forward : Vector3.left;
                    WriteBone(part.Bone, current * Quaternion.AngleAxis(degrees, axis));
                }
            }, true);
        }

        /// <summary>Drops every unsaved edit of the hand pose being edited: the held style's pose, or the item's fingers in the hold shown.</summary>
        internal void RevertPose()
        {
            ViewerHoldTarget target = _setup.Target;
            if (target.Situation is { } situation)
            {
                if (Edit != null)
                {
                    bool secondary = target.EditsOtherHandPose;
                    _setup.Record("revert hand pose", () =>
                    {
                        Edit.RevertHandPose(situation, secondary);
                        _setup.WakeBody();
                    });
                    _setup.Say($"Reverted the {SituationName(situation)} hand pose.", ViewerStatusKind.Info);
                }

                return;
            }

            if (target.PoseEditable)
            {
                _setup.Record("revert pose", () => _setup.Bench.HandPoses.Revert(Style));
                _setup.Say($"Reverted the {HoldAnimation.StateName(Style) ?? Style.ToString()} pose.", ViewerStatusKind.Info);
            }
        }

        /// <summary>The fingers are left as the carry hold and the stance leave them again (the item sets none in the hold shown, for the hand edited), as an undo step.</summary>
        internal void UseBase()
        {
            ViewerHoldTarget target = _setup.Target;
            if (target.Situation is not { } situation || Edit == null || !Edit.HasHandPose(situation, target.EditsOtherHandPose))
            {
                return;
            }

            bool secondary = target.EditsOtherHandPose;
            _setup.Record("hand pose back to base", () =>
            {
                Edit.ClearHandPose(situation, secondary);
                _setup.WakeBody();
            });
        }

        /// <summary>
        /// The item's bones in the hold shown start as the hold style's pose has them (the carry hold's), as an undo step: every
        /// finger bone is set from it (and, for the carry hold's own pose, the arm and the wrist), to tweak from there and to keep
        /// when the preset changes.
        /// </summary>
        internal void StartFromCarry()
        {
            ViewerHoldTarget target = _setup.Target;
            if (target.Situation is not { } situation || Edit == null)
            {
                return;
            }

            HoldGuide.Pose carry = _setup.Bench.HandPoses.PoseOf(Style);
            if (carry == null)
            {
                _setup.Say("The item's hold style has no hand pose in the guide to start from.", ViewerStatusKind.Info);
                return;
            }

            bool secondary = target.EditsOtherHandPose;
            _setup.Record("hand pose from carry", () =>
            {
                foreach (HandPart part in ViewerHandPose.Parts)
                {
                    int index = part.IsFinger || (situation == HeldItemSituation.Carry && !part.IsGrip) ? carry.IndexOf(part.Bone) : -1;
                    if (index >= 0)
                    {
                        Edit.SetHandBone(situation, secondary, part.Bone, carry.Rotations[index]);
                    }
                }

                _setup.WakeBody();
            });
            _setup.Say(situation == HeldItemSituation.Carry
                ? "This item's own carry pose starts as its hold style's preset."
                : $"The {SituationName(situation)} fingers start as the carry hold's.", ViewerStatusKind.Info);
        }

        // The gizmo's edits ---------------------------------------------------------------------------------------------------

        /// <summary>
        /// The hold socket moves by <paramref name="move"/> (world), which the preset keeps as the right hand's place: from the
        /// stored place, not the socket's (which a hold part of the way in, or an edit before the body poses again, leaves behind).
        /// </summary>
        internal void MoveGripPoint(ViewerHoldHand hand, Vector3 move)
        {
            Transform parent = hand.Socket.parent;
            HoldGuide.Pose pose = _setup.Bench.HandPoses.PoseOf(Style);
            if (parent == null || pose == null || !_setup.Target.PoseShared)
            {
                return;
            }

            Vector3 step = parent.InverseTransformVector(move);
            _setup.Bench.HandPoses.SetGripPosition(Style, pose.GripPosition + (hand.Left ? HoldGuide.MirrorPosition(step) : step));
        }

        /// <summary>
        /// The selected bone turns by <paramref name="turn"/> (world, about its joint); the pose keeps the right side's local
        /// rotation, turned from the stored one: the bone shows it blended with the body's own while a hold is part of the way in,
        /// and not at all until the body poses again. An arm bone of a hold other than carrying is a turn (<see cref="ViewerHoldArm.TurnArmBone"/>).
        /// </summary>
        internal void TurnBone(ViewerHoldHand hand, Quaternion turn)
        {
            HandPart part = SelectedPart;
            Transform bone = hand.BoneOf(part);
            if (bone == null || bone.parent == null)
            {
                return;
            }

            if (IsArmTurn(part))
            {
                _setup.Arm.TurnArmBone(hand, part, turn);
                return;
            }

            if (!TryGetPartRotation(part, out Quaternion rightLocal))
            {
                return;
            }

            Quaternion local = ViewerHoldMath.TurnInParent(bone.parent.rotation, turn, hand.Left ? HoldGuide.MirrorRotation(rightLocal) : rightLocal);
            WriteBone(part.Bone, hand.Left ? HoldGuide.MirrorRotation(local) : local);
        }

        /// <summary>Turns one bone of the hand pose being edited (right side local rotation).</summary>
        private void WriteBone(string bone, Quaternion rightLocal)
        {
            ViewerHoldTarget target = _setup.Target;
            if (target.Situation is { } situation)
            {
                Edit.SetHandBone(situation, target.EditsOtherHandPose, bone, rightLocal);
                _setup.WakeBody();
            }
            else
            {
                _setup.Bench.HandPoses.SetBone(Style, bone, rightLocal);
            }
        }

        private static HandPart FindPart(string group, int joint)
        {
            foreach (HandPart part in ViewerHandPose.Parts)
            {
                if (part.Group == group && part.Joint == joint)
                {
                    return part;
                }
            }

            return null;
        }
    }
}
