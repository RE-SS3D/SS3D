using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds panel's Hand pose tab: the pose of the hold shown (the hold style's preset, the item's own carry pose, or
    /// the item's fingers and arm turns in another hold), the part picker with a bend slider for each finger, and the numbers
    /// of the part picked.
    /// </summary>
    internal sealed class ViewerHoldPosePanel
    {
        private static readonly string[] PoseTargets = { "THIS ITEM", "PRESET" };

        private readonly ViewerHoldSetup _setup;
        private readonly ViewerHoldWidgets _ui;
        private readonly List<Action> _refreshers;
        private readonly float[] _bendLast = new float[ViewerHandPose.Fingers.Length];

        /// <summary>The angles the selected joint's rotation boxes show: the typed ones while they still make the rotation (none flip past 90°).</summary>
        private readonly ViewerEulerReadout _partAngles = new();

        internal ViewerHoldPosePanel(ViewerHoldSetup setup, ViewerHoldWidgets ui)
        {
            _setup = setup;
            _ui = ui;
            _refreshers = ui.Refreshers;
        }

        /// <summary>The title of the hand pose tab: the preset (the hold style's pose), the item's own carry pose, else the item's fingers in the hold shown.</summary>
        private string PoseTitle()
        {
            if (_setup.Target.PoseShared)
            {
                return HoldName(_setup.Style) + " PRESET";
            }

            if (_setup.Target.EditsCarryItem)
            {
                return "CARRY · ARM + FINGERS";
            }

            string hold = _setup.Target.Situation switch
            {
                HeldItemSituation.ThrowOver => "THROW ABOVE",
                HeldItemSituation.ThrowUnder => "THROW BELOW",
                HeldItemSituation.Point => "POINT",
                _ => _setup.Target.EditsOtherHandPose ? "AIM · OTHER HAND" : "AIM · HOLDING HAND",
            };
            // The arm row and the fingers under the title say what is edited; the title only says which hold and hand.
            return hold;
        }

        /// <summary>Builds the Hand pose tab on <paramref name="body"/>.</summary>
        internal void Build(VisualElement body)
        {
            VisualElement title = El(body, "ih-row-head");
            Label style = Txt(title, string.Empty, "ih-pose-title");
            Spacer(title);
            Label shared = Txt(title, string.Empty, "ih-tag", "ih-tag--info");
            Label none = Txt(body, "THIS HOLD HAS NO ARM POSE IN THE GUIDE: THE ARM IS LEFT TO THE ANIMATION. PICK ANOTHER HOLD ON THE ITEM GRIP TAB.", "ih-note", "ih-note--warn");

            // The carry hold's pose is this item's own bones over the hold style's preset: either can be edited.
            VisualElement targetRow = El(body, "ih-row-head");
            Txt(targetRow, "EDIT", "ih-cap");
            Spacer(targetRow);
            _ui.Segmented(targetRow, PoseTargets, () => (int)_setup.PoseTarget, index => _setup.PoseTarget = (ViewerPoseTarget)index, null, "ih-seg--small");
            _refreshers.Add(() => SetShown(targetRow, _setup.Target.Context == ViewerHoldContext.Carry));

            // Every hold but carrying has fingers of this item's own, over what the carry hold and the stance leave: set none, and they are left.
            VisualElement own = El(body, "ih-own");
            Label ownText = Txt(own, string.Empty, "ih-note");
            VisualElement ownButtons = El(own, "ih-own__buttons");
            Label fromCarry = Btn(ownButtons, "FROM CARRY", () => _setup.Poses.StartFromCarry(), "ih-btn--small");
            Label useBase = Btn(ownButtons, "USE BASE", () => _setup.Poses.UseBase(), "ih-btn--small");
            _refreshers.Add(() =>
            {
                bool carry = _setup.Target.PoseShared;
                bool carryItem = _setup.Target.EditsCarryItem;
                string text = PoseTitle();
                if (style.text != text)
                {
                    style.text = text;
                }

                int items = _setup.ItemsUsing(_setup.Style);
                string sharedText = carry ? (items == 1 ? "1 ITEM" : $"{items} ITEMS") : "THIS ITEM";
                string fromText = carryItem ? "COPY PRESET" : "FROM CARRY";
                string useText = carryItem ? "USE PRESET" : "USE BASE";
                if (fromCarry.text != fromText)
                {
                    fromCarry.text = fromText;
                }

                if (useBase.text != useText)
                {
                    useBase.text = useText;
                }
                if (shared.text != sharedText)
                {
                    shared.text = sharedText;
                }

                none.EnableInClassList("is-hidden", _setup.Target.Context != ViewerHoldContext.Carry || _setup.Target.PoseEditable);
                SetShown(own, !carry);
                string ownWanted = carryItem
                    ? _setup.Poses.HasOwnPose
                        ? "ARM, WRIST AND FINGERS OF ITS OWN: ONLY THE BONES YOU TURN ARE SET, THE REST FOLLOW THE PRESET"
                        : "NO POSE OF ITS OWN: " + _setup.Poses.BaseText + ". TURN A JOINT, MOVE THE ITEM WITH ITS HAND, OR COPY THE PRESET"
                    : _setup.Poses.HasOwnPose
                        ? "ARM TURNS AND FINGERS OF ITS OWN: ONLY THE BONES YOU TURN ARE SET, THE REST STAY AS THE BODY LEAVES THEM"
                        : "NOTHING SET: " + _setup.Poses.BaseText + ". TURN A JOINT, OR START FROM THE CARRY FINGERS";
                if (ownText.text != ownWanted)
                {
                    ownText.text = ownWanted;
                }

                useBase.EnableInClassList("is-off", !_setup.Poses.HasOwnPose);
                fromCarry.EnableInClassList("is-off", !_setup.Target.PoseEditable || _setup.HandPose.PoseOf(_setup.Style) == null);
            });

            VisualElement picker = El(body, "ih-parts");
            _refreshers.Add(() => picker.EnableInClassList("is-off", !_setup.Target.PoseEditable));
            Txt(picker, "PART  (OR CLICK A DOT IN THE VIEW)", "ih-cap");
            VisualElement gripRow = El(picker, "ih-part-row");
            Txt(gripRow, "HAND", "ih-part-name", "grp-grip");
            Part(gripRow, ViewerHandPose.Parts[0], "GRIP POINT");
            // Every hold has the arm to edit: the carry hold's is a pose (the preset's, or the item's over it); every other hold's is a turn
            // of the item's own on top of what the body does (the stance, the throw, the gesture), so the row says TURN there.
            VisualElement armRow = El(picker, "ih-part-row");
            Txt(armRow, "ARM", "ih-part-name", "grp-arm");
            Part(armRow, ViewerHandPose.Parts[1], "UPPER");
            Part(armRow, ViewerHandPose.Parts[2], "FORE");
            Part(armRow, ViewerHandPose.Parts[3], "WRIST");

            // The grip point belongs to the preset: the other holds' grips are the item's, on the Item grip tab.
            _refreshers.Add(() => SetShown(gripRow, _setup.Target.PoseShared));
            for (int f = 0; f < ViewerHandPose.Fingers.Length; f++)
            {
                BuildFingerRow(picker, f);
            }

            BuildPartFields(body);
        }

        private void Part(VisualElement row, HandPart part, string label, string extra = null)
        {
            Label chip = Btn(row, label, () => _setup.Poses.SelectPart(part), "ih-part", "grp-" + part.Group.ToLowerInvariant(), extra);
            _refreshers.Add(() =>
            {
                chip.EnableInClassList("is-on", _setup.Poses.SelectedPart == part);
                chip.EnableInClassList("is-off", !_setup.Poses.PartAvailable(part));
            });
        }

        private void BuildFingerRow(VisualElement picker, int finger)
        {
            VisualElement row = El(picker, "ih-part-row");
            string group = ViewerHandPose.FingerLabels[finger];
            Txt(row, group.ToUpperInvariant(), "ih-part-name", "grp-" + group.ToLowerInvariant());
            foreach (HandPart part in ViewerHandPose.Parts)
            {
                if (part.Group == group)
                {
                    Part(row, part, part.Joint.ToString());
                }
            }

            // A spring: drag it to bend the whole finger, and it comes back to the middle.
            Slider bend = new(-40f, 40f) { showInputField = false };
            bend.AddToClassList("ih-bend");
            bend.AddToClassList("grp-" + group.ToLowerInvariant());
            bend.RegisterValueChangedCallback(change =>
            {
                float step = change.newValue - _bendLast[finger];
                _bendLast[finger] = change.newValue;
                _setup.Poses.CurlFinger(finger, step);
            });
            bend.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                _bendLast[finger] = 0f;
                bend.SetValueWithoutNotify(0f);
            });
            row.Add(bend);

            // A rig without this finger's bones has nothing to bend.
            _refreshers.Add(() =>
            {
                bool any = false;
                foreach (HandPart part in ViewerHandPose.Parts)
                {
                    any |= part.Group == group && _setup.Poses.PartAvailable(part);
                }

                row.EnableInClassList("is-hidden", !any);
            });
        }

        private void BuildPartFields(VisualElement body)
        {
            VisualElement head = El(body, "ih-row-head");
            Label title = Txt(head, string.Empty, "ih-part-title");
            Spacer(head);
            Btn(head, "RESET PART", () => _setup.Poses.RevertPart(_setup.Poses.SelectedPart), "ih-btn--small");

            Label rotationCap = Txt(body, "ROTATION  DEG  (LEFT ARM MIRRORS)", "ih-cap", "ih-cap--field");
            const string rotationText = "ROTATION  DEG  (LEFT ARM MIRRORS)";
            const string turnText = "TURN ON TOP OF BODY  DEG  (LEFT MIRRORS)";
            VisualElement rotation = El(body, "ih-fields");
            _ui.Number(rotation, "X", "ih-num--x", () => PartEuler().x, v => EditPart(0, v), "0.0");
            _ui.Number(rotation, "Y", "ih-num--y", () => PartEuler().y, v => EditPart(1, v), "0.0");
            _ui.Number(rotation, "Z", "ih-num--z", () => PartEuler().z, v => EditPart(2, v), "0.0");
            Label gripCap = Txt(body, "GRIP POINT  MM  (UNDER THE HAND BONE)", "ih-cap", "ih-cap--field");
            VisualElement grip = El(body, "ih-fields");
            _ui.Number(grip, "X", "ih-num--x", () => GripPoint().x * 1000f, v => EditGripPoint(0, v / 1000f), "0.0");
            _ui.Number(grip, "Y", "ih-num--y", () => GripPoint().y * 1000f, v => EditGripPoint(1, v / 1000f), "0.0");
            _ui.Number(grip, "Z", "ih-num--z", () => GripPoint().z * 1000f, v => EditGripPoint(2, v / 1000f), "0.0");
            string titleGroup = null;
            _refreshers.Add(() =>
            {
                HandPart part = _setup.Poses.SelectedPart;
                bool isGrip = part.IsGrip;
                string text = part.IsFinger ? $"{part.Group.ToUpperInvariant()} JOINT {part.Joint}" : part.Label.ToUpperInvariant();
                if (title.text != text)
                {
                    title.text = text;
                }

                string group = "grp-" + part.Group.ToLowerInvariant();
                if (group != titleGroup)
                {
                    if (titleGroup != null)
                    {
                        title.RemoveFromClassList(titleGroup);
                    }

                    title.AddToClassList(group);
                    titleGroup = group;
                }

                string capText = _setup.Poses.IsArmTurn(part) ? turnText : rotationText;
                if (rotationCap.text != capText)
                {
                    rotationCap.text = capText;
                }

                SetShown(rotationCap, !isGrip);
                SetShown(rotation, !isGrip);
                SetShown(gripCap, isGrip);
                SetShown(grip, isGrip);
                rotation.SetEnabled(_setup.Target.PoseEditable);
                grip.SetEnabled(_setup.Target.PoseEditable);
            });
        }

        private Vector3 PartEuler()
        {
            if (!_setup.Poses.TryGetPartRotation(_setup.Poses.SelectedPart, out Quaternion rotation))
            {
                return Vector3.zero;
            }

            return _partAngles.Read(rotation);
        }

        private void EditPart(int axis, float value)
        {
            Vector3 euler = PartEuler();
            euler[axis] = value;
            _partAngles.Remember(euler);
            _setup.Poses.SetPartRotation(_setup.Poses.SelectedPart, Quaternion.Euler(euler));
        }

        private Vector3 GripPoint() => _setup.Poses.TryGetGripPoint(out Vector3 point) ? point : Vector3.zero;

        private void EditGripPoint(int axis, float value)
        {
            Vector3 point = GripPoint();
            point[axis] = value;
            _setup.Poses.SetGripPoint(point);
        }
    }
}
