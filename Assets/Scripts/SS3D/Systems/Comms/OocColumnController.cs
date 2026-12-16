using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Core.Settings;
using SS3D.Systems.Audio;
using SS3D.Systems.Comms.UI;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inputs;
using SS3D.Systems.Settings;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Drives the out-of-character column on the UiShell HUD layer (comms.md §7, main-hud.md §4): OOC, LOOC, dead
    /// chat, admin chat, admin help and server notices, beside a tab the player can drag anywhere, apart from
    /// everything in-character. Shown only while the local player is in the round; the lobby and Escape menu have the
    /// Chat tab for the same lines.
    /// </summary>
    public sealed class OocColumnController : SubSystem
    {
        private const string StyleSheetPath = "Assets/Content/Systems/UI/Comms/OocColumn/OocColumn.uss";
        /// <summary>The panel stays open this long after the pointer leaves, so crossing a gap doesn't flicker it.</summary>
        private const float HoverGraceSeconds = 0.3f;

        [SerializeField] private StyleSheet _styleSheet;

        private readonly OocColumnModel _model = new();
        private readonly List<OocColumnModel.Shown> _shown = new();
        private OocColumnView _view;
        private CommsSubSystem _comms;
        private bool _attached;
        private float _lastHoveredAt = float.NegativeInfinity;
        private string _writeKeyPath;
        private string _writeKeyLabel = string.Empty;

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
            bool live = _model.Receive(message, Time.unscaledTime);
            // An admin's message to you can't be missed: it bwoinks as well as staying put. A player's AHELP bwoinks
            // the admins.
            bool ahelpForMe = message.Channel == OocChannel.Help && string.IsNullOrEmpty(message.Recipient)
                && message.Sender != LocalPlayer.Ckey && LocalChatRole.IsAdmin();
            if (live && (message.Persistent || ahelpForMe) && SubSystems.TryGet(out PersonalAudioSubSystem audio))
                audio.PlayAdminMessageCue();
        }

        private void Update()
        {
            if (!EnsureView()) return;

            // In the round, and not under the Escape menu, which has the same lines in its Chat tab.
            bool hasInput = SubSystems.TryGet(out InputSubSystem input);
            bool inRound = SubSystems.TryGet(out EntitySubSystem entities) && entities.IsPlayerSpawned(entities.LocalConnection);
            bool shown = inRound && !(hasInput && input.IsContextPushed(InputContext.Menu));
            _view.SetShown(shown);
            if (!shown) return;

            PlayerDisplaySettings display = SubSystems.TryGet(out PlayerSettingsSubSystem settings) ? settings.Settings.Display : null;
            bool alwaysVisible = display != null && display.OocColumnAlwaysVisible;
            _model.Hidden = display != null ? display.OocColumnHidden : OocColumnFilter.None;
            if (display != null)
            {
                _view.SetTabPosition(display.OocColumnTabPosition);
                _view.SetHeight(display.OocColumnHeight);
            }

            bool held = hasInput && input.ShowOocChat != null && input.ShowOocChat.IsPressed();
            if (_view.Hovered) _lastHoveredAt = Time.unscaledTime;
            bool open = Time.unscaledTime - _lastHoveredAt < HoverGraceSeconds;
            bool recalled = alwaysVisible || held || open;
            _view.SetOpen(open);
            if (open)
            {
                _view.SetWriteKey(WriteKeyLabel(hasInput ? input.TalkOoc : null));
                // The field writes where the compose box can: a ghost in dead chat, the living in LOOC.
                bool ghost = entities.TryGetSpawnedEntity(entities.LocalConnection, out Entity body)
                    && body.TryGetComponent(out HumanoidGhostController _);
                _view.SetComposeChannels(ghost, LocalChatRole.IsAdmin());
            }

            _view.SetOptions(_model.Hidden, LocalChatRole.IsAdmin());

            _model.Collect(Time.unscaledTime, recalled, _comms != null ? _comms.OocLog : null, _shown);
            _view.Render(_shown);
        }

        /// <summary>
        /// The "OOC Chat" action's key as the hint names it: its own display string ("F5" by default, whatever the
        /// player rebinds it to), empty when unbound. Rebuilt only when the binding's path changes, not every frame.
        /// </summary>
        private string WriteKeyLabel(InputAction action)
        {
            string path = action != null && action.bindings.Count > 0 ? action.bindings[0].effectivePath : null;
            if (path != _writeKeyPath)
            {
                _writeKeyPath = path;
                _writeKeyLabel = string.IsNullOrEmpty(path) ? string.Empty : action.GetBindingDisplayString();
            }

            return _writeKeyLabel;
        }

        private bool EnsureView()
        {
            if (_attached && _view != null) return true;
            if (!SubSystems.TryGet(out UiShellSubSystem uiShell) || !uiShell.TryGetLayer(UiLayer.Hud, out VisualElement layerRoot))
                return false;

            InputInterface.RegisterDocument(uiShell.Document);
            _view = new OocColumnView(_styleSheet) { CanReply = message => TryGetReplyTarget(message, out _) };
            _view.Attach(layerRoot);
            _view.DismissRequested += _model.Dismiss;
            _view.FilterToggled += ToggleFilter;
            _view.ReplyRequested += Reply;
            _view.TabMoved += SaveTabPosition;
            _view.HeightChanged += SaveHeight;
            _view.Submitted += Send;
            _attached = true;
            return true;
        }

        private void DetachView()
        {
            if (_view != null)
            {
                _view.DismissRequested -= _model.Dismiss;
                _view.FilterToggled -= ToggleFilter;
                _view.ReplyRequested -= Reply;
                _view.TabMoved -= SaveTabPosition;
                _view.HeightChanged -= SaveHeight;
                _view.Submitted -= Send;
            }

            _view?.Detach();
            _view = null;
            _attached = false;
            _lastHoveredAt = float.NegativeInfinity;
        }

        /// <summary>
        /// Who "Click to reply" answers (admin-tools.md §3). A player answering an admin's PM: the admins (null, AHELP).
        /// An admin: a PM to them goes back to its sender; a player's AHELP to that player; a PM another admin sent to
        /// the same player, to carry the thread on.
        /// </summary>
        private static bool TryGetReplyTarget(OocChatMessage message, out string to)
        {
            to = null;
            if (message.Channel != OocChannel.Help || message.IsSystem) return false;
            bool admin = LocalChatRole.IsAdmin();
            if (message.Persistent && !admin) return true;
            if (!admin) return false;
            to = message.Persistent || string.IsNullOrEmpty(message.Recipient) ? message.Sender : message.Recipient;
            return !string.IsNullOrEmpty(to);
        }

        private static void Reply(OocChatMessage message)
        {
            if (!TryGetReplyTarget(message, out string to)) return;
            if (SceneRegistry<LocalSpeechBubbleController>.Count > 0)
                SceneRegistry<LocalSpeechBubbleController>.All[0].BeginReply(to);
        }

        private static void SaveTabPosition(Vector2 position)
        {
            if (SubSystems.TryGet(out PlayerSettingsSubSystem settings)) settings.SetOocColumnTabPosition(position);
        }

        /// <summary>A line from the panel's field: slash words and an admin's /pm route as they do in the Chat tab.</summary>
        private void Send(OocChannel channel, string text)
        {
            CommsSubSystem comms = _comms != null ? _comms : SubSystems.Get<CommsSubSystem>();
            if (comms == null) return;
            ComposeRoute route = ComposeTargets.RouteChatTab(channel, text);
            comms.SendOoc(route.Ooc ?? channel, route.Body, route.Target);
        }

        private static void SaveHeight(float fraction)
        {
            if (SubSystems.TryGet(out PlayerSettingsSubSystem settings)) settings.SetOocColumnHeight(fraction);
        }

        // The panel's chips are the same settings as the rows under Settings > Display > Interface; "Always show" is
        // only there.
        private static void ToggleFilter(OocColumnFilter channel)
        {
            if (SubSystems.TryGet(out PlayerSettingsSubSystem settings))
                settings.SetOocColumnHidden(channel, (settings.Settings.Display.OocColumnHidden & channel) == 0);
        }
    }
}
