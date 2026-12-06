using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds mode's editing in the view: the gizmo on the edited hand (it moves or turns the item in the hand, or
    /// turns a bone of the hand pose), the joints to click in the hand pose, and the hand pose edits behind them.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        /// <summary>How far a click may be from a joint's dot and still take it, screen pixels.</summary>
        private const float JointPickPixels = 14f;

        private readonly ViewerGizmo _gizmo = new();
        private readonly ViewerGizmo.Frame _frame = new();
        private ViewerHoldTab _tab = ViewerHoldTab.Grip;
        private ViewerGizmo.Tool _tool = ViewerGizmo.Tool.Move;
        private bool _gizmoLocal = true;
        private HandPart _part = ViewerHandPose.Parts[3];

        /// <summary>What the panel edits: this item's grip in the hold shown, or that hold's hand pose.</summary>
        public ViewerHoldTab Tab
        {
            get => _tab;
            set
            {
                if (_tab != value)
                {
                    _tab = value;
                    _gizmo.Cancel();
                }
            }
        }

        /// <summary>The gizmo moves the item in the hand, or turns it (the hand pose always turns its bones and moves its grip point).</summary>
        internal ViewerGizmo.Tool GizmoTool
        {
            get => _tool;
            set
            {
                if (_tool != value)
                {
                    _tool = value;
                    _gizmo.Cancel();
                }
            }
        }

        /// <summary>The gizmo's axes follow what it edits (the hand, the bone); false puts them along the world's.</summary>
        internal bool GizmoLocal
        {
            get => _gizmoLocal;
            set => _gizmoLocal = value;
        }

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

        /// <summary>The hand the gizmo and the hand pose editing work on.</summary>
        private HandSlot EditedSlot => _hands[_editLeft ? 1 : 0];

        /// <summary>Picks the part of the hand pose to turn; the gizmo goes to it.</summary>
        internal void SelectPart(HandPart part)
        {
            if (part != null && PartAvailable(part))
            {
                _part = part;
                _gizmo.Cancel();
            }
        }

        /// <summary>
        /// The rig has the part's bone, and the hold edited has it to turn: the preset has the grip point, the arm and the fingers,
        /// an item's own carry pose the arm and the fingers (its grip is the item's, on the other tab), every other hold's the
        /// fingers and the arm (as turns on top of the body's), except while two guns are shown as the one-handed hold mirrored
        /// (<see cref="DualWield"/>): the arm turns are those of the arms as one gun held out places them, so they are edited with
        /// one gun shown, or with two guns set to a pose for each hand (<see cref="ViewerHoldEdit.DualCustom"/>).
        /// </summary>
        internal bool PartAvailable(HandPart part) =>
            (part.IsGrip || (_hands[0].Bones != null && _hands[0].Bones.ContainsKey(part.Bone)))
            && (PoseShared || (!part.IsGrip && (EditsCarryItem || part.IsFinger || (part.IsArm && !(DualWield && !_edit.DualCustom)))));

        /// <summary>The part is an arm bone of a hold other than carrying: its rotation is a turn on top of what the body does (the stance's reach, the throw's keys, the gesture's line), not a pose (the carry hold's arm is a pose, the preset's or the item's).</summary>
        internal bool IsArmTurn(HandPart part) => part != null && part.IsArm && !PoseShared && !EditsCarryItem;

        /// <summary>A part's local rotation in the pose, the right side's: the pose's own, else what the body has the bone at (the edited hand's, mirrored back for the left).</summary>
        internal bool TryGetPartRotation(HandPart part, out Quaternion rightLocal)
        {
            rightLocal = Quaternion.identity;
            if (part == null || part.IsGrip || !PoseEditable)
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

            HandSlot hand = EditedSlot;
            Transform bone = BoneOf(hand, part);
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
            if (part != null && !part.IsGrip && PoseEditable)
            {
                Record("part rotation", () => WriteBone(part.Bone, rightLocal), true);
            }
        }

        /// <summary>The grip point's place under the hand bone, the right side's, or false when the hold has none to move (only the carry hold's pose has one: every other hold's grip is the item's).</summary>
        internal bool TryGetGripPoint(out Vector3 position)
        {
            HoldGuide.Pose pose = PoseShared ? _handPose.PoseOf(_style) : null;
            position = pose != null ? pose.GripPosition : Vector3.zero;
            return pose != null;
        }

        /// <summary>Moves the pose's grip point to <paramref name="position"/> (local to the right hand bone).</summary>
        internal void SetGripPoint(Vector3 position)
        {
            if (PoseShared && PoseEditable)
            {
                Record("grip point", () => _handPose.SetGripPosition(_style, position), true);
            }
        }

        /// <summary>One part back to the saved pose.</summary>
        internal void RevertPart(HandPart part)
        {
            if (part == null || !PoseEditable)
            {
                return;
            }

            Record("reset part", () =>
            {
                if (Situation is { } situation)
                {
                    if (!part.IsGrip)
                    {
                        _edit.RevertHandBone(situation, EditsOtherHandPose, part.Bone);
                        TouchSituation();
                    }
                }
                else if (part.IsGrip)
                {
                    _handPose.RevertGrip(_style);
                }
                else
                {
                    _handPose.RevertBone(_style, part.Bone);
                }
            });
        }

        /// <summary>Ctrl+S: saves what the open tab edits (this item's grip and hand poses, or the hold style's preset when that is what the carry hold's Hand pose tab edits).</summary>
        internal void SaveCurrent()
        {
            if (_tab == ViewerHoldTab.Pose && PoseShared)
            {
                SavePose();
            }
            else
            {
                SaveGripTab();
            }
        }

        /// <summary>
        /// Bends a finger by <paramref name="degrees"/> more (closing for a positive amount): each of its joints turns about
        /// the axis it closes about. The right side's bones are set, so the left hand takes the same bend.
        /// </summary>
        internal void CurlFinger(int finger, float degrees)
        {
            if (!PoseEditable || finger < 0 || finger >= ViewerHandPose.Fingers.Length)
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

            Record("finger bend", () =>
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
            if (Situation is { } situation)
            {
                if (_edit != null)
                {
                    bool secondary = EditsOtherHandPose;
                    Record("revert hand pose", () =>
                    {
                        _edit.RevertHandPose(situation, secondary);
                        TouchSituation();
                    });
                    Say($"Reverted the {SituationName(situation)} hand pose.", ViewerStatusKind.Info);
                }

                return;
            }

            if (PoseEditable)
            {
                Record("revert pose", () => _handPose.Revert(_style));
                Say($"Reverted the {HoldAnimation.StateName(_style) ?? _style.ToString()} pose.", ViewerStatusKind.Info);
            }
        }

        /// <summary>Writes the edited hand poses into the hold guide file, which the game reads the next time it starts.</summary>
        public bool SavePose()
        {
            if (!_handPose.Save(out string error))
            {
                Say($"Not saved: {error}", ViewerStatusKind.Error);
                return false;
            }

            Say("Saved the preset in the hold guide. Every item held that way that sets no pose of its own has it.", ViewerStatusKind.Ok);
            return true;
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

        private static Transform BoneOf(HandSlot hand, HandPart part)
        {
            return part.IsGrip || hand.Bones == null ? null : hand.Bones.TryGetValue(part.Bone, out Transform bone) ? bone : null;
        }

        /// <summary>Where the gizmo sits and what it edits, from the tab and what is selected; false when there is nothing to edit.</summary>
        private bool TryBuildFrame(out HandSlot hand)
        {
            hand = EditedSlot;
            if (!_active || _edit == null || hand.Socket == null || !ShowsHand(hand.Left) || !CanEditHand(hand.Left))
            {
                return false;
            }

            if (_tab == ViewerHoldTab.Grip)
            {
                // The item and its hand move together: the socket is where the gizmo is, so it needs no follow.
                SetFrame(hand.Socket.position, hand.Socket.rotation, _tool, _tool == ViewerGizmo.Tool.Move && !MovesHand);
                return true;
            }

            if (!PoseEditable)
            {
                return false;
            }

            if (SelectedPart.IsGrip)
            {
                Transform parent = hand.Socket.parent != null ? hand.Socket.parent : hand.Socket;
                SetFrame(hand.Socket.position, parent.rotation, ViewerGizmo.Tool.Move, false);
                return true;
            }

            Transform bone = BoneOf(hand, SelectedPart);
            if (bone == null)
            {
                return false;
            }

            SetFrame(bone.position, bone.rotation, ViewerGizmo.Tool.Rotate, false);
            return true;
        }

        private void SetFrame(Vector3 anchor, Quaternion local, ViewerGizmo.Tool tool, bool follow)
        {
            Quaternion axes = _gizmoLocal ? local : Quaternion.identity;
            _frame.Anchor = anchor;
            _frame.Axes[0] = axes * Vector3.right;
            _frame.Axes[1] = axes * Vector3.up;
            _frame.Axes[2] = axes * Vector3.forward;
            _frame.Tool = tool;
            _frame.FollowDrag = follow;
        }

        private static ViewerGizmo.Pointer ReadPointer()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                return default;
            }

            return new ViewerGizmo.Pointer
            {
                Screen = mouse.position.ReadValue(),
                Down = mouse.leftButton.wasPressedThisFrame,
                Held = mouse.leftButton.isPressed,
                Blocked = InputInterface.IsPointerOverInterface(),
            };
        }

        /// <summary>Picks and drags the gizmo, and picks a joint of the hand pose to edit.</summary>
        private void UpdateGizmo()
        {
            ViewerGizmo.Pointer pointer = ReadPointer();
            if (pointer.Down && !_gizmo.Dragging)
            {
                // The state a drag that starts now would start from: the whole drag is one undo step.
                _gestureBefore = Capture();
            }

            RunGizmo(pointer);
            TrackGesture();
        }

        private void RunGizmo(ViewerGizmo.Pointer pointer)
        {
            Camera camera = _viewer.View.Camera;
            if (camera != null && Context == ViewerHoldContext.Combat && _tab == ViewerHoldTab.Grip)
            {
                if (!TryBuildCombatFrame())
                {
                    _gizmo.Cancel();
                    return;
                }

                if (_gizmo.Tick(camera, _frame, pointer, out Vector3 combatMove, out Quaternion combatTurn))
                {
                    ShiftCombat(combatMove, combatTurn);
                }

                return;
            }

            if (camera == null || !TryBuildFrame(out HandSlot hand))
            {
                _gizmo.Cancel();
                return;
            }

            if (_gizmo.Tick(camera, _frame, pointer, out Vector3 move, out Quaternion turn))
            {
                ApplyGizmo(hand, move, turn);
            }

            if (_tab == ViewerHoldTab.Pose && pointer.Down && !pointer.Blocked && !_gizmo.Dragging && _gizmo.Hover < 0)
            {
                PickJoint(camera, hand, pointer.Screen);
            }
        }

        private void ApplyGizmo(HandSlot hand, Vector3 move, Quaternion turn)
        {
            if (_tab == ViewerHoldTab.Grip)
            {
                ShiftWorld(move, turn);
            }
            else if (SelectedPart.IsGrip)
            {
                MoveGripPoint(hand, move);
            }
            else
            {
                TurnBone(hand, turn);
            }
        }

        /// <summary>The hold socket moves by <paramref name="move"/> (world), which the pose keeps as the right hand's place.</summary>
        private void MoveGripPoint(HandSlot hand, Vector3 move)
        {
            Transform parent = hand.Socket.parent;
            if (parent == null)
            {
                return;
            }

            if (!PoseShared)
            {
                return;
            }

            Vector3 local = hand.Socket.localPosition + parent.InverseTransformVector(move);
            _handPose.SetGripPosition(_style, hand.Left ? HoldGuide.MirrorPosition(local) : local);
        }

        /// <summary>The bone turns by <paramref name="turn"/> (world, about its joint); the pose keeps the right side's local turn.</summary>
        private void TurnBone(HandSlot hand, Quaternion turn)
        {
            Transform bone = BoneOf(hand, SelectedPart);
            if (bone == null || bone.parent == null)
            {
                return;
            }

            Quaternion local = Quaternion.Inverse(bone.parent.rotation) * turn * bone.rotation;
            if (IsArmTurn(SelectedPart))
            {
                TurnArmBone(hand, bone, local);
                return;
            }

            WriteBone(SelectedPart.Bone, hand.Left ? HoldGuide.MirrorRotation(local) : local);
        }

        /// <summary>
        /// The selected arm bone's own turn becomes the one that puts the bone at <paramref name="newLocal"/> (its local
        /// rotation, the left arm's own): the bone is now at the body's pose turned by what is set, so the body's pose is that
        /// undone, and the new turn is what takes it from there (scaled up by how far the body is into the hold, which is how
        /// it is applied).
        /// </summary>
        private void TurnArmBone(HandSlot hand, Transform bone, Quaternion newLocal)
        {
            float weight = SituationWeight(Situation.Value, hand.Left);
            if (weight < 0.05f)
            {
                Say($"The body is not in this hold now: wait for it, or turn the {SelectedPart.Label.ToLowerInvariant()} with the numbers.", ViewerStatusKind.Info);
                return;
            }

            SetArmTurn(hand, SelectedPart, bone, newLocal, weight);
            TouchSituation();
        }

        /// <summary>Writes the turn that puts an arm bone at <paramref name="newLocal"/> (see <see cref="TurnArmBone"/>), without waking the body: the caller does once.</summary>
        private void SetArmTurn(HandSlot hand, HandPart part, Transform bone, Quaternion newLocal, float weight)
        {
            bool mirror = hand.Left;
            Quaternion current = mirror ? HoldGuide.MirrorRotation(bone.localRotation) : bone.localRotation;
            Quaternion wanted = mirror ? HoldGuide.MirrorRotation(newLocal) : newLocal;
            TryGetPartRotation(part, out Quaternion turnNow);
            Quaternion applied = Quaternion.Slerp(Quaternion.identity, turnNow, weight);
            Quaternion body = current * Quaternion.Inverse(applied);
            Quaternion appliedWanted = Quaternion.Inverse(body) * wanted;
            _edit.SetHandBone(Situation.Value, EditsOtherHandPose, part.Bone, weight >= 0.999f ? appliedWanted : Quaternion.SlerpUnclamped(Quaternion.identity, appliedWanted, 1f / weight));
        }

        private void PickJoint(Camera camera, HandSlot hand, Vector2 screen)
        {
            HandPart best = null;
            float bestDistance = JointPickPixels;
            foreach (HandPart part in ViewerHandPose.Parts)
            {
                if (!PartAvailable(part) || !JointPosition(hand, part, out Vector3 world))
                {
                    continue;
                }

                float distance = Vector2.Distance(screen, ViewerGizmo.ToScreen(camera, world));
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = part;
                }
            }

            if (best != null)
            {
                SelectPart(best);
            }
        }

        private bool JointPosition(HandSlot hand, HandPart part, out Vector3 world)
        {
            world = default;
            if (part.IsGrip)
            {
                world = hand.Socket.position;
                return true;
            }

            Transform bone = BoneOf(hand, part);
            if (bone == null)
            {
                return false;
            }

            world = bone.position;
            return true;
        }

        /// <summary>The colour of a group of parts in the view and in the panel: the grip point, the arm, and each finger.</summary>
        internal static Color GroupColor(string group) => group switch
        {
            "Grip" => new Color(1f, 0.74f, 0.25f),
            "Arm" => new Color(0.92f, 0.92f, 0.9f),
            "Thumb" => new Color(0.87f, 0.61f, 0.38f),
            "Index" => new Color(0.44f, 0.63f, 1f),
            "Middle" => new Color(0.41f, 0.88f, 0.53f),
            "Ring" => new Color(1f, 0.41f, 0.53f),
            "Pinky" => new Color(0.75f, 0.49f, 1f),
            _ => Color.white,
        };

        /// <summary>The item's outline and the hand axes at each shown hand, the gizmo, and the joints of the hand pose.</summary>
        internal void DrawGizmos()
        {
            if (!_active || _edit == null)
            {
                return;
            }

            Camera camera = _viewer.View.Camera;
            if (Context == ViewerHoldContext.Combat && _tab == ViewerHoldTab.Grip)
            {
                DrawCombatGizmos(camera);
                return;
            }

            foreach (HandSlot hand in _hands)
            {
                // A combat stance holds the item by its own copy (the pivot copy is hidden): a throw out of one outlines that.
                Transform itemRoot = Carrying ? hand.ItemRoot : hand.Left == WeaponLeft ? _viewer.ItemPositioning.HeldItemRoot : null;
                if (hand.Socket == null || itemRoot == null || !ShowsHand(hand.Left))
                {
                    continue;
                }

                bool edited = hand.Left == _editLeft;
                ViewerItemPositioning.DrawItemOutline(itemRoot, edited ? new Color(1f, 1f, 1f, 0.8f) : new Color(1f, 1f, 1f, 0.3f));
                if (camera == null)
                {
                    continue;
                }

                // The grip point: where the hand takes the item, kept in view while the gizmo follows a drag.
                Color color = hand.Left ? LeftColor : RightColor;
                float size = ProceduralDebugLines.WorldPerPixel(camera, hand.Socket.position) * (edited ? 5f : 3.5f);
                Vector3 right = camera.transform.right * size;
                Vector3 up = camera.transform.up * size;
                Vector3 centre = hand.Socket.position;
                ProceduralDebugLines.Quad(centre - up, centre + right, centre + up, centre - right, edited ? color : new Color(color.r, color.g, color.b, 0.6f));
            }

            if (camera == null || !TryBuildFrame(out HandSlot editedHand))
            {
                return;
            }

            if (_tab == ViewerHoldTab.Pose)
            {
                DrawJoints(camera, editedHand);
            }

            _gizmo.Draw(camera, _frame);
        }

        /// <summary>
        /// A line from each joint to the one its bone leads to, so the hand reads as a skeleton: the selected bone's segment is
        /// thick and white, the segments that turn with it (everything beyond its joint) are thick in their finger's colour, and
        /// the rest are thin and dim.
        /// </summary>
        private void DrawBoneLinks(Camera camera, HandSlot hand)
        {
            HandPart selected = SelectedPart;
            foreach (HandPart part in ViewerHandPose.Parts)
            {
                HandPart parent = ViewerHandPose.ParentOf(part);
                if (parent == null || !JointPosition(hand, parent, out Vector3 from) || !JointPosition(hand, part, out Vector3 to))
                {
                    continue;
                }

                Color color = GroupColor(part.Group);
                if (parent == selected)
                {
                    ProceduralDebugLines.Thick(camera, from, to, 6f, Color.white);
                    ProceduralDebugLines.Thick(camera, from, to, 3f, color);
                }
                else if (TurnsWith(parent, selected))
                {
                    ProceduralDebugLines.Thick(camera, from, to, 3f, color);
                }
                else
                {
                    ProceduralDebugLines.Thick(camera, from, to, 1.5f, new Color(color.r, color.g, color.b, PartAvailable(part) ? 0.6f : 0.3f));
                }
            }
        }

        /// <summary>The joint is the selected one or hangs from it (turning the selected bone turns it too).</summary>
        private static bool TurnsWith(HandPart joint, HandPart selected)
        {
            for (HandPart at = joint; at != null; at = ViewerHandPose.ParentOf(at))
            {
                if (at == selected)
                {
                    return true;
                }
            }

            return false;
        }

        private void DrawJoints(Camera camera, HandSlot hand)
        {
            DrawBoneLinks(camera, hand);
            foreach (HandPart part in ViewerHandPose.Parts)
            {
                if (!PartAvailable(part) || !JointPosition(hand, part, out Vector3 world))
                {
                    continue;
                }

                bool selected = part == SelectedPart;
                Color color = GroupColor(part.Group);
                float wpp = ProceduralDebugLines.WorldPerPixel(camera, world);
                float size = (selected ? 7.5f : 4.5f) * wpp;
                Vector3 right = camera.transform.right * size;
                Vector3 up = camera.transform.up * size;
                if (selected)
                {
                    float outer = size + (2f * wpp);
                    ProceduralDebugLines.Quad(world - (camera.transform.up * outer), world + (camera.transform.right * outer), world + (camera.transform.up * outer), world - (camera.transform.right * outer), Color.white);
                }

                ProceduralDebugLines.Quad(world - up, world + right, world + up, world - right, color);
            }
        }
    }
}
