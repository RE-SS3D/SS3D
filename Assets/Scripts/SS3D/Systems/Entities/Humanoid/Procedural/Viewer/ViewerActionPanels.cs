using System;
using System.Collections.Generic;
using SS3D.Systems.Health;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Actions mode's plates, in the hold panel's grid (<see cref="ViewerHoldView"/>): the bare hands' actions on the left,
    /// what the picked one is and the settings that shape it on the right, and its timeline docked under the view
    /// (<see cref="ViewerActionTimeline"/>). They follow <see cref="ViewerActionStage"/> every frame and hold no state of their own.
    /// </summary>
    internal sealed class ViewerActionPanels
    {
        private static readonly string[] StanceLabels = { "IDLE", "GUARD" };
        private static readonly string[] PartLabels = { "WRIST", "ELBOW", "HAND", "SHOULDER", "FINGER" };
        private static readonly string[] PartHues = { "ih-hue-punch", "ih-hue-target", "ih-hue-shove", "ih-hue-stance", "ih-hue-keys" };
        private static readonly string[] FingerLabels = { "THUMB", "INDEX", "MIDDLE", "RING" };
        private static readonly string[] JointLabels = { "1", "2", "3" };

        private static readonly (string Label, BodyZone Zone)[] Zones =
        {
            ("HEAD", BodyZone.Head), ("CHEST", BodyZone.Chest), ("GROIN", BodyZone.Groin), ("LEG", BodyZone.RightLeg),
        };

        private readonly ViewerHoldSetup _setup;
        private readonly ViewerHoldWidgets _ui;
        private readonly List<Action> _refreshers;
        private readonly ViewerActionTimeline _timeline;

        internal ViewerActionPanels(ViewerHoldSetup setup, ViewerHoldWidgets ui)
        {
            _setup = setup;
            _ui = ui;
            _refreshers = ui.Refreshers;
            _timeline = new ViewerActionTimeline(setup, ui);
        }

        private ViewerActionStage Stage => _setup.Actions;

        // The browser ------------------------------------------------------------------------------------------------------

        internal void BuildBrowser(VisualElement parent)
        {
            VisualElement plate = El(parent, "ih-plate", "ih-browser");
            _refreshers.Add(() => SetShown(plate, _setup.ActionsMode));
            VisualElement head = El(plate, "ih-head");
            Txt(head, "ACTIONS", "ih-title");
            Txt(head, Stage.List.Count.ToString(), "ih-count");

            VisualElement group = El(plate, "ih-group", "ih-hue-actions");
            El(group, "ih-group__bar", "ih-tint-bg");
            Txt(group, "BARE HANDS", "ih-group__label", "ih-tint-text");
            for (int i = 0; i < Stage.List.Count; i++)
            {
                int index = i;
                ViewerBasicAction action = Stage.List[i];
                VisualElement row = El(plate, "ih-row", action.Hue);
                El(row, "ih-row__stripe", "ih-tint-bg");
                Txt(row, action.Label, "ih-row__name", "ih-tint-text");
                Txt(row, action.Detail, "ih-row__detail");
                row.AddManipulator(new Clickable(() => Stage.Select(index)));
                _refreshers.Add(() => row.EnableInClassList("is-selected", Stage.SelectedIndex == index));
            }

            // Where the item actions go: tied to the item, in the Items list (soda, extinguisher).
            Txt(plate, "ITEM ACTIONS LIVE UNDER THEIR ITEM", "ih-empty");
            Spacer(plate);
            Txt(plate, "UP DOWN PICK  ·  ENTER PLAYS AGAIN  ·  RIGHT DRAG ORBITS", "ih-foot");
        }

        // The inspector ----------------------------------------------------------------------------------------------------

        internal void BuildInspector(VisualElement parent)
        {
            VisualElement plate = El(parent, "ih-plate", "ih-editor");
            _refreshers.Add(() => SetShown(plate, _setup.ActionsMode));
            VisualElement head = El(plate, "ih-title-row");
            Label name = Txt(head, string.Empty, "ih-name", "ih-tint-text");
            string nameHue = null;
            VisualElement tags = El(plate, "ih-tags");
            Label source = Txt(tags, "BAKED TAKE", "ih-tag", "ih-tag--info");
            string sourceHue = null;
            Label keys = Txt(tags, string.Empty, "ih-tag", "ih-hue-keys");
            Label length = Txt(tags, string.Empty, "ih-tag", "ih-hue-timing");
            _refreshers.Add(() =>
            {
                HumanoidAction action = Stage.Source;
                SetText(name, Stage.Selected.Label);
                if (nameHue != Stage.Selected.Hue)
                {
                    if (nameHue != null)
                    {
                        head.RemoveFromClassList(nameHue);
                    }

                    nameHue = Stage.Selected.Hue;
                    head.AddToClassList(nameHue);
                }
                ActionClip clip = Stage.Editor.Clip;
                SetText(source, clip != null ? "ACTION CLIP" : "BAKED TAKE");
                string hue = clip != null ? "ih-hue-saved" : null;
                if (hue != sourceHue)
                {
                    if (sourceHue != null)
                    {
                        source.RemoveFromClassList(sourceHue);
                    }

                    if (hue != null)
                    {
                        source.AddToClassList(hue);
                    }

                    sourceHue = hue;
                }

                SetText(keys, clip != null ? $"{clip.Arm.Keys.Count} KEYS" : action != null ? $"{action.Keys.Count} KEYS" : "NOT IN THE LIBRARY");
                SetText(length, action != null ? $"{action.Length:0.00} S" : string.Empty);
                SetShown(source, action != null);
            });

            ScrollView scroll = new(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("ih-scroll");
            plate.Add(scroll);
            VisualElement body = El(scroll.contentContainer, "ih-body");
            BuildClip(body);
            BuildStance(body);
            BuildTiming(body);
            BuildPunch(body);
            BuildTarget(body);
            Txt(body, "THE PUNCH NUMBERS PLAY LIVE AND SAVE WITH THE SETTINGS; THE CLIP SAVES WITH THE ACTION LIBRARY", "ih-note");
        }

        /// <summary>
        /// The action's clip: CONVERT makes it from the take; then the key under the playhead is edited with the gizmo on the part
        /// picked here, keys are added and deleted, and SAVE writes the library.
        /// </summary>
        private void BuildClip(VisualElement body)
        {
            ViewerClipEditor editor = Stage.Editor;
            Txt(body, "CLIP", "ih-cap", "ih-cap--field", "ih-hue-keys");
            Label state = Txt(body, string.Empty, "ih-act-line", "ih-hue-keys");
            VisualElement make = El(body, "ih-actions");
            Label convert = Btn(make, "CONVERT TAKE", editor.Convert, "ih-btn--wide", "ih-btn--primary");
            Label take = Btn(make, "USE TAKE", editor.UseTake, "ih-btn--wide", "ih-hue-revert");
            Label save = Btn(make, "SAVE", editor.Save, "ih-btn--wide", "ih-btn--primary");

            VisualElement edit = El(body);
            VisualElement keyRow = El(edit, "ih-actions");
            Label add = Btn(keyRow, "ADD KEY", editor.AddKey, "ih-btn--wide", "ih-hue-saved");
            Label delete = Btn(keyRow, "DELETE KEY", editor.DeleteKey, "ih-btn--wide", "ih-hue-strike");
            Label pull = Btn(keyRow, "TARGET PULL", () => Stage.TargetPull = !Stage.TargetPull, "ih-btn--wide", "ih-btn--toggle", "ih-hue-target");
            Txt(edit, "GIZMO MOVES OR TURNS", "ih-cap", "ih-cap--field", "ih-hue-keys");
            _ui.Segmented(edit, PartLabels, () => (int)editor.Part, index => editor.Part = (ViewerClipPart)index, PartHues, "ih-seg--small");
            VisualElement finger = El(edit);
            _ui.Segmented(finger, FingerLabels, () => editor.Finger, index => editor.Finger = index, FilledHues(FingerLabels.Length, "ih-hue-keys"));
            _ui.Segmented(finger, JointLabels, () => editor.Joint - 1, index => editor.Joint = index + 1, FilledHues(JointLabels.Length, "ih-hue-keys"),
                "ih-seg--small");
            Txt(edit, "PRESS A KEY ON THE TIMELINE, THEN DRAG THE GIZMO  ·  K ADDS  ·  DEL DELETES  ·  CTRL+Z UNDOES", "ih-note");
            _refreshers.Add(() =>
            {
                ActionClip clip = editor.Clip;
                bool has = clip != null;
                int key = editor.SelectedKey;
                SetShown(convert, !has && Stage.Source != null);
                SetShown(take, has);
                SetShown(save, has || editor.Dirty);
                save.EnableInClassList("is-off", !editor.Dirty);
                SetShown(edit, has);
                SetShown(finger, editor.Part == ViewerClipPart.Finger);
                add.EnableInClassList("is-off", key >= 0 || Stage.Playing);
                delete.EnableInClassList("is-off", key < 0);
                pull.EnableInClassList("is-on", Stage.TargetPull);
                string text = !has ? "THE BAKED TAKE PLAYS  ·  CONVERT TO EDIT"
                    : key >= 0 ? $"KEY {key + 1} OF {clip.Arm.Keys.Count}  ·  {clip.Arm.Keys[key].Time:0.000} S"
                    : Stage.Playing ? "HOLD TO PICK A KEY" : "NO KEY HERE  ·  ADD ONE OR PRESS A KEY";
                SetText(state, editor.Dirty ? text + "  ·  UNSAVED" : text);
            });
        }

        private static string[] FilledHues(int count, string hue)
        {
            string[] hues = new string[count];
            Array.Fill(hues, hue);
            return hues;
        }

        /// <summary>What the body stands in: the game's idle, or the old fists guard.</summary>
        private void BuildStance(VisualElement body)
        {
            Txt(body, "STANCE", "ih-cap", "ih-cap--field", "ih-hue-stance");
            _ui.Segmented(body, StanceLabels, () => (int)Stage.Stance, index => Stage.Stance = (ViewerActionStance)index,
                new[] { "ih-hue-stance", "ih-hue-guard" });
        }

        /// <summary>The take's timing, each line in its colour on the timeline: read-only until the clip can be edited.</summary>
        private void BuildTiming(VisualElement body)
        {
            Txt(body, "TIMING", "ih-cap", "ih-cap--field", "ih-hue-timing");
            VisualElement lines = El(body);
            HumanoidAction built = null;
            bool builtAny = false;
            _refreshers.Add(() =>
            {
                HumanoidAction action = Stage.Source;
                if (builtAny && action == built)
                {
                    return;
                }

                builtAny = true;
                built = action;
                lines.Clear();
                if (action == null)
                {
                    Txt(lines, "THE BODY'S ACTION LIBRARY HAS NO " + Stage.Selected.ActionName.ToUpperInvariant(), "ih-act-line", "ih-hue-strike");
                    return;
                }

                foreach (ActionMark mark in action.Marks)
                {
                    int frame = Mathf.RoundToInt(mark.Time / ViewerActionStage.FrameSeconds);
                    Txt(lines, $"{mark.Name.ToUpperInvariant()}  {mark.Time:0.000} S  F {frame}", "ih-act-line", ViewerActionTimeline.MarkHue(mark.Name));
                }

                Txt(lines, $"BLEND IN  {action.BlendInSeconds:0.00} S", "ih-act-line", "ih-hue-blendin");
                Txt(lines, $"BLEND OUT  FROM {action.BlendOutStart:0.000} S  OVER {action.BlendOutSeconds:0.00} S", "ih-act-line", "ih-hue-blendout");
            });
        }

        /// <summary>The punch's tunables (the body settings asset's), live: speed, reach, variety.</summary>
        private void BuildPunch(VisualElement body)
        {
            VisualElement section = El(body);
            _refreshers.Add(() => SetShown(section, Stage.Selected.Kind == ViewerBasicActionKind.Punch));
            Txt(section, "PUNCH", "ih-cap", "ih-cap--field", "ih-hue-punch");
            Setting(section, "FOLLOW-THROUGH SPEED", () => BodySettings.PunchFollowThroughRate, value => BodySettings.PunchFollowThroughRate = Mathf.Max(0.1f, value), "0.00");
            Setting(section, "VARIETY", () => BodySettings.PunchVariety, value => BodySettings.PunchVariety = Mathf.Clamp01(value), "0.00");
            Setting(section, "REACH (M)", () => BodySettings.SwingTargetReach, value => BodySettings.SwingTargetReach = Mathf.Max(0f, value), "0.00");
            Setting(section, "MAX LEAN (DEG)", () => BodySettings.MaxPunchLean, value => BodySettings.MaxPunchLean = Mathf.Clamp(value, 0f, 120f), "0");
            Setting(section, "MAX CROUCH (M)", () => BodySettings.MaxPunchCrouch, value => BodySettings.MaxPunchCrouch = Mathf.Max(0f, value), "0.00");
        }

        /// <summary>What the action is aimed at: how far in front, and which part of it.</summary>
        private void BuildTarget(VisualElement body)
        {
            Txt(body, "TARGET", "ih-cap", "ih-cap--field", "ih-hue-target");
            Setting(body, "DISTANCE (M)", () => Stage.TargetDistance, value => Stage.TargetDistance = value, "0.00");
            string[] labels = new string[Zones.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = Zones[i].Label;
            }

            string[] hues = new string[labels.Length];
            Array.Fill(hues, "ih-hue-target");
            VisualElement zones = _ui.Segmented(body, labels, () => Array.FindIndex(Zones, zone => zone.Zone == Stage.TargetZone),
                index => Stage.TargetZone = Zones[index].Zone, hues);
            // A pickup reaches for a table item: no body, no zone.
            _refreshers.Add(() => SetShown(zones, Stage.Selected.Kind != ViewerBasicActionKind.Pickup));
        }

        private void Setting(VisualElement parent, string label, Func<float> get, Action<float> set, string format)
        {
            VisualElement row = El(parent, "ih-act-setting");
            Txt(row, label, "ih-act-setting__label");
            _ui.Number(row, string.Empty, "ih-act-num", get, set, format);
        }

        /// <summary>The settings asset's body tunables: the same instance the body reads, so a change shows at once.</summary>
        private static ProceduralBodySettings BodySettings => Coimbra.ScriptableSettings.GetOrFind<ProceduralAnimationSettings>().Body;

        // The timeline -----------------------------------------------------------------------------------------------------

        internal void BuildTimeline(VisualElement dock) => _timeline.Build(dock);

        internal static void SetText(Label label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }
    }
}
