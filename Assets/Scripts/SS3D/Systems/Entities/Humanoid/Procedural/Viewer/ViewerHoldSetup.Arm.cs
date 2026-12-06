using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>What the carry hold's gizmo and numbers move: the item and its hand together, or the item in the hand.</summary>
    public enum ViewerCarryTarget
    {
        /// <summary>The item and the hand it is in: the arm turns to follow (the item's own carry arm, over the hold style's preset).</summary>
        ItemAndHand,
        /// <summary>The item slides in the hand, which stays: this item's own grip.</summary>
        Grip,
    }

    /// <summary>
    /// Moving a carried item with its hand, as moving an aimed weapon moves both hands. The carry hold poses the arm by the
    /// hold style's rotations (the preset), so the item can only follow the hand if the arm does: the gizmo moves the item and
    /// the hand bone with it, a two-bone solve finds the upper arm, forearm and wrist that reach there
    /// (<see cref="ViewerArmIk"/>), and those go into the item's own carry pose (<see cref="HeldItemSituation.Carry"/>), the
    /// right arm's (the left takes it mirrored), laid over the preset: only this item follows, and the style's other items
    /// keep the preset. The item's own grip, where the hand takes it, is the other target and stays per item too.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        private static readonly string[] ArmBoneNames = { "upper_arm_r", "forearm_r", HoldGuide.WristBone };

        private ViewerCarryTarget _carryTarget = ViewerCarryTarget.ItemAndHand;

        /// <summary>What the carry hold's gizmo and numbers move.</summary>
        public ViewerCarryTarget CarryTarget
        {
            get => _carryTarget;
            set
            {
                if (_carryTarget != value)
                {
                    _carryTarget = value;
                    _gizmo.Cancel();
                    _worldCached = false;
                }
            }
        }

        /// <summary>The Grip tab moves the item and its hand together (the carry hold, on the item-and-hand target).</summary>
        public bool MovesHand => Context == ViewerHoldContext.Carry && _carryTarget == ViewerCarryTarget.ItemAndHand;

        /// <summary>The rig has the arm's bones and, for the carry hold, the hold style has an arm pose to lay the item's over (a combat stance has the body's).</summary>
        private bool CanMoveHand(HandSlot hand, bool needsPreset = true)
        {
            if (hand.Bones == null || (needsPreset && _handPose.PoseOf(_style) == null))
            {
                return false;
            }

            foreach (string name in ArmBoneNames)
            {
                if (!hand.Bones.ContainsKey(name))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The item in the edited hand (the weapon in a combat hold) as the body holds it, for the numbers: relative to the character.</summary>
        private ItemGrip ItemOnBody()
        {
            Transform item = MovesWeaponHand ? _viewer.ItemPositioning.HeldItemRoot : ItemRootOf(EditedSlot);
            Transform body = _viewer.Procedural != null ? _viewer.Procedural.transform : null;
            if (item == null || body == null)
            {
                return new ItemGrip(Vector3.zero, Quaternion.identity);
            }

            return new ItemGrip(body.InverseTransformPoint(item.position), Quaternion.Inverse(body.rotation) * item.rotation);
        }

        /// <summary>Puts the item (as the numbers show it, relative to the character) there, its hand with it, as an undo step with its neighbours.</summary>
        private void SetItemOnBody(ItemGrip onBody)
        {
            Transform body = _viewer.Procedural != null ? _viewer.Procedural.transform : null;
            if (body == null)
            {
                return;
            }

            SetEditedWorld(body.TransformPoint(onBody.Position), body.rotation * onBody.Rotation);
        }

        /// <summary>
        /// Moves the item in the edited hand by <paramref name="move"/> and turns it by <paramref name="turn"/> about the hand's
        /// grip socket (world terms, what the gizmo gives), the hand bone with it, and turns the arm to reach: the item's own
        /// carry pose takes the new rotations.
        /// </summary>
        private void MoveItemAndHand(Vector3 move, Quaternion turn)
        {
            HandSlot hand = EditedSlot;
            if (hand.Socket == null || !CanMoveHand(hand))
            {
                return;
            }

            Transform upper = hand.Bones[ArmBoneNames[0]];
            Transform fore = hand.Bones[ArmBoneNames[1]];
            Transform wrist = hand.Bones[ArmBoneNames[2]];
            if (upper.parent == null)
            {
                return;
            }

            // The hand bone moves as the item does: turned about the socket, then moved.
            Vector3 pivot = hand.Socket.position;
            Vector3 position = pivot + (turn * (wrist.position - pivot)) + move;
            Quaternion rotation = turn * wrist.rotation;
            if (!ViewerArmIk.Solve(upper, fore, wrist, position, rotation, out Quaternion upperWorld, out Quaternion foreWorld, out Quaternion handWorld))
            {
                return;
            }

            WriteArm(hand, ArmBoneNames[0], Quaternion.Inverse(upper.parent.rotation) * upperWorld);
            WriteArm(hand, ArmBoneNames[1], Quaternion.Inverse(upperWorld) * foreWorld);
            WriteArm(hand, ArmBoneNames[2], Quaternion.Inverse(foreWorld) * handWorld);
            TouchSituation();
        }

        /// <summary>
        /// Moves the weapon that hangs from the trigger hand by <paramref name="move"/> and turns it by <paramref name="turn"/>
        /// about its middle (world terms), the hand with it: the arm is solved to put the hand there, and what that takes beyond
        /// what the stance does with the arm becomes the arm turns (upper arm, forearm, wrist) of the item's aim hand pose, which
        /// the game lays on top of the stance, so the weapon follows the hand and the hand follows the pose. A turn, not a pose:
        /// it scales with how far the body is into the aim. This is where the hand is on the body; where it is on the weapon is
        /// the trigger hand's grip (<see cref="ShiftCombat"/>).
        /// </summary>
        private void MoveWeaponWithHand(Vector3 move, Quaternion turn)
        {
            Transform item = _viewer.ItemPositioning.HeldItemRoot;
            if (item != null)
            {
                CarryHandInAim(ViewerItemPositioning.ItemCentre(item), move, turn);
            }
        }

        /// <summary>The trigger hand's arm can be turned to carry the hand somewhere in the aim (it has the bones and the stance's arm to turn over).</summary>
        private bool CanCarryHandInAim() => CanMoveHand(_hands[WeaponLeft ? 1 : 0], false);

        /// <summary>
        /// Turns the trigger arm so the hand bone moves as a rigid body does when it is turned by <paramref name="turn"/> about
        /// <paramref name="pivot"/> and then moved by <paramref name="move"/> (world terms), as arm turns of the item's aim hand
        /// pose. The weapon is not touched: it hangs from the hand, so it goes wherever the hand goes unless the caller changes the
        /// grip by the same move. False when the arm did not take it (the body is not aiming, or the arm cannot be solved).
        /// </summary>
        private bool CarryHandInAim(Vector3 pivot, Vector3 move, Quaternion turn, bool quiet = false)
        {
            HandSlot hand = _hands[WeaponLeft ? 1 : 0];
            if (hand.Bones == null || !CanMoveHand(hand, false))
            {
                return false;
            }

            float weight = SituationWeight(HeldItemSituation.Aim, hand.Left);
            if (weight < 0.05f)
            {
                if (!quiet)
                {
                    Say("The body is not aiming now: wait for the stance to settle, or turn the arm with the numbers.", ViewerStatusKind.Info);
                }

                return false;
            }

            Transform upper = hand.Bones[ArmBoneNames[0]];
            Transform fore = hand.Bones[ArmBoneNames[1]];
            Transform wrist = hand.Bones[ArmBoneNames[2]];
            if (upper.parent == null)
            {
                return false;
            }

            Vector3 position = pivot + (turn * (wrist.position - pivot)) + move;
            Quaternion rotation = turn * wrist.rotation;
            if (!ViewerArmIk.Solve(upper, fore, wrist, position, rotation, out Quaternion upperWorld, out Quaternion foreWorld, out Quaternion handWorld))
            {
                return false;
            }

            SetArmTurn(hand, ViewerHandPose.Parts[1], upper, Quaternion.Inverse(upper.parent.rotation) * upperWorld, weight);
            SetArmTurn(hand, ViewerHandPose.Parts[2], fore, Quaternion.Inverse(upperWorld) * foreWorld, weight);
            SetArmTurn(hand, ViewerHandPose.Parts[3], wrist, Quaternion.Inverse(foreWorld) * handWorld, weight);
            TouchSituation();
            return true;
        }

        /// <summary>The Grip tab's SAVE: the item's grips and its own carry arm, which are one item's edit.</summary>
        internal void SaveGripTab()
        {
            if (_edit != null)
            {
                Save(_edit);
            }
        }

        /// <summary>Something on the Grip tab is unsaved: the item's grips, or (moving it with its hand) its own carry arm, which the item's edit holds too.</summary>
        internal bool GripTabDirty => _edit != null && _edit.Dirty;

        private void WriteArm(HandSlot hand, string bone, Quaternion local)
        {
            _edit.SetHandBone(HeldItemSituation.Carry, false, bone, hand.Left ? HoldGuide.MirrorRotation(local) : local);
        }
    }
}
