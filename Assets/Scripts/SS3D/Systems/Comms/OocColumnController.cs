using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Audio;
using SS3D.Systems.Comms.UI;
using SS3D.Systems.Entities;
using SS3D.Systems.Inputs;
using SS3D.Systems.Settings;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Drives the out-of-character column on the UiShell HUD layer (comms.md §7, main-hud.md §4): OOC, LOOC, dead
    /// chat, admin chat and server notices, on the right edge, apart from everything in-character. Shown only while
    /// the local player is in the round; the lobby and Escape menu have the Chat tab for the same lines.
    /// </summary>
    public sealed class OocColumnController : SubSystem
    {
        private const string StyleSheetPath = "Assets/Content/Systems/UI/Comms/OocColumn/OocColumn.uss";

        [SerializeField] private StyleSheet _styleSheet;

        private readonly OocColumnModel _model = new();
        private readonly List<OocColumnModel.Shown> _shown = new();
        private OocColumnView _view;
        private CommsSubSystem _comms;
        private bool _attached;

        protected override void OnAwake()
        {
            base.OnAwake();
#if UNITY_EDITOR
            if (_styleSheet == null) _styleSheet = UnityEditor.AssetDatabase.LoadAssetAtPath<StyleSheet>(StyleSheetPath);
#endif
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            _comms = SubSystems.Get<CommsSubSystem>();
            if (_comms != null) _comms.OocMessageReceived += HandleMessage;
        }

        protected override void OnDisabled()
        {
            if (_comms != null)
            {
                _comms.OocMessageReceived -= HandleMessage;
                _comms = null;
            }

            _model.Clear();
            DetachView();
            base.OnDisabled();
        }

        private void HandleMessage(OocChatMessage message)
        {
            bool live = _model.Receive(message, Time.unscaledTime, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            // An admin's message to you can't be missed: it has its own sound as well as staying put.
            if (live && message.Persistent && SubSystems.TryGet(out PersonalAudioSubSystem audio)) audio.PlayAlertCue();
        }

        private void Update()
        {
            if (!EnsureView()) return;

            bool inRound = SubSystems.TryGet(out EntitySubSystem entities) && entities.IsPlayerSpawned(entities.LocalConnection);
            _view.SetShown(inRound);
            if (!inRound) return;

            bool alwaysVisible = SubSystems.TryGet(out PlayerSettingsSubSystem settings)
                && settings.Settings.Display.OocColumnAlwaysVisible;
            bool held = SubSystems.TryGet(out InputSubSystem input) && input.ShowOocChat != null && input.ShowOocChat.IsPressed();
            bool recalled = alwaysVisible || held || _view.Hovered;

            _model.Collect(Time.unscaledTime, recalled, _comms != null ? _comms.OocLog : null, _shown);
            _view.Render(_shown);
        }

        private bool EnsureView()
        {
            if (_attached && _view != null) return true;
            if (!SubSystems.TryGet(out UiShellSubSystem uiShell) || !uiShell.TryGetLayer(UiLayer.Hud, out VisualElement layerRoot))
                return false;

            InputInterface.RegisterDocument(uiShell.Document);
            _view = new OocColumnView(_styleSheet);
            _view.Attach(layerRoot);
            _view.DismissRequested += _model.Dismiss;
            _attached = true;
            return true;
        }

        private void DetachView()
        {
            if (_view != null) _view.DismissRequested -= _model.Dismiss;
            _view?.Detach();
            _view = null;
            _attached = false;
        }
    }
}
