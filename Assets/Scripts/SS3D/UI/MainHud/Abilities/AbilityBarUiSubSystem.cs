using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Abilities;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.UI.Shell;
using SS3D.UI.Shell.Catalog;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Abilities
{
    /// <summary>
    /// Client host of the ability bar (<c>main-hud.md</c> §8a) and the ghost jump picker (<c>observer.md</c> §3), on
    /// the shell's Hud layer. Draws <see cref="AbilitySubSystem.Slots"/>, hidden while empty and while a machine screen,
    /// the map editor or the Escape menu is up (their input contexts). While the picker is open, Escape closes it
    /// instead of opening the menu. Kept out of <see cref="MainHudSubSystem"/>, which hides for ghosts.
    /// </summary>
    [ProcessScoped("UI host built once per process")]
    public sealed class AbilityBarUiSubSystem : SubSystem
    {
        private AbilityBarAssetCatalog _catalog;
        private bool _catalogFailed;
        private AbilityBarView _view;
        private GhostJumpPickerView _picker;
        private AbilitySubSystem _abilities;
        private InputSubSystem _input;
        private GhostJumpAbility _jump;
        private IInputHandle _menuKeySuppressed;
        private bool _dirty = true;

        /// <summary>The bar, once built; for automation.</summary>
        public AbilityBarView View => _view;

        /// <summary>The ghost jump picker, once built; for automation.</summary>
        public GhostJumpPickerView Picker => _picker;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            if (UnityEngine.Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                return;
            if (SubSystems.TryGet(out AbilityBarUiSubSystem _))
                return;

            GameObject host = new(nameof(AbilityBarUiSubSystem));
            SessionScope.KeepAcrossScenes(host, typeof(AbilityBarUiSubSystem));
            host.AddComponent<AbilityBarUiSubSystem>();
        }

        protected override void OnDestroyed()
        {
            if (_abilities != null)
                _abilities.AbilitiesChanged -= MarkDirty;
            if (_input != null)
                _input.ContextsChanged -= MarkDirty;
            BindJump(null);
            ReleaseMenuKey();
            _picker?.Dispose();
            _view?.Detach();
            base.OnDestroyed();
        }

        private void Update()
        {
            if (!Bind() || !EnsureView())
                return;

            if (_dirty)
            {
                _dirty = false;
                Refresh();
            }

            _view.ShowNames(SearchClickInput.IsModifierHeld(_input));
            _picker.Tick();
            if (_picker.IsShown && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !_picker.SearchFocused
                && _picker.EscapeBlurFrame != Time.frameCount)
                _jump?.SetPickerOpen(false);
        }

        private bool Bind()
        {
            if (_abilities == null && SubSystems.TryGet(out AbilitySubSystem abilities))
            {
                _abilities = abilities;
                _abilities.AbilitiesChanged += MarkDirty;
                _dirty = true;
            }

            if (_input == null && SubSystems.TryGet(out InputSubSystem input))
            {
                _input = input;
                _input.ContextsChanged += MarkDirty;
                _dirty = true;
            }

            return _abilities != null && _input != null;
        }

        private void MarkDirty() => _dirty = true;

        private void Refresh()
        {
            AbilitySlotModel slots = _abilities.Slots;
            bool covered = _input.IsContextPushed(InputContext.MachineUI) || _input.IsContextPushed(InputContext.MapEditor)
                || _input.IsContextPushed(InputContext.Menu);
            bool visible = slots.IsVisible && !covered;

            BindJump(FindJump(slots));
            if (visible)
                _view.Render(slots, _abilities.KeyLabel);

            _view.SetVisible(visible);
            bool pickerOpen = visible && _jump != null && _jump.PickerOpen;
            if (pickerOpen)
            {
                _picker.SetTitle(_jump.Mode == GhostPickerMode.Follow ? GhostJumpPickerView.FollowTitle : GhostJumpPickerView.JumpTitle);
                _picker.Show(_jump.Roster);
                SuppressMenuKey();
            }
            else
            {
                // Covered (Escape menu, map editor) or closed: close it for good, so it doesn't come back by itself.
                if (_jump != null && _jump.PickerOpen && !visible)
                    _jump.SetPickerOpen(false);
                _picker.Hide();
                ReleaseMenuKey();
            }
        }

        private static GhostJumpAbility FindJump(AbilitySlotModel slots)
        {
            foreach (IAbilitySource source in slots.Sources)
            {
                if (source is GhostJumpAbility jump)
                    return jump;
            }

            return null;
        }

        private void BindJump(GhostJumpAbility jump)
        {
            if (_jump == jump)
                return;

            if (_jump != null)
            {
                _jump.RosterReceived -= MarkDirty;
                _jump.ResultReceived -= HandleResult;
            }

            _jump = jump;
            if (_jump != null)
            {
                _jump.RosterReceived += MarkDirty;
                _jump.ResultReceived += HandleResult;
            }
        }

        private void HandleResult(string line)
        {
            bool ok = line != null && (line.StartsWith("Jumped", System.StringComparison.Ordinal)
                || line.StartsWith("Following", System.StringComparison.Ordinal));
            _picker?.ShowLine(line, ok);
        }

        // Escape closes the open picker; without this the same press would also open the Escape menu.
        private void SuppressMenuKey()
        {
            if (_menuKeySuppressed == null)
                _menuKeySuppressed = _input.SuppressAction(_input.Inputs.Other.ToggleMenu);
        }

        private void ReleaseMenuKey()
        {
            _menuKeySuppressed?.Dispose();
            _menuKeySuppressed = null;
        }

        private bool EnsureView()
        {
            if (_view != null && _view.IsAttached)
                return true;
            if (_catalogFailed)
                return false;

            if (_catalog == null && !UiCatalogRuntimeLoader.TryLoad(AbilityBarAssetPaths.ResourcesCatalogName,
                    AbilityBarAssetPaths.RebuildMenuPath, this, out _catalog))
            {
                _catalogFailed = true;
                return false;
            }

            if (!SubSystems.TryGet(out UiShellSubSystem shell) || !shell.TryGetLayer(UiLayer.Hud, out VisualElement layer))
                return false;

            // Pointer over the bar or the picker counts as UI, so a click on it never reaches the world.
            InputInterface.RegisterDocument(shell.Document);
            _view = new AbilityBarView();
            _view.Attach(layer, _catalog);
            _view.SlotClicked += slot => _abilities.Activate(slot);
            _picker = new GhostJumpPickerView(_view.Below);
            _picker.Picked += objectId => _jump?.Pick(objectId);
            _picker.CloseRequested += () => _jump?.SetPickerOpen(false);
            _dirty = true;
            return true;
        }
    }
}
