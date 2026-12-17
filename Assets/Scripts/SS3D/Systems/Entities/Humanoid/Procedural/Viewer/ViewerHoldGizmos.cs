using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds mode's gizmo in the view: where it sits for what is edited (the edited hand's grip, a bone of the hand pose,
    /// the weapon, a hand's grip marker on it, or the two guns' hands), the drag that moves or turns it, the joints to click in
    /// the hand pose, and the lines drawn round them. A drag is one undo step, from the button going down to it coming up.
    /// </summary>
    internal sealed class ViewerHoldGizmos
    {
        /// <summary>How far a click may be from a joint's dot and still take it, screen pixels.</summary>
        private const float JointPickPixels = 14f;

        private static readonly Color RightColor = new(1f, 0.74f, 0.25f);
        private static readonly Color LeftColor = new(0.34f, 0.7f, 1f);

        private readonly ViewerHoldSetup _setup;
        private readonly ProceduralAnimationViewer _viewer;
        private readonly ViewerGizmo _gizmo = new();
        private readonly ViewerGizmo.Frame _frame = new();

        private ViewerGizmo.Tool _tool = ViewerGizmo.Tool.Move;
        private bool _local = true;
        private bool _shown = true;
        private ViewerHoldSnapshot _gestureBefore;
        private bool _gestureOpen;

        internal ViewerHoldGizmos(ViewerHoldSetup setup)
        {
            _setup = setup;
            _viewer = setup.Viewer;
        }

        /// <summary>A handle of the gizmo is being dragged.</summary>
        internal bool Dragging => _gizmo.Dragging;

        /// <summary>The gizmo moves the item in the hand, or turns it (the hand pose always turns its bones and moves its grip point).</summary>
        internal ViewerGizmo.Tool Tool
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
        internal bool Local
        {
            get => _local;
            set => _local = value;
        }

        /// <summary>
        /// The gizmo, the item's outline, the grip marks and the joints are drawn (GIZMOS or Q hides them, to look at the model).
        /// Hidden, nothing can be picked or dragged, so a click on the model edits nothing unseen.
        /// </summary>
        internal bool Shown
        {
            get => _shown;
            set
            {
                _shown = value;
                if (!value)
                {
                    _gizmo.Cancel();
                }
            }
        }

        /// <summary>Ends a drag without its last step (the thing it edits changed).</summary>
        internal void Cancel() => _gizmo.Cancel();

        /// <summary>Where the gizmo sits for what is edited now, or false when there is nothing to edit.</summary>
        internal bool TryPlace(out Vector3 anchor)
        {
            ViewerHoldTarget target = _setup.Target;
            bool built = target.Context == ViewerHoldContext.Combat && target.Tab == ViewerHoldTab.Grip ? TryBuildCombatFrame() : TryBuildFrame(out _);
            anchor = _frame.Anchor;
            return built;
        }

        /// <summary>Every frame: picks and drags the gizmo, and picks a joint of the hand pose to edit.</summary>
        internal void Update()
        {
            ViewerGizmo.Pointer pointer = ReadPointer();
            if (_shown)
            {
                if (pointer.Down && !_gizmo.Dragging)
                {
                    // The state a drag that starts now would start from: the whole drag is one undo step.
                    _gestureBefore = _setup.Capture();
                }

                Run(pointer);
            }

            // A drag is one undo step, from the state when the button went down to the state when it came up; a click that
            // moved nothing is none.
            if (_gizmo.Moving)
            {
                _gestureOpen = true;
            }
            else if (_gestureOpen)
            {
                _gestureOpen = false;
                _setup.PushDrag(_gestureBefore);
            }
        }

        internal static ViewerGizmo.Pointer ReadPointer()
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
                Cancel = mouse.rightButton.wasPressedThisFrame,
            };
        }

        private void Run(ViewerGizmo.Pointer pointer)
        {
            ViewerHoldTarget target = _setup.Target;
            Camera camera = _viewer.View.Camera;
            if (camera != null && target.Context == ViewerHoldContext.Combat && target.Tab == ViewerHoldTab.Grip)
            {
                if (!TryBuildCombatFrame())
                {
                    _gizmo.Cancel();
                    return;
                }

                if (_gizmo.Tick(camera, _frame, pointer, out Vector3 combatMove, out Quaternion combatTurn))
                {
                    _setup.Grips.ShiftCombat(combatMove, combatTurn);
                }

                return;
            }

            if (camera == null || !TryBuildFrame(out ViewerHoldHand hand))
            {
                _gizmo.Cancel();
                return;
            }

            if (_gizmo.Tick(camera, _frame, pointer, out Vector3 move, out Quaternion turn))
            {
                if (target.Tab == ViewerHoldTab.Grip)
                {
                    _setup.Grips.ShiftWorld(move, turn);
                }
                else if (_setup.Poses.SelectedPart.IsGrip)
                {
                    _setup.Poses.MoveGripPoint(hand, move);
                }
                else
                {
                    _setup.Poses.TurnBone(hand, turn);
                }
            }

            if (target.Tab == ViewerHoldTab.Pose && pointer.Down && !pointer.Blocked && !_gizmo.Dragging && _gizmo.Hover < 0)
            {
                PickJoint(camera, hand, pointer.Screen);
            }
        }

        // Where the gizmo sits ------------------------------------------------------------------------------------------------

        /// <summary>Where the gizmo sits and what it edits, from the tab and what is selected; false when there is nothing to edit.</summary>
        private bool TryBuildFrame(out ViewerHoldHand hand)
        {
            ViewerHoldTarget target = _setup.Target;
            hand = _setup.EditedHand;
            if (!target.HasItem || hand.Socket == null || !target.ShowsHand(hand.Left) || !target.CanEditHand(hand.Left))
            {
                return false;
            }

            if (target.Tab == ViewerHoldTab.Grip)
            {
                // The hand moves on the item: the gizmo is on the wrist, as it is on an aimed gun's trigger hand.
                if (target.MovesHandOnItem)
                {
                    Transform wrist = hand.BoneOf(ViewerHandPose.Parts[3]);
                    if (wrist == null)
                    {
                        return false;
                    }

                    SetFrame(wrist.position, wrist.rotation, _tool, false);
                    return true;
                }

                // The item and its hand move together: the socket is where the gizmo is, so it needs no follow.
                SetFrame(hand.Socket.position, hand.Socket.rotation, _tool, _tool == ViewerGizmo.Tool.Move && !target.MovesHand);
                return true;
            }

            if (!target.PoseEditable)
            {
                return false;
            }

            HandPart part = _setup.Poses.SelectedPart;
            if (part.IsGrip)
            {
                Transform parent = hand.Socket.parent != null ? hand.Socket.parent : hand.Socket;
                SetFrame(hand.Socket.position, parent.rotation, ViewerGizmo.Tool.Move, false);
                return true;
            }

            Transform bone = hand.BoneOf(part);
            if (bone == null)
            {
                return false;
            }

            SetFrame(bone.position, bone.rotation, ViewerGizmo.Tool.Rotate, false);
            return true;
        }

        /// <summary>
        /// Where the gizmo sits in a combat hold: on the weapon (the middle of it) when its place is edited, on a hand's grip
        /// marker on the weapon, on the hand that holds a weapon that hangs from it (the hand moves on the weapon), or on the gun
        /// hand while two guns are shown (it moves the hands apart, as the grips cannot be edited then).
        /// </summary>
        private bool TryBuildCombatFrame()
        {
            ViewerHoldTarget target = _setup.Target;
            if (target.EditsSpread)
            {
                Transform gunHand = _setup.Grips.SpreadHand();
                if (gunHand == null)
                {
                    return false;
                }

                // The hand follows the grip a frame behind the edit, so the arrows go with the drag until it has caught up.
                SetFrame(gunHand.position, Quaternion.LookRotation(_setup.Grips.SpreadAim()), ViewerGizmo.Tool.Move, true);
                return true;
            }

            // The hand pose tab edits the fingers: they have numbers and a slider, no gizmo.
            if (target.Tab == ViewerHoldTab.Pose || !target.Editing)
            {
                return false;
            }

            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            switch (target.CombatTarget)
            {
                case ViewerCombatTarget.Weapon:
                    Transform item = positioning.HeldItemRoot;
                    if (item == null)
                    {
                        return false;
                    }

                    // The weapon's middle moves with it, so the gizmo goes with the drag (as it does for the item in the hand), unless the
                    // body carries it: a weapon that moves with its hand is where the arm puts it, one frame after the edit.
                    SetFrame(ViewerItemPositioning.ItemCentre(item), item.rotation, _tool, _tool == ViewerGizmo.Tool.Move && !target.MovesWeaponHand);
                    return true;
                case ViewerCombatTarget.OtherHand:
                    return SetFrameOnMarker(positioning.SecondaryGrip);
                default:
                    if (target.Placed)
                    {
                        return SetFrameOnMarker(positioning.PrimaryGrip);
                    }

                    Transform hand = positioning.PrimaryHand;
                    if (hand == null)
                    {
                        return false;
                    }

                    // The arm follows the grip a frame behind the edit, so the arrows go with the drag until the arm has caught up.
                    SetFrame(hand.position, hand.rotation, _tool, _tool == ViewerGizmo.Tool.Move);
                    return true;
            }
        }

        private bool SetFrameOnMarker(Transform marker)
        {
            if (marker == null)
            {
                return false;
            }

            SetFrame(marker.position, marker.rotation, _tool, false);
            return true;
        }

        private void SetFrame(Vector3 anchor, Quaternion local, ViewerGizmo.Tool tool, bool follow)
        {
            Quaternion axes = _local ? local : Quaternion.identity;
            _frame.Anchor = anchor;
            _frame.Axes[0] = axes * Vector3.right;
            _frame.Axes[1] = axes * Vector3.up;
            _frame.Axes[2] = axes * Vector3.forward;
            _frame.Tool = tool;
            _frame.FollowDrag = follow;
        }

        // The joints of the hand pose ---------------------------------------------------------------------------------------

        private void PickJoint(Camera camera, ViewerHoldHand hand, Vector2 screen)
        {
            HandPart best = null;
            float bestDistance = JointPickPixels;
            foreach (HandPart part in ViewerHandPose.Parts)
            {
                if (!_setup.Poses.PartAvailable(part) || !JointPosition(hand, part, out Vector3 world))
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
                _setup.Poses.SelectPart(best);
            }
        }

        private static bool JointPosition(ViewerHoldHand hand, HandPart part, out Vector3 world)
        {
            world = default;
            if (part.IsGrip)
            {
                world = hand.Socket.position;
                return true;
            }

            Transform bone = hand.BoneOf(part);
            if (bone == null)
            {
                return false;
            }

            world = bone.position;
            return true;
        }

        // Drawing -----------------------------------------------------------------------------------------------------------

        /// <summary>The item's outline and the grip point at each shown hand, the gizmo, and the joints of the hand pose.</summary>
        internal void Draw()
        {
            ViewerHoldTarget target = _setup.Target;
            Camera camera = _viewer.View.Camera;
            if (target.Context == ViewerHoldContext.Combat && target.Tab == ViewerHoldTab.Grip)
            {
                DrawCombat(camera);
                return;
            }

            foreach (ViewerHoldHand hand in _setup.HandSlots)
            {
                // A combat stance holds the item by its own copy (the pivot copy is hidden): a throw out of one outlines that.
                Transform itemRoot = _setup.ItemRootOf(hand);
                if (hand.Socket == null || itemRoot == null || !target.ShowsHand(hand.Left))
                {
                    continue;
                }

                bool edited = hand.Left == target.EditLeft;
                ViewerItemPositioning.DrawItemOutline(itemRoot, edited ? new Color(1f, 1f, 1f, 0.8f) : new Color(1f, 1f, 1f, 0.3f));
                if (camera != null)
                {
                    // The grip point: where the hand takes the item, kept in view while the gizmo follows a drag.
                    DrawGripMark(camera, hand.Socket.position, hand.Left ? LeftColor : RightColor, edited);
                }
            }

            if (camera == null || !TryBuildFrame(out ViewerHoldHand editedHand))
            {
                return;
            }

            if (target.Tab == ViewerHoldTab.Pose)
            {
                DrawJoints(camera, editedHand);
            }

            _gizmo.Draw(camera, _frame);
        }

        /// <summary>The item's outline and the two hands' grips on it, and the gizmo, for a combat stance.</summary>
        private void DrawCombat(Camera camera)
        {
            ViewerHoldTarget target = _setup.Target;
            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            if (positioning.HeldItemRoot == null)
            {
                return;
            }

            ViewerCombatTarget edited = target.CombatTarget;
            ViewerItemPositioning.DrawItemOutline(positioning.HeldItemRoot, new Color(1f, 1f, 1f, edited == ViewerCombatTarget.Weapon ? 0.9f : 0.5f));
            if (camera == null)
            {
                return;
            }

            // A weapon placed from the body has the grips on it as markers; the hands reach them (an orange line where one falls short).
            bool weaponLeft = target.WeaponLeft;
            bool placed = target.Placed;
            Transform primary = placed ? positioning.PrimaryGrip : positioning.PrimaryHand;
            DrawGripMark(camera, primary != null ? primary.position : positioning.HeldItemRoot.position,
                weaponLeft ? LeftColor : RightColor, edited == ViewerCombatTarget.TriggerHand);
            if (target.EditsSpread && _viewer.ProceduralAnimator != null && _viewer.ProceduralAnimator.Rig != null)
            {
                // The hand the spread gizmo mirrors onto: marked as the gun hand is.
                ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
                DrawGripMark(camera, (weaponLeft ? rig.ArmRight : rig.ArmLeft).End.position, weaponLeft ? RightColor : LeftColor, false);
            }

            bool hasSecondary = target.Facts.CombatHasSecondary && positioning.SecondaryGrip != null;
            if (hasSecondary)
            {
                DrawGripMark(camera, positioning.SecondaryGrip.position, weaponLeft ? RightColor : LeftColor, edited == ViewerCombatTarget.OtherHand);
            }

            if (placed)
            {
                if (positioning.PrimaryHand != null && primary != null)
                {
                    ViewerItemPositioning.DrawReach(positioning.PrimaryHand.position, primary.position);
                }

                if (hasSecondary && positioning.OtherHand != null)
                {
                    ViewerItemPositioning.DrawReach(positioning.OtherHand.position, positioning.SecondaryGrip.position);
                }
            }

            if (TryBuildCombatFrame())
            {
                _gizmo.Draw(camera, _frame);
            }
        }

        private static void DrawGripMark(Camera camera, Vector3 centre, Color color, bool edited)
        {
            float size = ProceduralDebugLines.WorldPerPixel(camera, centre) * (edited ? 5f : 3.5f);
            Vector3 right = camera.transform.right * size;
            Vector3 up = camera.transform.up * size;
            ProceduralDebugLines.Quad(centre - up, centre + right, centre + up, centre - right, edited ? color : new Color(color.r, color.g, color.b, 0.6f));
        }

        /// <summary>The colour of a group of parts in the view: the grip point, the arm, and each finger.</summary>
        private static Color GroupColor(string group) => group switch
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

        /// <summary>
        /// A line from each joint to the one its bone leads to, so the hand reads as a skeleton: the selected bone's segment is
        /// thick and white, the segments that turn with it (everything beyond its joint) are thick in their finger's colour, and
        /// the rest are thin and dim.
        /// </summary>
        private void DrawBoneLinks(Camera camera, ViewerHoldHand hand)
        {
            HandPart selected = _setup.Poses.SelectedPart;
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
                    ProceduralDebugLines.Thick(camera, from, to, 1.5f, new Color(color.r, color.g, color.b, _setup.Poses.PartAvailable(part) ? 0.6f : 0.3f));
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

        private void DrawJoints(Camera camera, ViewerHoldHand hand)
        {
            DrawBoneLinks(camera, hand);
            HandPart selectedPart = _setup.Poses.SelectedPart;
            foreach (HandPart part in ViewerHandPose.Parts)
            {
                if (!_setup.Poses.PartAvailable(part) || !JointPosition(hand, part, out Vector3 world))
                {
                    continue;
                }

                bool selected = part == selectedPart;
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
