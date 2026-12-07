#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;
using SS3D.Utils;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// The baker's per-item camera section (<see cref="ItemIconCamera"/>): a starting view, snapped orbit, tilt and roll,
    /// lens, zoom and move, auto-framing, and copy / paste of the whole camera. Edits land on the focused item's working
    /// copy (<see cref="ItemIconDraft"/>), which the window saves into the prefab after a pause, so the game's HUD icon
    /// follows; each edit is undoable here (a paste to several items as one step).
    /// </summary>
    internal sealed class ItemIconCameraPanel
    {
        private const string GlyphRoot = "Assets/Art/Icons/map-editor/";

        private static readonly string[] StepLabels = { "90°", "45°", "15°", "5°" };
        private static readonly float[] Steps = { 90f, 45f, 15f, 5f };
        private static readonly string[] ViewLabels = { "FRONT", "RIGHT", "LEFT", "BACK" };
        private static readonly string[] LensLabels = { "ORTHO", "20°", "35°", "50°" };
        private static readonly string[] KeepLabels = { "OFF", "CENTRE", "FIT" };

        private readonly IItemIconHost _host;
        private readonly ItemIconBakerState _state;
        private readonly Stack<UndoStep> _undo = new();
        private ItemIconPose? _copied;

        public ItemIconCameraPanel(IItemIconHost host, ItemIconBakerState state)
        {
            _host = host;
            _state = state;
        }

        private float Step => Steps[Mathf.Clamp(_state.StepIndex, 0, Steps.Length - 1)];

        /// <summary>Adds the section for <paramref name="item"/> (the focused prefab) to <paramref name="detail"/>.</summary>
        public void Build(VisualElement detail, Item item, bool unsaved)
        {
            VisualElement heading = ItemIconBakerUi.Section("Camera · this item");
            Label saved = ItemIconBakerUi.Chip(unsaved ? "Saving…" : "In the prefab", !unsaved);
            saved.tooltip = unsaved
                ? $"Changed: written to the prefab {ItemIconDraft.SaveDelay:0.#} s after your last change, or when you switch item."
                : "Saved in the prefab: the game's HUD icon follows it.";
            heading.Add(saved);
            detail.Add(heading);
            if (_host.WornPreview)
            {
                // The game renders the worn form at the rest pose with the plain fit, so the camera can't show here.
                detail.Add(ItemIconBakerUi.Label("The worn icon keeps the rest pose and the plain fit. Switch to FOLDED to edit the camera.",
                    "icon-baker__note"));
                return;
            }

            string reason = ItemPoseEdit.WhyNotEditable(item, ItemPose.Icon);

            detail.Add(ItemIconBakerUi.Row("View", ItemIconBakerUi.Segments(ViewLabels, -1, pick =>
            {
                ItemIconView view = (ItemIconView)pick;
                EditPose($"{ViewLabels[pick].ToLowerInvariant()} view", edited => ItemIconCamera.ApplyView(edited, view));
            }, new[]
            {
                "Start from the rest pose with its front (+Z) toward the camera.",
                "Start from the rest pose with its right side (+X) toward the camera.",
                "Start from the rest pose with its left side (-X) toward the camera.",
                "Start from the rest pose with its back (-Z) toward the camera.",
            })));

            detail.Add(ItemIconBakerUi.Row("Step", ItemIconBakerUi.Segments(StepLabels, _state.StepIndex, pick =>
            {
                _state.StepIndex = pick;
                _host.RefreshDetail(false);
            })));

            float step = Step;
            VisualElement turns = ItemIconBakerUi.Element("icon-baker__row");
            turns.Add(Glyph("chevronUp.svg", -90f, $"Orbit the camera {step:0}° to the left.",
                () => EditPose($"orbit left {step:0}°", edited => ItemIconCamera.Orbit(edited, -step))));
            turns.Add(Glyph("chevronUp.svg", 90f, $"Orbit the camera {step:0}° to the right.",
                () => EditPose($"orbit right {step:0}°", edited => ItemIconCamera.Orbit(edited, step))));
            turns.Add(ItemIconBakerUi.Label("TILT", "icon-baker__inline-label"));
            turns.Add(Glyph("chevronUp.svg", 0f, $"Raise the camera {step:0}°: more of the top shows.",
                () => EditPose($"tilt up {step:0}°", edited => ItemIconCamera.Tilt(edited, step))));
            turns.Add(Glyph("chevronDown.svg", 0f, $"Lower the camera {step:0}°.",
                () => EditPose($"tilt down {step:0}°", edited => ItemIconCamera.Tilt(edited, -step))));
            turns.Add(ItemIconBakerUi.Label("ROLL", "icon-baker__inline-label"));
            turns.Add(Glyph("rotateLeft.svg", 0f, $"Roll the picture {step:0}° anticlockwise.",
                () => EditPose($"roll left {step:0}°", edited => ItemIconCamera.Roll(edited, -step))));
            turns.Add(Glyph("rotateRight.svg", 0f, $"Roll the picture {step:0}° clockwise.",
                () => EditPose($"roll right {step:0}°", edited => ItemIconCamera.Roll(edited, step))));
            turns.SetEnabled(reason == null);
            detail.Add(ItemIconBakerUi.Row("Orbit", turns));

            IconFrame frame = ItemIconCamera.Framing(item);
            float zoom = frame.Zoom;
            Vector2 offset = frame.Offset;
            int lens = Mathf.Max(0, Array.FindIndex(ItemIconCamera.Lenses, l => Mathf.Approximately(l, frame.FieldOfView)));
            detail.Add(ItemIconBakerUi.Row("Lens", ItemIconBakerUi.Segments(LensLabels, lens, pick =>
                EditPose(pick == 0 ? "orthographic lens" : $"{LensLabels[pick]} lens",
                    edited => ItemIconCamera.SetFraming(edited, ItemIconCamera.Framing(edited).WithFieldOfView(ItemIconCamera.Lenses[pick]))),
                new[]
                {
                    "Orthographic, as the default icons: no perspective.",
                    "A long lens: a little perspective.",
                    "A normal lens.",
                    "A wide lens: strong perspective.",
                })));

            VisualElement zoomRow = ItemIconBakerUi.Element("icon-baker__row");
            zoomRow.Add(ItemIconBakerUi.Button("−", () => ZoomTo(ItemIconCamera.StepZoom(zoom, -1)), "Zoom out one step (about 6 %).",
                "icon-baker__button--icon"));
            IntegerField percent = new() { value = Mathf.RoundToInt(zoom * 100f), isDelayed = true, tooltip = "Type an exact zoom, in %." };
            percent.AddToClassList("icon-baker__zoom-field");
            percent.RegisterValueChangedCallback(evt =>
                ZoomTo(Mathf.Clamp(evt.newValue / 100f, IconFraming.MinZoom, IconFraming.MaxZoom)));
            zoomRow.Add(percent);
            zoomRow.Add(ItemIconBakerUi.Label("%", "icon-baker__inline-label"));
            zoomRow.Add(ItemIconBakerUi.Button("+", () => ZoomTo(ItemIconCamera.StepZoom(zoom, 1)), "Zoom in one step (about 6 %).",
                "icon-baker__button--icon"));
            Button actual = ItemIconBakerUi.Button("100%", () => ZoomTo(1f), "Back to 100 %: the item's bounds fill the icon.");
            actual.SetEnabled(!Mathf.Approximately(zoom, 1f));
            actual.style.marginLeft = 6;
            zoomRow.Add(actual);
            detail.Add(ItemIconBakerUi.Row("Zoom", zoomRow));

            float nudge = ItemIconCamera.NudgeStep;
            VisualElement moveRow = ItemIconBakerUi.Element("icon-baker__row");
            moveRow.Add(Glyph("chevronUp.svg", -90f, "Move the item left.", () => MoveBy(new Vector2(-nudge, 0f), "move left")));
            moveRow.Add(Glyph("chevronUp.svg", 0f, "Move the item up.", () => MoveBy(new Vector2(0f, nudge), "move up")));
            moveRow.Add(Glyph("chevronDown.svg", 0f, "Move the item down.", () => MoveBy(new Vector2(0f, -nudge), "move down")));
            moveRow.Add(Glyph("chevronUp.svg", 90f, "Move the item right.", () => MoveBy(new Vector2(nudge, 0f), "move right")));
            detail.Add(ItemIconBakerUi.Row("Move", moveRow));

            VisualElement autoRow = ItemIconBakerUi.Element("icon-baker__row");
            autoRow.Add(ItemIconBakerUi.Button("CENTRE", () => AutoFrame(false),
                "Centre what the icon shows (its silhouette, not its bounds); the zoom stays."));
            autoRow.Add(ItemIconBakerUi.Button("FIT", () => AutoFrame(true),
                $"Centre the silhouette and zoom until it fills {Mathf.RoundToInt(ItemIconAutoFrame.Fill * 100f)} % of the icon.",
                "icon-baker__button--primary"));
            detail.Add(ItemIconBakerUi.Row("Auto", autoRow));
            detail.Add(ItemIconBakerUi.Row("Keep", ItemIconBakerUi.Segments(KeepLabels, _state.KeepFramed, pick =>
            {
                _state.KeepFramed = pick;
                _host.RefreshDetail(false);
            }, new[]
            {
                "Turns and lens changes leave the zoom and offset alone: the item can swing out of frame.",
                "After each turn or lens change, re-centre the silhouette; the zoom stays.",
                "After each turn or lens change, re-centre and re-fit the silhouette: the item turns in place.",
            })));

            Vector3 euler = ItemPoseEdit.CleanEuler(ItemPoseEdit.Current(item, ItemPose.Icon));
            VisualElement readout = ItemIconBakerUi.Element("icon-baker__row");
            readout.Add(ItemIconBakerUi.Label(
                $"({euler.x:0.#}, {euler.y:0.#}, {euler.z:0.#})  ·  {Mathf.RoundToInt(zoom * 100f)}%  ·  "
                + $"{Signed(offset.x)}, {Signed(offset.y)}  ·  {LensLabels[lens]}", "icon-baker__value"));
            readout.style.flexWrap = Wrap.Wrap;
            Label chip = item.OverridesIconRotation ? ItemIconBakerUi.Chip("Rotated", true) : ItemIconBakerUi.Chip("Rest");
            chip.tooltip = item.OverridesIconRotation ? "The icon has its own rotation." : "The icon follows the rest (floor) pose.";
            readout.Add(chip);
            detail.Add(readout);

            VisualElement actions = ItemIconBakerUi.Element("icon-baker__row");
            Button followRest = ItemIconBakerUi.Button("FOLLOW REST", () => EditPose("follow rest", ItemPoseEdit.FollowRest),
                "Drop the rotation override: the icon renders the item at its floor rest pose again.");
            followRest.SetEnabled(reason == null && item.OverridesIconRotation);
            actions.Add(followRest);
            Button resetAll = ItemIconBakerUi.Button("RESET ALL", ResetCamera, "Follow the rest pose, 100 %, centred on the bounds, orthographic.");
            resetAll.SetEnabled(item.OverridesIconRotation || !frame.IsDefault);
            actions.Add(resetAll);
            Button undo = ItemIconBakerUi.Button($"UNDO · {_undo.Count}", UndoLast,
                _undo.Count > 0 ? "Undo " + _undo.Peek().Label : "Nothing to undo.");
            undo.SetEnabled(_undo.Count > 0);
            actions.Add(undo);
            detail.Add(actions);

            ItemIconPose? clipboard = Clipboard();
            VisualElement poseRow = ItemIconBakerUi.Element("icon-baker__row");
            poseRow.Add(ItemIconBakerUi.Button("COPY", Copy, "Copy this item's icon camera: rotation, lens, zoom and position."));
            Button paste = ItemIconBakerUi.Button("PASTE", () => Paste(clipboard), clipboard != null
                ? $"Give this item the camera copied from {clipboard.Value.Source}."
                : "Copy an item's camera first.");
            paste.SetEnabled(clipboard != null && reason == null);
            poseRow.Add(paste);
            int marked = _host.Marked().Count;
            Button pasteMarked = ItemIconBakerUi.Button($"PASTE → MARKED · {marked}", () => PasteMarked(clipboard),
                "Give every marked item (Ctrl / Shift + click in the grid) the copied camera, as one undo step.");
            pasteMarked.SetEnabled(clipboard != null && marked > 0);
            poseRow.Add(pasteMarked);
            detail.Add(ItemIconBakerUi.Row("Pose", poseRow));

            detail.Add(ItemIconBakerUi.Label(
                reason ?? "Changes are saved into the prefab a moment after you stop, and the game's HUD icon follows them "
                + "(FishNet may rewrite the PrefabId: commit that too). Drag the preview to move, scroll it to zoom.", "icon-baker__note"));
        }

        private static string Signed(float share) => (share >= 0f ? "+" : "−") + Mathf.RoundToInt(Mathf.Abs(share) * 100f) + "%";

        private static Button Glyph(string file, float rotation, string tooltip, Action onClick)
        {
            Button button = ItemIconBakerUi.GlyphButton(null, AssetDatabase.LoadAssetAtPath<VectorImage>(GlyphRoot + file), onClick, tooltip);
            if (rotation != 0f)
            {
                button.Q(className: "icon-baker__button-glyph").style.rotate = new Rotate(rotation);
            }

            return button;
        }

        // ── Edits ────────────────────────────────────────────────────────────

        /// <summary>
        /// Zoom the focused item about <paramref name="anchor"/> (icon widths from the icon's centre; the buttons use the
        /// centre, the wheel the cursor), so what is there stays there.
        /// </summary>
        public void ZoomTo(float zoom, Vector2 anchor = default)
        {
            Item item = FocusedItem();
            if (item == null)
            {
                return;
            }

            EditFraming($"zoom {Mathf.RoundToInt(zoom * 100f)}%", ItemIconCamera.ZoomAbout(ItemIconCamera.Framing(item), zoom, anchor));
        }

        public void MoveBy(Vector2 delta, string label)
        {
            Item item = FocusedItem();
            if (item == null)
            {
                return;
            }

            IconFrame frame = ItemIconCamera.Framing(item);
            EditFraming(label, frame.WithOffset(ItemIconCamera.SnapOffset(frame.Offset + delta)));
        }

        /// <summary>
        /// Centre the focused item's silhouette (<see cref="ItemIconAutoFrame"/>); with <paramref name="fit"/>, zoom it to
        /// fill the icon too.
        /// </summary>
        private void AutoFrame(bool fit)
        {
            Item item = FocusedItem();
            if (item == null)
            {
                return;
            }

            IconFrame? solved = ItemIconAutoFrame.Solve(item, _host.WornPreview, fit, ItemIconCamera.Framing(item));
            if (solved == null)
            {
                _host.SetStatus("Nothing shows in the icon to centre.", "warn");
                return;
            }

            EditFraming(fit ? "auto fit" : "auto centre", solved.Value);
        }

        /// <summary>Set the focused prefab's framing; undo puts back its framing exactly as it was.</summary>
        private void EditFraming(string label, IconFrame frame)
        {
            ItemIconCamera.FramingSnapshot before = default;
            Commit(label, item =>
            {
                before = ItemIconCamera.CaptureFraming(item);
                ItemIconCamera.SetFraming(item, frame);
            }, item => ItemIconCamera.RestoreFraming(item, before));
        }

        /// <summary>
        /// Edit the focused prefab's Icon pose or lens, then keep the silhouette framed as KEEP says, in one step; undo
        /// puts back the pose and the framing from just before.
        /// </summary>
        private void EditPose(string label, Action<Item> edit)
        {
            ItemPoseEdit.Snapshot pose = default;
            ItemIconCamera.FramingSnapshot framing = default;
            Commit(label, item =>
            {
                pose = ItemPoseEdit.Capture(item, ItemPose.Icon);
                framing = ItemIconCamera.CaptureFraming(item);
                edit(item);
                KeepFramed(item);
            }, item =>
            {
                ItemPoseEdit.Restore(item, pose);
                ItemIconCamera.RestoreFraming(item, framing);
            });
        }

        /// <summary>Re-centres (KEEP CENTRE) or re-fits (KEEP FIT) the silhouette of the item being edited.</summary>
        private void KeepFramed(Item item)
        {
            if (_state.KeepFramed <= 0)
            {
                return;
            }

            IconFrame? solved = ItemIconAutoFrame.Solve(item, _host.WornPreview, _state.KeepFramed == 2, ItemIconCamera.Framing(item));
            if (solved != null)
            {
                ItemIconCamera.SetFraming(item, solved.Value);
            }
        }

        private void ResetCamera()
        {
            ItemPoseEdit.Snapshot pose = default;
            ItemIconCamera.FramingSnapshot framing = default;
            Commit("reset camera", item =>
            {
                pose = ItemPoseEdit.Capture(item, ItemPose.Icon);
                framing = ItemIconCamera.CaptureFraming(item);
                ItemPoseEdit.FollowRest(item);
                ItemIconCamera.SetFraming(item, IconFrame.Default);
            }, item =>
            {
                ItemPoseEdit.Restore(item, pose);
                ItemIconCamera.RestoreFraming(item, framing);
            });
        }

        /// <summary>Runs <paramref name="edit"/> on the focused item's working copy, keeping <paramref name="undo"/>.</summary>
        private void Commit(string label, Action<Item> edit, Action<Item> undo)
        {
            Item draft = _host.Subject;
            if (draft == null)
            {
                return;
            }

            edit(draft);
            _undo.Push(new UndoStep(label, (_host.FocusedPath, undo)));
            _host.SetStatus($"{Capitalised(label)} on {draft.name}.", null);
            _host.DraftChanged();
        }

        private void Copy()
        {
            Item draft = _host.Subject;
            if (draft == null)
            {
                return;
            }

            _copied = ItemIconPose.Of(draft);
            EditorGUIUtility.systemCopyBuffer = _copied.Value.ToClipboard();
            _host.SetStatus($"Copied {draft.name}'s icon camera.", "ok");
            _host.RefreshDetail(false);
        }

        /// <summary>The copied pose: the system clipboard's if it holds one (another window or session), else this panel's.</summary>
        private ItemIconPose? Clipboard() =>
            ItemIconPose.TryParse(EditorGUIUtility.systemCopyBuffer, out ItemIconPose pose) ? pose : _copied;

        private void Paste(ItemIconPose? pose)
        {
            if (pose == null)
            {
                return;
            }

            ItemIconPose before = default;
            Commit($"paste from {pose.Value.Source}", item =>
            {
                before = ItemIconPose.Of(item);
                pose.Value.ApplyTo(item);
            }, item => before.ApplyTo(item));
        }

        /// <summary>Pastes onto every marked item: the focused one's working copy, the others' prefabs directly.</summary>
        private void PasteMarked(ItemIconPose? pose)
        {
            List<ItemIconEntry> marked = _host.Marked();
            if (pose == null || marked.Count == 0)
            {
                return;
            }

            UndoStep step = new($"paste from {pose.Value.Source} to {marked.Count} items");
            int failed = 0;
            try
            {
                for (int i = 0; i < marked.Count; i++)
                {
                    string path = marked[i].Path;
                    EditorUtility.DisplayProgressBar("Paste icon camera", marked[i].Name, i / (float)marked.Count);
                    if (path == _host.FocusedPath && _host.Subject != null)
                    {
                        ItemIconPose draftBefore = ItemIconPose.Of(_host.Subject);
                        pose.Value.ApplyTo(_host.Subject);
                        step.Changes.Add((path, item => draftBefore.ApplyTo(item)));
                        continue;
                    }

                    ItemIconPose prefabBefore = default;
                    if (ItemPoseEdit.EditPrefab(path, item =>
                        {
                            prefabBefore = ItemIconPose.Of(item);
                            pose.Value.ApplyTo(item);
                        }, out _))
                    {
                        ItemIconPose captured = prefabBefore;
                        step.Changes.Add((path, item => captured.ApplyTo(item)));
                        _host.AfterPrefabEdit(path);
                    }
                    else
                    {
                        failed++;
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            _undo.Push(step);
            _host.SetStatus($"Pasted {pose.Value.Source}'s camera onto {step.Changes.Count} item(s)"
                + (failed > 0 ? $"; {failed} could not be saved." : "."), failed > 0 ? "warn" : "ok");
            _host.DraftChanged();
        }

        private void UndoLast()
        {
            if (_undo.Count == 0)
            {
                return;
            }

            UndoStep step = _undo.Pop();
            bool draftChanged = false;
            foreach ((string path, Action<Item> undo) in step.Changes)
            {
                if (path == _host.FocusedPath && _host.Subject != null)
                {
                    undo(_host.Subject);
                    draftChanged = true;
                }
                else if (ItemPoseEdit.EditPrefab(path, undo, out string error))
                {
                    _host.AfterPrefabEdit(path);
                }
                else
                {
                    _host.SetStatus(error, "danger");
                }
            }

            _host.SetStatus($"Undid {step.Label}.", "ok");
            if (draftChanged)
            {
                _host.DraftChanged();
            }
            else
            {
                _host.RefreshDetail(false);
            }
        }

        private static string Capitalised(string text) =>
            string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);

        private Item FocusedItem() => _host.Subject;

        /// <summary>One undo: what to put back on each item it changed.</summary>
        private sealed class UndoStep
        {
            public UndoStep(string label, params (string Path, Action<Item> Undo)[] changes)
            {
                Label = label;
                Changes.AddRange(changes);
            }

            public string Label { get; }

            public List<(string Path, Action<Item> Undo)> Changes { get; } = new();
        }
    }
}
#endif
