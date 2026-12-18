using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Actions mode's tools, as the hold editor's: the top bar (the arm edited, MOVE / TURN, LOCAL / WORLD axes, the keys,
    /// the gizmos, undo, redo, save), each with its key in the caption (<see cref="ViewerControls"/>), and the inspector's part
    /// picker: the torso, the arm and each finger's joints in their colours, and buttons that bend a whole finger on the key.
    /// </summary>
    internal sealed class ViewerActionBar
    {
        // Degrees a joint for one press of a finger's BEND button.
        private const float BendStep = 12f;

        private static readonly string[] Torso = { "SPINE", "CHEST", "NECK", "HEAD" };
        private static readonly string[] ArmParts = { "SHOULDER", "ELBOW", "HAND" };
        private static readonly ViewerClipPart[] ArmPartIds = { ViewerClipPart.Shoulder, ViewerClipPart.Elbow, ViewerClipPart.Hand };

        private readonly ViewerHoldSetup _setup;
        private readonly ViewerHoldWidgets _ui;
        private readonly List<Action> _refreshers;

        internal ViewerActionBar(ViewerHoldSetup setup, ViewerHoldWidgets ui)
        {
            _setup = setup;
            _ui = ui;
            _refreshers = ui.Refreshers;
        }

        private ViewerClipEditor Editor => _setup.Actions.Editor;

        // The top bar ------------------------------------------------------------------------------------------------------

        internal void BuildBar(VisualElement top)
        {
            VisualElement bar = El(top, "ih-plate", "ih-bar");
            _refreshers.Add(() => SetShown(bar, _setup.ActionsMode));
            ViewerClipEditor editor = Editor;

            VisualElement arm = ViewerHoldView.Group(bar, "ARM  1 2", column => _ui.Segmented(column, new[] { "ACTING", "OTHER" },
                () => editor.ArmIndex, index => editor.ArmIndex = index, new[] { "ih-hue-stance", "ih-hue-stance" }));
            VisualElement tool = ViewerHoldView.Group(bar, "TOOL  W E", column => _ui.Segmented(column, new[] { "MOVE", "TURN" },
                () => editor.Tool == ViewerGizmo.Tool.Move ? 0 : 1,
                index => _setup.Gizmos.Tool = index == 0 ? ViewerGizmo.Tool.Move : ViewerGizmo.Tool.Rotate, new[] { "ih-hue-move", "ih-hue-turn" }));
            ViewerHoldView.Group(bar, "AXES  X", column => _ui.Segmented(column, new[] { "LOCAL", "WORLD" }, () => _setup.Gizmos.Local ? 0 : 1,
                index => _setup.Gizmos.Local = index == 0, new[] { "ih-hue-local", "ih-hue-world" }));

            VisualElement keys = ViewerHoldView.Group(bar, "KEY  [ ]  K  DEL", column =>
            {
                VisualElement row = El(column, "ih-bar__row");
                Btn(row, "<", () => editor.StepKey(-1), "ih-btn--bar", "ih-hue-keys");
                Btn(row, ">", () => editor.StepKey(1), "ih-btn--bar", "ih-hue-keys");
                Label add = Btn(row, "ADD", editor.AddKey, "ih-btn--bar", "ih-hue-saved");
                Label delete = Btn(row, "DEL", editor.DeleteKey, "ih-btn--bar", "ih-hue-strike");
                _refreshers.Add(() =>
                {
                    add.EnableInClassList("is-off", editor.SelectedKey >= 0 || _setup.Actions.Playing);
                    delete.EnableInClassList("is-off", editor.SelectedKey < 0);
                });
                return row;
            });

            Label gizmos = Btn(bar, "GIZMOS  Q", () => _setup.Gizmos.Shown = !_setup.Gizmos.Shown, "ih-btn--bar", "ih-btn--toggle", "ih-hue-gizmos");
            Label undo = Btn(bar, "UNDO", editor.Edits.Undo, "ih-btn--bar", "ih-hue-undo");
            Label redo = Btn(bar, "REDO", editor.Edits.Redo, "ih-btn--bar", "ih-hue-redo");
            Label revert = Btn(bar, "REVERT", editor.Edits.Revert, "ih-btn--bar", "ih-hue-revert");
            Label save = Btn(bar, "SAVE", editor.Edits.Save, "ih-btn--bar", "ih-btn--primary");
            _refreshers.Add(() =>
            {
                ActionClip clip = editor.Clip;
                bool has = clip != null;
                SetShown(arm, has);
                arm.EnableInClassList("is-off", has && clip.Arms.Count < 2);
                SetShown(tool, has);
                tool.Q(className: "ih-seg")?.EnableInClassList("is-locked", editor.ToolLocked);
                SetShown(keys, has);
                gizmos.EnableInClassList("is-on", _setup.Gizmos.Shown);
                undo.EnableInClassList("is-off", !editor.Edits.CanUndo);
                redo.EnableInClassList("is-off", !editor.Edits.CanRedo);
                // Back to the saved clip: only while this action's clip differs from it.
                SetShown(revert, editor.Edits.Dirty);
                // Saves every action's changed clip, so it stays on while any has changes.
                SetShown(save, has || editor.Edits.AnyDirty);
                save.EnableInClassList("is-off", !editor.Edits.AnyDirty);
            });
        }

        // The part picker --------------------------------------------------------------------------------------------------

        /// <summary>
        /// The bones the gizmo can take, a row a group, in the colours of their dots in the view: the torso, the arm, then each
        /// finger's three joints with BEND buttons that curl or open the whole finger on the key. A grid: names, parts, bend.
        /// </summary>
        internal void BuildPicker(VisualElement parent)
        {
            ViewerClipEditor editor = Editor;
            VisualElement picker = El(parent, "ih-parts", "ih-parts--clip");
            VisualElement head = El(picker, "ih-part-row");
            Txt(head, "PART", "ih-part-name", "ih-cap");
            Label what = Txt(head, string.Empty, "ih-part-what", "ih-hue-keys");
            Txt(head, "BEND", "ih-part-tail", "ih-cap");
            _refreshers.Add(() => ViewerActionPanels.SetText(what, Describe(editor)));

            VisualElement torso = Row(picker, "BODY", "grp-grip");
            Part(torso, Torso[0], ViewerClipPart.Spine, 0, 1, "grp-grip");
            Part(torso, Torso[1], ViewerClipPart.Chest, 0, 1, "grp-grip");
            Part(torso, Torso[2], ViewerClipPart.Neck, 0, 1, "grp-grip");
            Part(torso, Torso[3], ViewerClipPart.Head, 0, 1, "grp-grip");
            El(picker[picker.childCount - 1], "ih-part-tail");

            VisualElement arm = Row(picker, "ARM", "grp-arm");
            for (int i = 0; i < ArmParts.Length; i++)
            {
                Part(arm, ArmParts[i], ArmPartIds[i], 0, 1, "grp-arm");
            }

            El(picker[picker.childCount - 1], "ih-part-tail");
            for (int f = 0; f < ViewerClipParts.FingerCount; f++)
            {
                BuildFinger(picker, f);
            }
        }

        /// <summary>A row: its name, then the parts' cell (returned), the bend cell added after by the caller.</summary>
        private static VisualElement Row(VisualElement picker, string name, string group)
        {
            VisualElement row = El(picker, "ih-part-row");
            Txt(row, name, "ih-part-name", group);
            return El(row, "ih-part-cells");
        }

        private void BuildFinger(VisualElement picker, int finger)
        {
            ViewerClipEditor editor = Editor;
            string label = ViewerHandPose.FingerLabels[finger];
            string group = "grp-" + label.ToLowerInvariant();
            VisualElement cells = Row(picker, label.ToUpperInvariant(), group);
            VisualElement row = cells.parent;
            for (int j = 1; j <= 3; j++)
            {
                Part(cells, j.ToString(), ViewerClipPart.Finger, finger, j, group);
            }

            VisualElement bend = El(row, "ih-part-tail");
            Btn(bend, "-", () => Curl(finger, -BendStep), "ih-part", group);
            Btn(bend, "+", () => Curl(finger, BendStep), "ih-part", group);
            _refreshers.Add(() =>
            {
                row.EnableInClassList("is-hidden", !editor.Parts.Available(ViewerClipPart.Finger, finger, 1));
                bend.EnableInClassList("is-off", editor.Pose == null);
            });
        }

        /// <summary>Curls finger <paramref name="finger"/> on the key by <paramref name="degrees"/> a joint (open when negative): one undo step.</summary>
        private void Curl(int finger, float degrees) => Editor.Edits.Change("a bend", () => Editor.Tools.CurlFinger(finger, degrees));

        private void Part(VisualElement row, string label, ViewerClipPart part, int finger, int joint, string group)
        {
            ViewerClipEditor editor = Editor;
            Label chip = Btn(row, label, () => editor.Select(part, finger, joint), "ih-part", group);
            _refreshers.Add(() =>
            {
                chip.EnableInClassList("is-on", editor.IsSelected(part, finger, joint));
                chip.EnableInClassList("is-off", !editor.Parts.Available(part, finger, joint));
            });
        }

        /// <summary>The picked part and what the gizmo does to it.</summary>
        private static string Describe(ViewerClipEditor editor)
        {
            string name = editor.Part switch
            {
                ViewerClipPart.Finger => $"{ViewerHandPose.FingerLabels[Mathf.Clamp(editor.Finger, 0, ViewerClipParts.FingerCount - 1)].ToUpperInvariant()} {editor.Joint}",
                _ => editor.Part.ToString().ToUpperInvariant(),
            };
            bool move = editor.Tool == ViewerGizmo.Tool.Move;
            return editor.Part == ViewerClipPart.Elbow ? name + (move ? "  ·  SWINGS" : "  ·  BENDS") : name + (move ? "  ·  MOVES" : "  ·  TURNS");
        }
    }
}
