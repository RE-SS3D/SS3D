using System;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Utilities;

namespace SS3D.Systems.Inputs
{
    /// <summary>
    /// Player keybinds (2026-10_player-settings Phase 3): the Controls tab's rows, rebinding through
    /// <see cref="KeybindRules"/>, override save/load and key capture. Rows come from a fixed list of the actions a
    /// player may see (Decisions 9–10); every other live binding is a hidden read-only row, so it is reserved.
    /// </summary>
    public sealed partial class InputSubSystem
    {
        /// <summary>Where a row's key lives: an action binding, or nothing for a chord-only row (the inspector's click).</summary>
        private readonly struct RowTarget
        {
            public readonly InputAction Action;
            public readonly int KeyIndex;
            public readonly int[] ExtraIndices;

            public RowTarget(InputAction action, int keyIndex, int[] extraIndices)
            {
                Action = action;
                KeyIndex = keyIndex;
                ExtraIndices = extraIndices;
            }
        }

        private readonly Dictionary<string, RowTarget> _rowTargets = new();

        /// <summary>Rows in Controls-tab order. A null <see cref="KeybindRow.Group"/> marks a hidden, reserved binding.</summary>
        public IReadOnlyList<KeybindRow> BuildKeybindRows()
        {
            _rowTargets.Clear();
            List<KeybindRow> rows = new();
            HashSet<InputAction> shown = new();

            void Part(string group, InputAction action, string part, string label, string hint = null)
            {
                int index = action.bindings.IndexOf(b => b.isPartOfComposite && b.name == part);
                if (index >= 0) AddRow(rows, group, label, action, index, null, false, hint);
                shown.Add(action);
            }

            void Chord(string group, InputAction action, string composite, string label)
            {
                int start = action.bindings.IndexOf(b => b.isComposite && (composite == null || b.name == composite));
                if (start < 0) return;
                int modifier = start + 1 + action.bindings.Skip(start + 1).TakeWhile(b => b.isPartOfComposite).ToList().FindIndex(b => b.name == "modifier");
                int key = start + 1 + action.bindings.Skip(start + 1).TakeWhile(b => b.isPartOfComposite).ToList().FindIndex(b => b.name == "binding");
                AddRow(rows, group, label, action, key, action.bindings[modifier].effectivePath, false);
                shown.Add(action);
            }

            void Plain(string group, InputAction action, string label, bool readOnly = false, string hint = null, string fixedText = null)
            {
                int index = action.bindings.IndexOf(b => !b.isComposite && !b.isPartOfComposite);
                if (index >= 0) AddRow(rows, group, label, action, index, null, readOnly, hint, fixedText);
                shown.Add(action);
            }

            Controls.MovementActions movement = Inputs.Movement;
            Part("Movement", movement.Movement, "up", "Move Forward");
            Part("Movement", movement.Movement, "down", "Move Back");
            Part("Movement", movement.Movement, "left", "Move Left");
            Part("Movement", movement.Movement, "right", "Move Right");
            Plain("Movement", _run, "Run", hint: "Hold");
            Plain("Movement", movement.ToggleRun, "Toggle Run");

            Controls.CameraActions camera = Inputs.Camera;
            Chord("Camera", camera.HorizontalRotation, "Left", "Rotate Left");
            Chord("Camera", camera.HorizontalRotation, "Right", "Rotate Right");
            Chord("Camera", camera.SnapLeft, null, "Snap Left");
            Chord("Camera", camera.SnapRight, null, "Snap Right");
            Plain("Camera", _alternativeSnapLeft, "Snap Left (alt)", hint: "Alternative camera controls");
            Plain("Camera", _alternativeSnapRight, "Snap Right (alt)", hint: "Alternative camera controls");
            Part("Camera", camera.VerticalRotation, "negative", "Follow Tighter");
            Part("Camera", camera.VerticalRotation, "positive", "Follow Looser");
            Part("Camera", camera.MouseRotation, "modifier", "Mouse Rotation", hint: "Hold and move the mouse");
            AddFixedRow(rows, "Camera", "Zoom", "<Mouse>/scroll", MaskOf(camera.Zoom), "Scroll wheel");
            shown.Add(camera.Zoom);
            AddFixedRow(rows, "Camera", "Rotate (gamepad)", null, MaskOf(_cameraStick), "Right stick");
            shown.Add(_cameraStick);

            Controls.HotkeysActions hotkeys = Inputs.Hotkeys;
            Plain("Hotkeys", hotkeys.SwapHands, "Swap Hands", hint: "Twice: both hands on a gun");
            Plain("Hotkeys", hotkeys.Use, "Use");
            Plain("Hotkeys", hotkeys.Drop, "Drop");
            Plain("Hotkeys", hotkeys.ToggleInternals, "Toggle Internals");
            Plain("Hotkeys", hotkeys.ToggleMagboots, "Toggle Magboots");
            Plain("Hotkeys", hotkeys.ThrowMode, "Throw Mode");
            Plain("Hotkeys", _metabolism, "Metabolism", hint: "Pee or poop on what's under the cursor");
            Plain("Hotkeys", _fallDown, "Fall Down", hint: "Again to get up");
            Plain("Hotkeys", _resist, "Resist", hint: "Struggle out of a hold or handcuffs, roll out a fire, or get up from a seat");
            Plain("Hotkeys", _quickEquip, "Quick Equip", hint: "Puts on or stows what you hold");
            Plain("Hotkeys", _quickEquipBelt, "Belt", hint: "Puts what you hold in it, or takes the last thing out");
            Plain("Hotkeys", _quickEquipBag, "Bag", hint: "Puts what you hold in it, or takes the last thing out");
            Plain("Hotkeys", _pourAmountUp, "Pour amount up", hint: "The vessel in your hand pours more");
            Plain("Hotkeys", _pourAmountDown, "Pour amount down", hint: "The vessel in your hand pours less");

            IReadOnlyList<InputAction> abilities = AbilityActions;
            for (int i = 0; i < abilities.Count; i++)
                Plain("Abilities", abilities[i], $"Ability {i + 1}");

            Controls.InteractionsActions interactions = Inputs.Interactions;
            Plain("Interactions", interactions.RunPrimary, "Interact", readOnly: true, fixedText: "Left click");
            Plain("Interactions", interactions.ViewInteractions, "Interaction Menu", readOnly: true, hint: "Hold to look at the cursor, or to aim a gun", fixedText: "Right click");
            Plain("Interactions", interactions.CancelInteraction, "Cancel Interaction");
            Plain("Interactions", _point, "Point", hint: "Moving lowers it");

            Plain("Chat", _openLocalSpeechCompose, "Local Chat");
            Plain("Chat", _voiceType, "Voice Typing", hint: "Hold");
            Plain("Chat", _emotes, "Emotes", hint: "Or type *wave in chat");
            Plain("Chat", _showOocChat, "Show OOC Chat", hint: "Hold");
            // The compose box reads Tab itself, while no other action is live: no context, so these rows reserve nothing.
            AddFixedRow(rows, "Chat", "Toggle IC Channels", "<Keyboard>/tab", 0, "Tab", "While chat is active");
            AddFixedRow(rows, "Chat", "Toggle OOC Channels", "<Keyboard>/tab", 0, "Shift+Tab", "While chat is active");

            Plain("General", _toggleIntent, "Toggle Help/Harm intent");
            Plain("General", _shove, "Shove", hint: "What is under the cursor");
            Plain("General", _detailedExamine, "Examine", hint: "Hold");
            Plain("General", _dragModifier, "Drag", hint: "Hold and click; again on a person holds them, elsewhere lets go");
            Plain("General", _openModifier, "Open Container", hint: "Hold and click");
            Plain("General", _toggleHoverHints, "Toggle Hints", hint: "Outline and name under the cursor");
            Plain("General", _toggleRoundSummary, "Round Summary");
            // No path: an administrator's chord does not reserve Ctrl or Shift for everyone.
            AddFixedRow(rows, "General", "Inspect (admin)", null, MaskOf(_toggleIntent), InspectClickInput.ChordText);
            Plain("General", Inputs.Other.ToggleMenu, "Menu", readOnly: true);
            Plain("General", _openBugReport, "Report a Bug");
            Plain("General", Inputs.Other.PrimaryClick, "Primary Click", readOnly: true, fixedText: "Left click");
            Plain("General", Inputs.Other.SecondaryClick, "Secondary Click", readOnly: true, fixedText: "Right click");

            Controls.TileCreatorActions tile = Inputs.TileCreator;
            Plain("Map Editor", tile.ToggleMenu, "Build Menu");
            Plain("Map Editor", tile.Rotate, "Rotate");
            Plain("Map Editor", tile.CycleVariant, "Next Variant", hint: "Shift + this key steps back");
            Plain("Map Editor", tile.Replace, "Replace", hint: "Hold");
            Plain("Map Editor", tile.SquareDrag, "Square Drag", hint: "Hold");
            Plain("Map Editor", tile.Place, "Place", readOnly: true, fixedText: "Left click");
            // Right click cancels a drag, or puts down the held object (ConstructionHologramManager); Delete is a tool.
            Plain("Map Editor", tile.Delete, "Cancel / Put Down", readOnly: true, fixedText: "Right click");

            // Everything else that still has a binding (console, debug toggles, hacks) is hidden but reserved.
            foreach (InputAction action in CollectAllActions().Where(a => !shown.Contains(a)))
                for (int i = 0; i < action.bindings.Count; i++)
                    if (!action.bindings[i].isComposite && !string.IsNullOrEmpty(action.bindings[i].effectivePath))
                        AddRow(rows, null, action.name, action, i, null, true);

            return rows;
        }

        /// <summary>Applies <see cref="KeybindRules.Rebind"/> to the live actions; returns the result for the notice.</summary>
        public KeybindResult Rebind(string rowId, string path)
        {
            KeybindResult result = KeybindRules.Rebind(BuildKeybindRows(), rowId, path);
            Apply(result.Changes);
            return result;
        }

        private void Apply(KeybindChange[] changes)
        {
            foreach (KeybindChange change in changes)
            {
                if (!_rowTargets.TryGetValue(change.RowId, out RowTarget target) || target.Action == null) continue;
                target.Action.ApplyBindingOverride(target.KeyIndex, change.Path);
                // One key per action (Decision 11): extra plain bindings (Square Drag's right Shift beside its left) go unbound.
                foreach (int extra in target.ExtraIndices) target.Action.ApplyBindingOverride(extra, string.Empty);
            }
        }

        public string SaveBindingOverrides() => Inputs.asset.SaveBindingOverridesAsJson();

        public string SaveSystemBindingOverrides() => _systemMap.SaveBindingOverridesAsJson();

        /// <summary>
        /// Restores overrides on a map built in code, by action name. Its bindings get new ids at every launch, and
        /// LoadBindingOverridesFromJson matches on ids only. Every rebindable action there has one binding.
        /// </summary>
        public static void RestoreOverridesByName(InputActionMap map, string json)
        {
            foreach (SavedOverride saved in JsonUtility.FromJson<SavedOverrides>(json)?.bindings ?? Array.Empty<SavedOverride>())
            {
                InputAction action = map.FindAction(saved.action.Substring(saved.action.LastIndexOf('/') + 1));
                // The Input System writes "null" for a binding whose path is not overridden.
                if (action != null && action.bindings.Count == 1 && saved.path != "null") action.ApplyBindingOverride(0, saved.path);
            }
        }

        // The Input System's own save format, whose types are internal; the names are its JSON keys.
        [Serializable]
        private sealed class SavedOverrides
        {
            public SavedOverride[] bindings;
        }

        [Serializable]
        private sealed class SavedOverride
        {
            public string action;
            public string path;
        }

        /// <summary>
        /// Restores saved overrides; overrides for actions that no longer exist are dropped (Decision 16), and a default newer than
        /// them gives way to the key the player chose.
        /// </summary>
        public void LoadBindingOverrides(string assetJson, string systemJson)
        {
            Inputs.asset.RemoveAllBindingOverrides();
            _systemMap.RemoveAllBindingOverrides();
            if (!string.IsNullOrEmpty(assetJson)) Inputs.asset.LoadBindingOverridesFromJson(assetJson);
            if (!string.IsNullOrEmpty(systemJson)) RestoreOverridesByName(_systemMap, systemJson);
            Apply(KeybindRules.YieldToRebinds(BuildKeybindRows()));
        }

        public void ResetBindingOverrides() => LoadBindingOverrides(null, null);

        /// <summary>
        /// Listens for the next keyboard key or mouse button 3–5 with every keybind masked (Escape cancels).
        /// Dispose to stop listening. Uses <see cref="InputSystem.onAnyButtonPress"/> rather than
        /// PerformInteractiveRebinding, which would fight <see cref="InputArbiter"/> over action enabled state.
        /// </summary>
        public IDisposable CaptureNextButton(Action<string> captured, Action cancelled)
        {
            KeyCapture capture = new(PushContext(InputContext.TextEntry));
            capture.Listener = InputSystem.onAnyButtonPress.Call(control =>
            {
                if (control.synthetic) return;
                string path = null;
                bool cancel = control is KeyControl { keyCode: UnityEngine.InputSystem.Key.Escape };
                if (!cancel && control is KeyControl) path = "<Keyboard>/" + control.name;
                else if (control.device is Mouse && control.name is "middleButton" or "forwardButton" or "backButton")
                    path = "<Mouse>/" + control.name;
                if (!cancel && path == null) return;

                capture.StopListening();
                // This callback runs inside the press's own event: dropping the mask now would let that same press
                // reach the action it is bound to (Escape would close the menu, B open the build menu).
                StartCoroutine(ReleaseWhenUp(capture, control));
                if (cancel) cancelled?.Invoke();
                else captured?.Invoke(path);
            });
            return capture;
        }

        private static IEnumerator ReleaseWhenUp(KeyCapture capture, InputControl control)
        {
            while (control.IsPressed()) yield return null;
            yield return null;
            capture.Dispose();
        }

        private sealed class KeyCapture : IDisposable
        {
            private IInputHandle _mask;

            public KeyCapture(IInputHandle mask) => _mask = mask;

            public IDisposable Listener;

            public void StopListening()
            {
                Listener?.Dispose();
                Listener = null;
            }

            public void Dispose()
            {
                StopListening();
                _mask?.Dispose();
                _mask = null;
            }
        }

        private void AddRow(List<KeybindRow> rows, string group, string label, InputAction action, int keyIndex, string modifier, bool readOnly,
            string hint = null, string fixedText = null)
        {
            string id = $"{action.actionMap?.name}/{action.name}/{keyIndex}";
            int[] extras = action.bindings.Select((b, i) => (b, i))
                .Where(x => x.i != keyIndex && !x.b.isComposite && !x.b.isPartOfComposite).Select(x => x.i).ToArray();
            _rowTargets[id] = new RowTarget(action, keyIndex, extras);
            InputBinding binding = action.bindings[keyIndex];
            rows.Add(new KeybindRow(id, label, group, binding.effectivePath, modifier, MaskOf(action), readOnly, binding.path, hint, fixedText));
        }

        private static void AddFixedRow(List<KeybindRow> rows, string group, string label, string path, int mask, string fixedText,
            string hint = null) =>
            rows.Add(new KeybindRow("fixed/" + label, label, group, path, null, mask, true, hint: hint, fixedText: fixedText));

        /// <summary>Bit per <see cref="InputContext"/> that enables the action: the arbiter's own notion of "active together".</summary>
        private int MaskOf(InputAction action)
        {
            int mask = 0;
            int bit = 0;
            foreach (KeyValuePair<InputContext, InputContextDefinition> context in _contexts.OrderBy(c => c.Key))
            {
                if (context.Value.Includes(action)) mask |= 1 << bit;
                bit++;
            }
            return mask;
        }
    }
}
