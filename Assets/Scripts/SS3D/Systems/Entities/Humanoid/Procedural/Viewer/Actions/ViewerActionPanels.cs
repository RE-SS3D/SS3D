using System;
using System.Collections.Generic;
using SS3D.Systems.Health;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Actions mode's plates, in the hold panel's grid (<see cref="ViewerWorkbenchPanel"/>): the generic actions on the left,
    /// what the picked one is and the settings that shape it on the right, and its timeline docked under the view
    /// (<see cref="ViewerActionTimeline"/>). They follow <see cref="ViewerActionStage"/> every frame and hold no state of their own.
    /// </summary>
    internal sealed class ViewerActionPanels : IViewerModePanel
    {
        private static readonly string[] StanceLabels = { "IDLE", "GUARD" };
        private static readonly string[] PresetLabels = { "OPEN", "FLAT", "FIST", "GRIP" };

        private static readonly (string Label, BodyZone Zone)[] Zones =
        {
            ("HEAD", BodyZone.Head), ("CHEST", BodyZone.Chest), ("GROIN", BodyZone.Groin), ("LEG", BodyZone.RightLeg),
        };

        private readonly ViewerWorkbench _bench;
        private readonly ViewerWidgets _ui;
        private readonly List<Action> _refreshers;
        private readonly ViewerActionTimeline _timeline;
        private readonly ViewerActionBar _bar;

        internal ViewerActionPanels(ViewerWorkbench bench, ViewerWidgets ui)
        {
            _bench = bench;
            _ui = ui;
            _refreshers = ui.Refreshers;
            _timeline = new ViewerActionTimeline(bench, ui);
            _bar = new ViewerActionBar(bench, ui);
        }

        public void BuildBar(VisualElement top) => _bar.BuildBar(top);

        private ViewerActionStage Stage => _bench.Actions;

        // The browser ------------------------------------------------------------------------------------------------------

        public void BuildBrowser(VisualElement parent)
        {
            VisualElement plate = El(parent, "ih-plate", "ih-browser");
            VisualElement head = El(plate, "ih-head");
            Txt(head, "ACTIONS", "ih-title");
            BuildList(plate, Txt(head, string.Empty, "ih-count"));

            VisualElement spacer = Spacer(plate);
            BuildItemPicker(plate);
            BuildClipSharing(plate);
            _refreshers.Add(() => SetShown(spacer, !Stage.Selected.TakesItem));
            // The mode's keys, here rather than under the timeline, which takes the window's bottom.
            Label keys = Txt(plate, string.Empty, "ih-foot");
            _refreshers.Add(() => SetText(keys, Stage.Editor.Clip == null
                ? "DRAG THE TIMELINE TO HOLD A MOMENT\nSPACE PLAYS  ·  LEFT RIGHT A FRAME\nUP DOWN PICK  ·  ENTER PLAYS AGAIN\nRIGHT DRAG ORBITS  ·  H HIDES"
                : "CLICK A CROSS GOES TO IT  ·  SHIFT ADDS\nDOUBLE CLICK A KEY GOES TO IT\nCLICK A DOT PICKS A BONE\nW MOVE  E TURN  X AXES  ·  M MERGE\n[ ] KEYS  K ADD  DEL  ·  SPACE PLAYS\nCTRL+Z  CTRL+S  ·  RIGHT DRAG ORBITS"));
        }

        private void BuildList(VisualElement plate, Label count)
        {
            ScrollView list = new(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            list.AddToClassList("ih-act-list");
            plate.Add(list);
            List<VisualElement> rows = new();
            int version = -1;
            int scrolledTo = -1;
            _refreshers.Add(() =>
            {
                if (version != Stage.Actions.Version)
                {
                    version = Stage.Actions.Version;
                    scrolledTo = -1;
                    list.Clear();
                    rows.Clear();
                    SetText(count, Stage.Actions.All.Count.ToString());
                    string heading = null;
                    for (int i = 0; i < Stage.Actions.All.Count; i++)
                    {
                        int index = i;
                        ViewerBasicAction action = Stage.Actions.All[i];
                        if (action.Group != heading)
                        {
                            heading = action.Group;
                            VisualElement group = El(list.contentContainer, "ih-group", "ih-hue-actions");
                            El(group, "ih-group__bar", "ih-tint-bg");
                            Txt(group, heading, "ih-group__label", "ih-tint-text");
                        }

                        VisualElement row = El(list.contentContainer, "ih-row", action.Hue);
                        El(row, "ih-row__stripe", "ih-tint-bg");
                        Txt(row, action.Label, "ih-row__name", "ih-tint-text");
                        Txt(row, action.Detail, "ih-row__detail");
                        row.AddManipulator(new Clickable(() => Stage.Select(index)));
                        rows.Add(row);
                    }
                }

                for (int i = 0; i < rows.Count; i++)
                {
                    rows[i].EnableInClassList("is-selected", Stage.Actions.Index == i);
                }

                // A pick by the keys comes into view; a new row has no layout to scroll to until the frame after.
                int picked = Stage.Actions.Index;
                if (picked != scrolledTo && picked >= 0 && picked < rows.Count && rows[picked].layout.height > 0f)
                {
                    scrolledTo = picked;
                    list.ScrollTo(rows[picked]);
                }
            });
        }

        /// <summary>An item leaves its action's shared clip for one of its own, or comes back to it (pressed twice: it deletes).</summary>
        private void BuildClipSharing(VisualElement plate)
        {
            VisualElement row = El(plate, "ih-actions");
            row.style.flexShrink = 0f;
            Label split = Btn(row, string.Empty, () => Stage.SplitItemClip(), "ih-btn--wide", "ih-hue-keys");
            string armed = null;
            Label share = Btn(row, string.Empty, () =>
            {
                if (armed != Stage.Selected.ClipName)
                {
                    armed = Stage.Selected.ClipName;
                    return;
                }

                armed = null;
                Stage.ShareItemClip();
            }, "ih-btn--wide", "ih-hue-revert");
            GameObject named = null;
            _refreshers.Add(() =>
            {
                ViewerBasicAction action = Stage.Selected;
                bool canSplit = action.CanSplit && Stage.Editor.Clip != null;
                SetShown(row, canSplit || action.OwnClip);
                SetShown(split, canSplit);
                SetShown(share, action.OwnClip);
                if (armed != null && armed != action.ClipName)
                {
                    armed = null;
                }

                SetText(share, armed != null ? "DELETE ITS ANIMATION?" : "USE THE SHARED ONE");
                if (canSplit && Stage.Item.Prefab != named && Stage.Item.Prefab != null)
                {
                    named = Stage.Item.Prefab;
                    SetText(split, "MAKE UNIQUE FOR " + ViewerItemClips.ShortName(named));
                }
            });
        }

        /// <summary>What a pickup or put-down moves, every item in the game searched by name; a drink's, the items that share it.</summary>
        private void BuildItemPicker(VisualElement plate)
        {
            VisualElement picker = El(plate, "ih-act-items");
            Txt(picker, "ITEM", "ih-cap", "ih-cap--field", "ih-hue-pickup");
            VisualElement search = El(picker, "ih-search");
            TextField field = new();
            field.AddToClassList("ih-search__field");
            field.textEdition.placeholder = "SEARCH";
            field.RegisterCallback<KeyDownEvent>(key =>
            {
                if (key.keyCode == KeyCode.Return || key.keyCode == KeyCode.KeypadEnter || key.keyCode == KeyCode.Escape)
                {
                    field.Blur();
                }
            });
            search.Add(field);
            ScrollView list = new(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            list.AddToClassList("ih-list");
            picker.Add(list);
            List<(VisualElement Row, GameObject Prefab)> rows = new();
            string filter = null;
            int total = -1;
            List<GameObject> only = null;
            _refreshers.Add(() =>
            {
                bool shown = Stage.Selected.TakesItem;
                SetShown(picker, shown);
                if (!shown)
                {
                    return;
                }

                string wanted = field.value ?? string.Empty;
                if (wanted != filter || total != _bench.Catalog.Total || only != Stage.Selected.Items)
                {
                    filter = wanted;
                    total = _bench.Catalog.Total;
                    only = Stage.Selected.Items;
                    rows.Clear();
                    list.Clear();
                    foreach (ViewerItemCatalog.Entry entry in _bench.Catalog.All)
                    {
                        if (entry.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 || (only != null && !only.Contains(entry.Prefab)))
                        {
                            continue;
                        }

                        GameObject prefab = entry.Prefab;
                        VisualElement row = El(list.contentContainer, "ih-row", "ih-hue-pickup");
                        El(row, "ih-row__stripe", "ih-tint-bg");
                        Txt(row, entry.Name, "ih-row__name");
                        row.AddManipulator(new Clickable(() =>
                        {
                            Stage.Item.Prefab = prefab;
                            Stage.Play();
                        }));
                        rows.Add((row, prefab));
                    }
                }

                GameObject picked = Stage.Item.Prefab;
                foreach ((VisualElement row, GameObject prefab) in rows)
                {
                    row.EnableInClassList("is-selected", prefab == picked);
                }
            });
        }

        // The inspector ----------------------------------------------------------------------------------------------------

        /// <summary>The inspector's pages: the key under the playhead, the clip as a whole, and the action's own settings.</summary>
        private enum InspectorTab
        {
            Key,
            Clip,
            Action,
        }

        private InspectorTab _tab = InspectorTab.Key;

        /// <summary>
        /// What the picked action is (its name, whether a clip or the baked take plays, keys, length, unsaved), one line on the key
        /// under the playhead, and three tabs: KEY edits that key, CLIP the clip's arms and timing, ACTION the stance, the punch's
        /// numbers and the target.
        /// </summary>
        public void BuildInspector(VisualElement parent)
        {
            VisualElement plate = El(parent, "ih-plate", "ih-editor");
            BuildHeader(plate);
            BuildState(plate);

            VisualElement tabs = El(plate, "ih-tabs");
            Tab(tabs, "KEY", InspectorTab.Key, "ih-hue-keys", () => false);
            Tab(tabs, "CLIP", InspectorTab.Clip, "ih-hue-timing", () => Stage.Editor.Edits.Dirty);
            Tab(tabs, "ACTION", InspectorTab.Action, "ih-hue-punch", () => false);

            ScrollView scroll = new(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("ih-scroll");
            plate.Add(scroll);
            VisualElement body = El(scroll.contentContainer, "ih-body");
            VisualElement keyPage = El(body);
            BuildKeyPage(keyPage);
            VisualElement clipPage = El(body);
            BuildClipPage(clipPage);
            BuildTiming(clipPage);
            VisualElement actionPage = El(body);
            BuildStance(actionPage);
            BuildPunch(actionPage);
            BuildTarget(actionPage);
            _refreshers.Add(() =>
            {
                SetShown(keyPage, _tab == InspectorTab.Key);
                SetShown(clipPage, _tab == InspectorTab.Clip);
                SetShown(actionPage, _tab == InspectorTab.Action);
            });
        }

        /// <summary>The action's name in its colour, and tags: clip or take, keys, length, unsaved.</summary>
        private void BuildHeader(VisualElement plate)
        {
            VisualElement head = El(plate, "ih-title-row");
            Label name = Txt(head, string.Empty, "ih-name", "ih-tint-text");
            string nameHue = null;
            VisualElement tags = El(plate, "ih-tags");
            Label source = Txt(tags, "BAKED TAKE", "ih-tag", "ih-tag--info");
            Label keys = Txt(tags, string.Empty, "ih-tag", "ih-hue-keys");
            Label length = Txt(tags, string.Empty, "ih-tag", "ih-hue-timing");
            Label unsaved = Txt(tags, "UNSAVED", "ih-tag", "ih-hue-strike");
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
                SetText(source, clip != null ? "CLIP" : "BAKED TAKE");
                source.EnableInClassList("ih-hue-saved", clip != null);
                SetText(keys, clip != null ? $"{Stage.Editor.EditArm.Tracks.Count} TRACKS" : action != null ? $"{action.Keys.Count} KEYS"
                    : Stage.Selected.Kind == ViewerBasicActionKind.Point ? "IN CODE" : "NOT IN THE LIBRARY");
                SetText(length, action != null ? $"{action.Length:0.00} S" : string.Empty);
                SetShown(source, action != null);
                SetShown(length, action != null);
                SetShown(unsaved, Stage.Editor.Edits.Dirty);
            });
        }

        /// <summary>One line on the key under the playhead (or why there is none), and CONVERT while the take plays.</summary>
        private void BuildState(VisualElement plate)
        {
            ViewerClipEditor editor = Stage.Editor;
            Label line = Txt(plate, string.Empty, "ih-act-line", "ih-act-state", "ih-hue-keys");
            // Without a clip: make one from the take, or from a clip copied off another action.
            VisualElement start = El(plate, "ih-actions", "ih-act-convert");
            Label convert = Btn(start, "CONVERT THE TAKE", editor.Convert, "ih-btn--wide", "ih-btn--primary");
            Label paste = Btn(start, string.Empty, editor.PasteClip, "ih-btn--wide", "ih-hue-saved");
            _refreshers.Add(() =>
            {
                ActionClip clip = editor.Clip;
                int key = editor.SelectedKey;
                SetShown(start, clip == null && Stage.Source != null);
                SetText(convert, Stage.Selected.MadeFromHold ? "MAKE THE CLIP" : "CONVERT THE TAKE");
                SetShown(paste, editor.ClipCopyFrom != null);
                SetText(paste, "PASTE " + editor.ClipCopyFrom);
                ActionClipTrack track = editor.EditTrack;
                string channel = editor.Channel.ToString().ToUpperInvariant();
                SetText(line, Stage.Selected.Kind == ViewerBasicActionKind.Point ? "POSED IN CODE  ·  NO KEYS"
                    : clip == null ? "THE BAKED TAKE PLAYS"
                    : Stage.Playing ? "PLAYING  ·  SPACE HOLDS"
                    : key >= 0 ? $"{channel} KEY {key + 1} / {track.Keys.Count}  ·  {track.Keys[key].Time:0.000} S"
                    : $"NO {channel} KEY HERE  ·  K ADDS ONE");
            });
        }

        private void Tab(VisualElement tabs, string label, InspectorTab tab, string hue, Func<bool> dirty)
        {
            VisualElement item = El(tabs, "ih-tab", hue);
            Txt(item, label, "ih-tab__label");
            VisualElement dot = El(item, "ih-tab__dirty");
            item.AddManipulator(new Clickable(() => _tab = tab));
            _refreshers.Add(() =>
            {
                item.EnableInClassList("is-on", _tab == tab);
                dot.EnableInClassList("is-on", dirty());
            });
        }

        /// <summary>
        /// The KEY tab: the part the gizmo takes (<see cref="ViewerActionBar.BuildPicker"/>), and at the held playhead the hand's
        /// preset, the whole pose's copy and paste, back to the take and onto the target. Each keys the tracks it changes there
        /// (<see cref="ViewerClipPose"/>). How keys ease on to their next is set on the timeline (<see cref="ViewerActionCurveLane"/>).
        /// </summary>
        private void BuildKeyPage(VisualElement page)
        {
            ViewerClipEditor editor = Stage.Editor;
            ViewerClipKeyTools tools = editor.Tools;
            Label none = Txt(page, "CONVERT THE TAKE TO EDIT ITS KEYS", "ih-empty");
            VisualElement edit = El(page);
            _bar.BuildPicker(edit);

            VisualElement key = El(edit, "ih-key-tools");
            Txt(key, "HAND", "ih-cap", "ih-cap--field", "ih-hue-shove");
            VisualElement presets = El(key, "ih-actions");
            for (int i = 0; i < PresetLabels.Length; i++)
            {
                ViewerHandPreset preset = (ViewerHandPreset)i;
                Btn(presets, PresetLabels[i], () => tools.ApplyPreset(preset), "ih-btn--wide", "ih-hue-shove");
            }

            ViewerOpenSlider open = new(editor);
            open.Build(key);
            _refreshers.Add(open.Refresh);
            // The fingers' shape onto another key (mirrored onto the other arm's).
            VisualElement hand = El(key, "ih-actions");
            Btn(hand, "COPY HAND", tools.CopyHand, "ih-btn--wide", "ih-hue-shove");
            Label pasteHand = Btn(hand, "PASTE HAND", tools.PasteHand, "ih-btn--wide", "ih-hue-shove");

            Txt(key, "POSE", "ih-cap", "ih-cap--field", "ih-hue-keys");
            VisualElement row = El(key, "ih-actions");
            Btn(row, "COPY", tools.Copy, "ih-btn--wide", "ih-hue-keys");
            Label paste = Btn(row, "PASTE", tools.Paste, "ih-btn--wide", "ih-hue-keys");
            Btn(row, "RESET", tools.ResetToTake, "ih-btn--wide", "ih-hue-revert");
            Btn(row, "SNAP", tools.SnapToTarget, "ih-btn--wide", "ih-hue-target");
            _refreshers.Add(() =>
            {
                bool has = editor.Clip != null;
                SetShown(none, !has);
                SetShown(edit, has);
                key.EnableInClassList("is-off", editor.Pose == null);
                paste.EnableInClassList("is-off", !tools.HasCopy);
                pasteHand.EnableInClassList("is-off", !tools.HasHandCopy);
            });
        }

        /// <summary>The CLIP tab's head: back to the take, and the other hand's arm added or dropped.</summary>
        private void BuildClipPage(VisualElement page)
        {
            ViewerClipEditor editor = Stage.Editor;
            VisualElement row = El(page, "ih-actions");
            // A drink has no take to go back to: it is made again from the item's hold.
            Label take = Btn(row, "USE TAKE", () =>
            {
                if (Stage.Selected.MadeFromHold)
                {
                    editor.Convert();
                }
                else
                {
                    editor.UseTake();
                }
            }, "ih-btn--wide", "ih-hue-revert");
            Label other = Btn(row, "ADD OTHER ARM", editor.ToggleOtherArm, "ih-btn--wide", "ih-hue-stance");
            // The whole clip, onto another action (CTRL+SHIFT+C, CTRL+SHIFT+V).
            VisualElement copyRow = El(page, "ih-actions");
            Btn(copyRow, "COPY CLIP", editor.CopyClip, "ih-btn--wide", "ih-hue-keys");
            Label paste = Btn(copyRow, "PASTE", editor.PasteClip, "ih-btn--wide", "ih-hue-saved");
            _refreshers.Add(() =>
            {
                ActionClip clip = editor.Clip;
                SetShown(row, clip != null);
                SetText(other, clip != null && clip.Arms.Count > 1 ? "DROP OTHER ARM" : "ADD OTHER ARM");
                SetText(take, Stage.Selected.MadeFromHold ? "REMAKE FROM HOLD" : "USE TAKE");
                take.EnableInClassList("is-off", clip == null);
                // Without a clip the state line above offers the paste.
                SetShown(copyRow, clip != null);
                SetText(paste, editor.ClipCopyFrom != null ? "PASTE " + editor.ClipCopyFrom : "PASTE");
                paste.EnableInClassList("is-off", editor.ClipCopyFrom == null);
            });
        }

        /// <summary>What the body stands in: the game's idle, or the old fists guard.</summary>
        private void BuildStance(VisualElement body)
        {
            Txt(body, "STANCE", "ih-cap", "ih-cap--field", "ih-hue-stance");
            _ui.Segmented(body, StanceLabels, () => (int)Stage.Stance, index => Stage.Stance = (ViewerActionStance)index,
                new[] { "ih-hue-stance", "ih-hue-guard" });
        }

        /// <summary>
        /// The action's timing, each line in its colour on the timeline: the take's, read-only, or the clip's, its length and blends
        /// typed here and its marks dragged on the timeline.
        /// </summary>
        private void BuildTiming(VisualElement body)
        {
            Txt(body, "TIMING", "ih-cap", "ih-cap--field", "ih-hue-timing");
            VisualElement lines = El(body);
            ViewerClipTiming timing = Stage.Editor.Timing;
            VisualElement clipTiming = El(body);
            // Each scrubbed by its caption, a scrub one clip edit (Esc puts it back).
            ViewerScrubEdit scrub = ViewerScrubEdit.Clip(Stage.Editor.Edits);
            Setting(clipTiming, "LENGTH (S)", () => timing.Length, timing.SetLength, "0.000", scrub);
            Setting(clipTiming, "BLEND IN (S)", () => timing.BlendIn, timing.SetBlendIn, "0.00", scrub);
            Setting(clipTiming, "BLEND OUT FROM (S)", () => timing.BlendOutStart, timing.SetBlendOutStart, "0.000", scrub);
            Setting(clipTiming, "BLEND OUT OVER (S)", () => timing.BlendOut, timing.SetBlendOut, "0.00", scrub);
            _refreshers.Add(() => SetShown(clipTiming, Stage.Editor.Clip != null && Stage.Editor.Clip.HasTiming));

            // The speed curve: how long the clip takes through it, and back to its own speed.
            VisualElement curve = El(body, "ih-row-head");
            Label curveText = Txt(curve, string.Empty, "ih-act-line", "ih-hue-curve");
            Spacer(curve);
            Label flat = Btn(curve, "FLAT", () =>
            {
                ActionClip clip = Stage.Editor.Clip;
                if (clip != null && clip.Speed.Count > 0)
                {
                    Stage.Editor.Edits.Change("a flat speed", clip.ClearSpeed);
                }
            }, "ih-btn--small", "ih-hue-revert");
            _refreshers.Add(() =>
            {
                ActionClip clip = Stage.Editor.Clip;
                HumanoidAction action = Stage.Source;
                SetShown(curve, clip != null && action != null);
                if (clip == null || action == null)
                {
                    return;
                }

                int points = clip.Speed.Count;
                SetText(curveText, points == 0
                    ? "SPEED CURVE  FLAT  ·  PLAYS IN " + $"{action.Length:0.00} S"
                    : $"SPEED CURVE  {points} POINT{(points == 1 ? string.Empty : "S")}  ·  PLAYS IN {clip.PlayedLength(action.Length):0.00} S");
                flat.EnableInClassList("is-off", points == 0);
            });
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
                    Txt(lines, Stage.Selected.Kind == ViewerBasicActionKind.Point
                        ? "THE POINT HAS NO TIMELINE: PLAY RAISES IT, HOLD KEEPS IT UP"
                        : "THE BODY'S ACTION LIBRARY HAS NO " + Stage.Selected.ActionName.ToUpperInvariant(), "ih-act-line", "ih-hue-strike");
                    return;
                }

                foreach (ActionMark mark in action.Marks)
                {
                    int frame = Mathf.RoundToInt(mark.Time / ViewerActionStage.FrameSeconds);
                    Txt(lines, $"{mark.Name.ToUpperInvariant()}  {mark.Time:0.000} S  F {frame}", "ih-act-line", ViewerActionTimeline.MarkHue(mark.Name));
                }

                if (Stage.Editor.Clip == null || !Stage.Editor.Clip.HasTiming)
                {
                    Txt(lines, $"BLEND IN  {action.BlendInSeconds:0.00} S", "ih-act-line", "ih-hue-blendin");
                    Txt(lines, $"BLEND OUT  FROM {action.BlendOutStart:0.000} S  OVER {action.BlendOutSeconds:0.00} S", "ih-act-line", "ih-hue-blendout");
                }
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

            // They are every body's settings, not this clip's: they have their own save.
            ViewerWorkbench bench = Stage.Bench;
            ViewerBodySettings settings = bench.Viewer.BodySettings;
            VisualElement row = El(section, "ih-actions");
            Label revert = Btn(row, "REVERT SETTINGS", () =>
            {
                settings.Revert();
                bench.Say("Reverted the body settings to what is saved.", ViewerStatusKind.Info);
            }, "ih-btn--wide", "ih-hue-revert");
            Label save = Btn(row, "SAVE SETTINGS", () =>
            {
                settings.SaveAll();
                bench.Say("Saved the body settings.", ViewerStatusKind.Ok);
            }, "ih-btn--wide", "ih-btn--primary");
            _refreshers.Add(() =>
            {
                bool dirty = Stage.Selected.Kind == ViewerBasicActionKind.Punch && settings.Dirty;
                revert.EnableInClassList("is-off", !dirty);
                save.EnableInClassList("is-off", !dirty);
            });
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
            // Off, playing shows the keys, as a held frame always does. On, playing carries the arm onto the target as a round
            // would, so it then differs from the held frames.
            VisualElement row = El(body, "ih-actions");
            Label pull = Btn(row, "PLAY ONTO THE TARGET", () => Stage.TargetPull = !Stage.TargetPull, "ih-btn--wide", "ih-btn--toggle", "ih-hue-target");
            // Zones are a person's; the pull is a punch's or a reach's.
            _refreshers.Add(() =>
            {
                SetShown(zones, Stage.Selected.OnPerson);
                SetShown(row, Stage.Selected.Kind is ViewerBasicActionKind.Punch or ViewerBasicActionKind.Shove or ViewerBasicActionKind.Interact);
                pull.EnableInClassList("is-on", Stage.TargetPull);
            });
        }

        /// <summary>A number with its caption, which scrubs it when dragged sideways; <paramref name="edit"/> is the scrub's undo (none: no step).</summary>
        private void Setting(VisualElement parent, string label, Func<float> get, Action<float> set, string format, ViewerScrubEdit edit = null)
        {
            VisualElement row = El(parent, "ih-act-setting");
            Label caption = Txt(row, label, "ih-act-setting__label");
            _ui.Number(row, string.Empty, "ih-act-num", get, set, format, caption, edit);
        }

        /// <summary>The settings asset's body tunables: the instance the bodies read, so a change shows at once.</summary>
        private ProceduralBodySettings BodySettings => Stage.Bench.Viewer.BodySettings.Body;

        // The timeline -----------------------------------------------------------------------------------------------------

        public void BuildDock(VisualElement dock) => _timeline.Build(dock);

        internal static void SetText(Label label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }
    }
}
