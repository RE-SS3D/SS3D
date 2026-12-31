using SS3D.Core.Behaviours;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Inputs
{
    /// <summary>
    /// Owns the player's <see cref="Controls"/> and exposes the input arbiter.
    /// </summary>
    /// <remarks>
    /// Input state is derived, never counted. Callers push an <see cref="InputContext"/> or a
    /// suppression and receive an <see cref="IInputHandle"/>; disposing the handle removes exactly
    /// that request. All resolution lives in <see cref="InputArbiter"/>, which writes
    /// InputAction.enabled from the live request set, so dead keys, leaked input, and enabled/refcount
    /// desync are structurally impossible.
    /// </remarks>
    [ProcessScoped("the input asset and its action maps, process-wide")]
    public sealed partial class InputSubSystem : SubSystem
    {
        public Controls Inputs { get; private set; }

        public float MouseSensitivity { get; private set; }

        /// <summary>Escape while a modal UI (machine interface) is open. Bound in code, arbitrated.</summary>
        public InputAction UiCancel => _uiCancel;

        /// <summary>
        /// Held to examine, and to search with a click (either Shift by default). Bound in code, live in Gameplay, TileMenu and MachineUI.
        /// Ask <see cref="HeldKey.IsDown"/>, not IsPressed, which can lag behind the device.
        /// </summary>
        public InputAction DetailedExamine => _detailedExamine;

        /// <summary>Held to drag with a click (either Ctrl by default). Bound in code, live in Gameplay and MachineUI; read as <see cref="DetailedExamine"/> is.</summary>
        public InputAction DragModifier => _dragModifier;

        /// <summary>Held to open the storage clicked on (either Alt by default). Bound in code, live in Gameplay and MachineUI; read as <see cref="DetailedExamine"/> is.</summary>
        public InputAction OpenModifier => _openModifier;

        /// <summary>A gamepad's right stick, left to right (-1..1): turns the camera. Bound in code, live wherever the Camera map is.</summary>
        public InputAction CameraStick => _cameraStick;

        /// <summary>Toggles Help/Harm intent (2). Bound in code, arbitrated by the Gameplay context.</summary>
        public InputAction ToggleIntent => _toggleIntent;

        /// <summary>
        /// F: shoves what is under the cursor, in Help or Harm (<c>ShoveInteraction</c>). Bound in code, arbitrated by the Gameplay
        /// context; <c>HumanoidCombatController</c> runs the shove entry under the cursor.
        /// </summary>
        public InputAction Shove => _shove;

        /// <summary>Opens local-speech compose (T). Bound in code, arbitrated by the Gameplay context.</summary>
        public InputAction OpenLocalSpeechCompose => _openLocalSpeechCompose;

        /// <summary>
        /// Opens the F1 debug window, which lists every <c>DebugTool</c>. Unbound in release builds, so the
        /// window cannot open there. Replaces the per-tool debug keys (H, P, I, M, Y, L, F2–F4, F6).
        /// </summary>
        public InputAction ToggleDebugMenu => _toggleDebugMenu;

        /// <summary>F8: the bug report dialog, from anywhere but a focused text field or the console.</summary>
        public InputAction OpenBugReport => _openBugReport;

        /// <summary>Tab: collapses or expands the round-end summary. Live wherever the player can move or look.</summary>
        public InputAction ToggleRoundSummary => _toggleRoundSummary;

        /// <summary>The ability bar's slot keys, Ability 1–9 in slot order (<c>main-hud.md</c> §8a). Live in Gameplay only.</summary>
        public IReadOnlyList<InputAction> AbilityActions => new[]
        {
            Inputs.Abilities.Ability1, Inputs.Abilities.Ability2, Inputs.Abilities.Ability3,
            Inputs.Abilities.Ability4, Inputs.Abilities.Ability5, Inputs.Abilities.Ability6,
            Inputs.Abilities.Ability7, Inputs.Abilities.Ability8, Inputs.Abilities.Ability9,
        };

        /// <summary>Held: the OOC column shows its recent lines (comms.md §7). Unbound by default; hovering the column does the same.</summary>
        public InputAction ShowOocChat => _showOocChat;

        /// <summary>Held: records the microphone for voice typing. Bound in code, live in Gameplay only.</summary>
        public InputAction VoiceType => _voiceType;

        /// <summary>Default key of <see cref="ToggleHoverHints"/>. <c>InputKeyClashTests</c> checks the asset binds it to nothing.</summary>
        public const string ToggleHoverHintsKey = "<Keyboard>/h";

        /// <summary>Default key of <see cref="Run"/>.</summary>
        public const string RunKey = "<Keyboard>/space";

        /// <summary>Default key of <see cref="AlternativeSnapLeft"/>. Ability 1, which had it, is on J.</summary>
        public const string AlternativeSnapLeftKey = "<Keyboard>/1";

        /// <summary>Default key of <see cref="AlternativeSnapRight"/>. Ability 3, which had it, has no default key.</summary>
        public const string AlternativeSnapRightKey = "<Keyboard>/3";

        /// <summary>Default key of <see cref="ToggleIntent"/> (owner, 2026-12-12). Ability 2, which had it, has no default key.</summary>
        public const string ToggleIntentKey = "<Keyboard>/2";

        /// <summary>Default key of <see cref="Shove"/> (owner, 2026-12-12), the intent's old key.</summary>
        public const string ShoveKey = "<Keyboard>/f";

        /// <summary>Default key of <see cref="Metabolism"/>. The asset's Swap Minds had it, and is erased.</summary>
        public const string MetabolismKey = "<Keyboard>/m";

        /// <summary>Default key of <see cref="FallDown"/> (owner, 2026-12-23). J, asked for first, is Ability 1's.</summary>
        public const string FallDownKey = "<Keyboard>/k";

        /// <summary>Default key of <see cref="Resist"/>. /tg/'s is B, which opens the build menu here.</summary>
        public const string ResistKey = "<Keyboard>/c";

        /// <summary>Default key of <see cref="Emotes"/>: free here, and by WASD.</summary>
        public const string EmotesKey = "<Keyboard>/z";

        /// <summary>Default keys of <see cref="QuickEquip"/>, <see cref="QuickEquipBelt"/> and <see cref="QuickEquipBag"/>: /tg/'s are E, Shift+E and Shift+B, which use, examine and build here.</summary>
        public const string QuickEquipKey = "<Keyboard>/y";
        public const string QuickEquipBeltKey = "<Keyboard>/u";
        public const string QuickEquipBagKey = "<Keyboard>/i";

        /// <summary>
        /// Middle click: points the selected hand at the spot under the cursor. Bound in code and live in the Gameplay
        /// context only; it says whether pointing is allowed, and <c>PointAim</c> reads its button through <see cref="HeldKey"/>, because the
        /// camera's Mouse Rotation (middle press plus a sideways move) takes the press from a plain binding once the mouse moves.
        /// </summary>
        public InputAction Point => _point;

        /// <summary>
        /// H: shows or hides the hover hints, the outline and the name label under the cursor. Bound in code,
        /// arbitrated by the Gameplay and TileMenu contexts. <c>PlayerSettingsSubSystem</c> owns the toggle.
        /// </summary>
        public InputAction ToggleHoverHints => _toggleHoverHints;

        /// <summary>
        /// Space: run while held. Bound in code, live wherever the Movement map is (Gameplay and TileMenu).
        /// <c>HumanoidController.IsRunning</c> polls it on the owner's body; Caps Lock (<c>Movement/Toggle Run</c>) still toggles.
        /// </summary>
        public InputAction Run => _run;

        /// <summary>
        /// 1: snaps the camera a quarter turn, the way Ctrl+E does (the opposite of Ctrl+Q: the owner found 1 and 3
        /// inverted otherwise). Bound in code, live where the Camera map is (Gameplay and TileMenu), and only acted on
        /// while the "Alternative camera controls" setting is on (<c>CameraFollow</c> checks).
        /// </summary>
        public InputAction AlternativeSnapLeft => _alternativeSnapLeft;

        /// <summary>3: snaps the camera a quarter turn, the way Ctrl+Q does. See <see cref="AlternativeSnapLeft"/>.</summary>
        public InputAction AlternativeSnapRight => _alternativeSnapRight;

        /// <summary>
        /// M: opens the menu of the body's own business at the cursor, peeing or pooping on the floor or into a container
        /// (cleaning.md §2). Bound in code, live in the Gameplay context only. <c>InteractionController</c> opens it.
        /// </summary>
        public InputAction Metabolism => _metabolism;

        /// <summary>
        /// K: the body lets itself fall, and gets up on the next press. Bound in code, live in the Gameplay context only.
        /// <c>FallDownAction</c> on the body asks the server.
        /// </summary>
        public InputAction FallDown => _fallDown;

        /// <summary>C: works at what holds the body, its handcuffs (<c>BodyRestraint</c>). Bound in code, live in Gameplay only.</summary>
        public InputAction Resist => _resist;

        /// <summary>
        /// Z: opens the emote wheel, and closes it again (comms.md §5a). Bound in code, live in the Gameplay context only.
        /// <c>LocalSpeechBubbleController</c> opens it.
        /// </summary>
        public InputAction Emotes => _emotes;

        /// <summary>
        /// Y: puts on or stows the held item; U and I put it in the belt or the bag, or with an empty hand take the last thing out.
        /// Bound in code, live in Gameplay only. <c>QuickEquip</c> on the owner's inventory runs them.
        /// </summary>
        public InputAction QuickEquip => _quickEquip;
        public InputAction QuickEquipBelt => _quickEquipBelt;
        public InputAction QuickEquipBag => _quickEquipBag;

        /// <summary>
        /// Steps the pour amount of the vessel in the selected hand one up or one down (chemistry §11). Unbound by default and
        /// rebindable; live in the Gameplay context only. <c>InteractionController</c> runs them.
        /// </summary>
        public InputAction PourAmountUp => _pourAmountUp;

        /// <inheritdoc cref="PourAmountUp"/>
        public InputAction PourAmountDown => _pourAmountDown;

        private InputActionMap _systemMap;
        private InputAction _uiCancel;
        private InputAction _detailedExamine;
        private InputAction _dragModifier;
        private InputAction _openModifier;
        private InputAction _cameraStick;
        private InputAction _toggleIntent;
        private InputAction _shove;
        private InputAction _openLocalSpeechCompose;
        private InputAction _toggleDebugMenu;
        private InputAction _openBugReport;
        private InputAction _toggleRoundSummary;
        private InputAction _showOocChat;
        private InputAction _point;
        private InputAction _toggleHoverHints;
        private InputAction _run;
        private InputAction _voiceType;
        private InputAction _alternativeSnapLeft;
        private InputAction _alternativeSnapRight;
        private InputAction _metabolism;
        private InputAction _fallDown;
        private InputAction _resist;
        private InputAction _emotes;
        private InputAction _quickEquip;
        private InputAction _quickEquipBelt;
        private InputAction _quickEquipBag;
        private InputAction _pourAmountUp;
        private InputAction _pourAmountDown;

        private InputArbiter _arbiter;
        private Dictionary<InputContext, InputContextDefinition> _contexts;

        protected override void OnAwake()
        {
            SessionScope.KeepAcrossScenes(transform.gameObject, typeof(InputSubSystem));

            base.OnAwake();

            Setup();
        }

        private void Setup()
        {
            MouseSensitivity = 0.001f;
            Inputs = new Controls();
            EraseRetiredBindings(Inputs);

            BuildSystemActions();

            List<InputAction> allActions = CollectAllActions();
            _contexts = BuildContexts();
            _arbiter = new InputArbiter(allActions, _contexts);

            // Always-on baseline; never released.
            _arbiter.PushContext(InputContext.Global);
        }

        /// <summary>Erases the asset's bindings on actions play no longer uses, which frees their keys for others.</summary>
        public static void EraseRetiredBindings(Controls inputs)
        {
            // Legacy hold-to-show objectives (Fade) and debug Spawn Cans both bound Tab in the
            // generated Controls asset. Erase those bindings — Tab is compose-only now.
            EraseAllBindings(inputs.Other.Fade);
            EraseAllBindings(inputs.Other.SpawnCans);
            // Unused Other/Attack and Other/Show Owner both sat on F; F is Shove now.
            EraseAllBindings(inputs.Other.Attack);
            EraseAllBindings(inputs.Other.ShowOwner);
            // Chat sends from its own text field; this held Enter for nothing.
            EraseAllBindings(inputs.Other.SendChatMessage);
            // Debug tools run from the F1 debug window now, which frees their letters for players to rebind.
            EraseAllBindings(inputs.Other.SwapMinds);
            EraseAllBindings(inputs.Other.ToggleRuntimeEditor);
            EraseAllBindings(inputs.Other.Ragdoll);
            EraseAllBindings(inputs.Other.SeeContainerContents);
            EraseAllBindings(inputs.Other.ToggleSelectionDebug);
            EraseAllBindings(inputs.Other.ToggleAtmosDebug);
        }

        private static void EraseAllBindings(InputAction action)
        {
            for (int i = action.bindings.Count - 1; i >= 0; i--)
            {
                action.ChangeBinding(i).Erase();
            }
        }

        #region Public API

        /// <summary>
        /// Pushes a context. While the returned handle is live it participates in resolving the active
        /// context (highest priority wins). Dispose to pop it.
        /// </summary>
        public IInputHandle PushContext(InputContext context) => _arbiter.PushContext(context);

        /// <summary>True while anything holds this context, even under a higher one (Menu under TextEntry).</summary>
        public bool IsContextPushed(InputContext context) => _arbiter.IsPushed(context);

        /// <summary>Raised after any context is pushed or released.</summary>
        public event System.Action ContextsChanged
        {
            add => _arbiter.ContextsChanged += value;
            remove => _arbiter.ContextsChanged -= value;
        }

        /// <summary>Suppresses every action in a map while the handle is live.</summary>
        public IInputHandle SuppressMap(InputActionMap map) => _arbiter.SuppressActions(map.actions);

        /// <summary>Suppresses a single action while the handle is live.</summary>
        public IInputHandle SuppressAction(InputAction action) => _arbiter.SuppressActions(new[] { action });

        /// <summary>
        /// Suppresses every action that contains a binding with the given control path (e.g.
        /// "&lt;Mouse&gt;/leftButton", "&lt;Mouse&gt;/scroll/y") while the handle is live.
        /// </summary>
        public IInputHandle SuppressBinding(string bindingPath) => _arbiter.SuppressBinding(bindingPath);

        #endregion

        #region Setup helpers

        private void BuildSystemActions()
        {
            _systemMap = new InputActionMap("System");
            _uiCancel = _systemMap.AddAction("Cancel", InputActionType.Button, "<Keyboard>/escape");
            // Shift is examine-only (sprint is Space held, or Caps Lock on Movement/Toggle Run).
            _detailedExamine = _systemMap.AddAction("DetailedExamine", InputActionType.Button, "<Keyboard>/shift");
            _dragModifier = _systemMap.AddAction("DragModifier", InputActionType.Button, "<Keyboard>/ctrl");
            // Alt+click opens a container (owner, 2026-12-25). The build menu's Replace is Alt too, but never live with this.
            _openModifier = _systemMap.AddAction("OpenModifier", InputActionType.Button, "<Keyboard>/alt");
            // 2 changes the intent and F shoves (owner, 2026-12-12): Ability 2, which had 2, has no default key.
            _toggleIntent = _systemMap.AddAction("ToggleIntent", InputActionType.Button, ToggleIntentKey);
            _shove = _systemMap.AddAction("Shove", InputActionType.Button, ShoveKey);
            _openLocalSpeechCompose = _systemMap.AddAction(
                "OpenLocalSpeechCompose", InputActionType.Button, "<Keyboard>/t");
            // Editor and development builds only (owner's call): release builds get no binding.
            _toggleDebugMenu = Debug.isDebugBuild
                ? _systemMap.AddAction("ToggleDebugMenu", InputActionType.Button, "<Keyboard>/f1")
                : _systemMap.AddAction("ToggleDebugMenu", InputActionType.Button);
            _openBugReport = _systemMap.AddAction("OpenBugReport", InputActionType.Button, "<Keyboard>/f8");
            _cameraStick = _systemMap.AddAction("CameraStick", InputActionType.Value, "<Gamepad>/rightStick/x",
                processors: "axisDeadzone", expectedControlLayout: "Axis"); // The stick's own deadzone doesn't cover its x alone.
            _toggleRoundSummary = _systemMap.AddAction("ToggleRoundSummary", InputActionType.Button, "<Keyboard>/tab");
            // Unbound until the input scheme picks a key; the empty binding gives it a rebindable row.
            _showOocChat = _systemMap.AddAction("ShowOocChat", InputActionType.Button);
            _showOocChat.AddBinding("");
            // Middle click points the selected hand (owner, 2026-12-05). The camera's middle-drag stays: a click that travels is not a point.
            _point = _systemMap.AddAction("Point", InputActionType.Button, "<Mouse>/middleButton");
            // H for hints: the old debug H was erased in EraseRetiredBindings, so the letter is free (owner asked for a
            // toggle, 2026-12-04).
            _toggleHoverHints = _systemMap.AddAction("ToggleHoverHints", InputActionType.Button, ToggleHoverHintsKey);
            // Hold Space to run, so Shift stays hold-to-examine (owner, 2026-12-04). Space is bound nowhere else in play.
            // T opens chat, so voice typing takes V. The build menu's Next Variant is also V, but never live in Gameplay.
            _voiceType = _systemMap.AddAction("VoiceType", InputActionType.Button, "<Keyboard>/v");
            _run = _systemMap.AddAction("Run", InputActionType.Button, RunKey);
            // Alternative camera controls (a Display setting): 1 and 3 snap the camera, so the ability bar leaves them free
            // (Ability 1, the ghost's jump, is on J; Ability 3 has no default key; owner, 2026-12-09). The Map Editor reads
            // digits raw, and Camera is masked there; CameraFollow ignores these while the setting is off.
            _alternativeSnapLeft = _systemMap.AddAction("AlternativeSnapLeft", InputActionType.Button, AlternativeSnapLeftKey);
            _alternativeSnapRight = _systemMap.AddAction("AlternativeSnapRight", InputActionType.Button, AlternativeSnapRightKey);
            // M opens a menu to pee or poop on the floor or into a container under the cursor (owner, 2026-12-11: out of the
            // ordinary, so no click or right-click menu ever offers it).
            _metabolism = _systemMap.AddAction("Metabolism", InputActionType.Button, MetabolismKey);
            _fallDown = _systemMap.AddAction("FallDown", InputActionType.Button, FallDownKey);
            _resist = _systemMap.AddAction("Resist", InputActionType.Button, ResistKey);
            _emotes = _systemMap.AddAction("Emotes", InputActionType.Button, EmotesKey);
            _quickEquip = _systemMap.AddAction("QuickEquip", InputActionType.Button, QuickEquipKey);
            _quickEquipBelt = _systemMap.AddAction("QuickEquipBelt", InputActionType.Button, QuickEquipBeltKey);
            _quickEquipBag = _systemMap.AddAction("QuickEquipBag", InputActionType.Button, QuickEquipBagKey);
            // No default key: the menu over the hand slot lists the amounts (owner, 2026-12-16).
            _pourAmountUp = _systemMap.AddAction("PourAmountUp", InputActionType.Button);
            _pourAmountUp.AddBinding("");
            _pourAmountDown = _systemMap.AddAction("PourAmountDown", InputActionType.Button);
            _pourAmountDown.AddBinding("");
        }

        private List<InputAction> CollectAllActions()
        {
            List<InputAction> allActions = new();
            foreach (InputAction action in Inputs)
            {
                allActions.Add(action);
            }

            foreach (InputAction action in _systemMap.actions)
            {
                allActions.Add(action);
            }

            return allActions;
        }

        private Dictionary<InputContext, InputContextDefinition> BuildContexts()
        {
            InputActionMap camera = Inputs.Camera.Get();
            InputActionMap movement = Inputs.Movement.Get();
            InputActionMap console = Inputs.Console.Get();
            InputActionMap hotkeys = Inputs.Hotkeys.Get();
            InputActionMap other = Inputs.Other.Get();
            InputActionMap tile = Inputs.TileCreator.Get();
            InputActionMap interactions = Inputs.Interactions.Get();
            // Ability 1–9 (main-hud.md §8a): only in Gameplay, so text entry, menus, machine screens and the map
            // editor (which reads 1–5 itself) never fire a slot.
            InputActionMap abilities = Inputs.Abilities.Get();

            InputAction consoleOpen = Inputs.Console.Open;
            InputAction tileToggle = Inputs.TileCreator.ToggleMenu;

            return new Dictionary<InputContext, InputContextDefinition>
            {
                // System actions only: menu toggle (in Other), open console, open build menu,
                // plus code-defined debug toggles that share Other's availability.
                [InputContext.Global] = new InputContextDefinition(
                    new[] { other },
                    new[] { consoleOpen, tileToggle, _toggleDebugMenu, _openBugReport, _toggleRoundSummary }),

                [InputContext.Gameplay] = new InputContextDefinition(
                    new[] { movement, camera, interactions, hotkeys, abilities, other },
                    new[]
                    {
                        consoleOpen, tileToggle, _detailedExamine, _dragModifier, _openModifier, _cameraStick, _toggleIntent, _shove,
                        _openLocalSpeechCompose, _toggleDebugMenu, _openBugReport, _toggleRoundSummary,
                        _showOocChat, _point, _toggleHoverHints, _run, _voiceType,
                        _alternativeSnapLeft, _alternativeSnapRight, _metabolism, _fallDown, _resist, _emotes, _pourAmountUp, _pourAmountDown,
                        _quickEquip, _quickEquipBelt, _quickEquipBag,
                    }),

                // Build menu: keep looking around and placing; drop world interactions/hotkeys.
                [InputContext.TileMenu] = new InputContextDefinition(
                    new[] { movement, camera, tile, other },
                    new[]
                    {
                        consoleOpen, _detailedExamine, _cameraStick, _toggleHoverHints, _run, _alternativeSnapLeft, _alternativeSnapRight,
                        _toggleDebugMenu, _openBugReport, _toggleRoundSummary,
                    }),

                // Map Editor: it polls Keyboard/Mouse directly for its own free-fly camera, so
                // Movement/Camera must be masked here too (unlike TileMenu) to avoid the normal
                // character/camera fighting it every frame.
                [InputContext.MapEditor] = new InputContextDefinition(
                    new[] { tile, other },
                    new[] { consoleOpen, _openBugReport, _toggleRoundSummary }),

                // Machine panel captures movement/camera; Escape closes via UiCancel (Other masked).
                // The world can still be clicked beside it, so the keys held with a click stay live.
                [InputContext.MachineUI] = new InputContextDefinition(
                    new[] { hotkeys, interactions },
                    new[] { _uiCancel, _openBugReport, _detailedExamine, _dragModifier, _openModifier }),

                // In-round lobby overlay: Other keeps Escape (ToggleMenu) live to close it.
                [InputContext.Menu] = new InputContextDefinition(
                    new[] { other },
                    new[] { _openBugReport }),

                // Bug report dialog: everything off; the dialog polls Escape and Ctrl+Enter itself.
                [InputContext.Dialog] = new InputContextDefinition(
                    System.Array.Empty<InputActionMap>(),
                    System.Array.Empty<InputAction>()),

                [InputContext.Console] = new InputContextDefinition(
                    new[] { console },
                    System.Array.Empty<InputAction>()),

                // Text field focused (local-speech compose): gameplay off; Tab is read from
                // Keyboard device in LocalSpeechBubbleController (UITK focus eats InputActions).
                [InputContext.TextEntry] = new InputContextDefinition(
                    System.Array.Empty<InputActionMap>(),
                    System.Array.Empty<InputAction>()),
            };
        }

        #endregion
    }
}
