using System;
using DG.Tweening;
using SS3D.Interactions;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.UI.MainHud.Components;
using SS3D.UI.MainHud.Vitals;
using SS3D.UI.Shell.Hud;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// Plain C# view for the always-on main HUD overlay - mirrors the Attach/Detach shape of
    /// <c>RadialInteractionMenuView</c>/<c>ArmedInteractionOverlayView</c>. Builds its tree in code rather than
    /// from an authored UXML template, same as <c>ArmedInteractionOverlayView</c> does.
    /// </summary>
    public sealed class MainHudView
    {
        private const float AnimDuration = 0.22f;
        private const float ShowScaleFrom = 0.92f;
        private const float ShowTranslateYFrom = 20f;
        private const long NoticeDurationMs = 3500;

        public event Action IntentToggleRequested;

        /// <summary>The internals chip was clicked.</summary>
        public event Action InternalsToggleRequested;
        public event Action MagbootsToggleRequested;
        public event Action HelmetToggleRequested;

        /// <summary>
        /// Fired when a hand well is clicked. Argument is true for the left (first) hand slot.
        /// </summary>
        public event Action<bool> HandSelectedRequested;

        /// <summary>Fired when a gear-strip slot (belt/ID/pocket/back) is clicked.</summary>
        public event Action<HandsGearStrip.GearSlot> GearSlotClicked;

        /// <summary>Fired when an equipment-doll slot is clicked (equip/unequip vs active hand).</summary>
        public event Action<EquipmentGrid.Slot> EquipmentSlotClicked;

        public event Action<EquipmentGrid.Slot, Vector2> EquipmentDragStarted;
        public event Action<EquipmentGrid.Slot, Vector2> EquipmentDragMoved;
        public event Action<EquipmentGrid.Slot, Vector2> EquipmentDragEnded;

        public event Action<HandsGearStrip.GearSlot, Vector2> GearDragStarted;
        public event Action<HandsGearStrip.GearSlot, Vector2> GearDragMoved;
        public event Action<HandsGearStrip.GearSlot, Vector2> GearDragEnded;

        public event Action<HandsGearStrip.HandSlot, Vector2> HandDragStarted;
        public event Action<HandsGearStrip.HandSlot, Vector2> HandDragMoved;
        public event Action<HandsGearStrip.HandSlot, Vector2> HandDragEnded;

        private readonly StyleSheet[] _styleSheets;
        private readonly MainHudIconSet _icons;
        private readonly AlertIconSet _alertIcons;

        private VisualElement _root;
        private Label _notice;
        private IVisualElementScheduledItem _noticeHide;
        private AlertIconStack _alertStack;
        private GearToggleChip _internalsChip;
        private GearToggleChip _magbootsChip;
        private GearToggleChip _helmetChip;
        private EquipmentGrid _equipmentGrid;
        private HandsGearStrip _handsGearStrip;
        private PinpointerChip _pinpointerChip;
        private VitalsColumn _vitals;
        private readonly VitalsHud _vitalsHud = new();
        private IntentModule _intentModule;
        private ZoneTargetReticle _zoneReticle;
        private ZoneReticleDriver _zoneReticleDriver;
        private readonly GameCursor _gameCursor = new();
        private Sequence _visibilitySequence;
        private bool _visible;
        private float _scale = 1f;
        private float _translateY;

        public MainHudView(StyleSheet[] styleSheets, MainHudIconSet icons, AlertIconSet alertIcons)
        {
            _styleSheets = styleSheets;
            _icons = icons;
            _alertIcons = alertIcons;
        }

        public void Attach(VisualElement overlayRoot)
        {
            _root = new VisualElement();
            _root.AddToClassList("main-hud");
            _root.pickingMode = PickingMode.Ignore;

            foreach (StyleSheet styleSheet in _styleSheets)
            {
                if (styleSheet != null)
                {
                    _root.styleSheets.Add(styleSheet);
                }
            }

            BuildTree();
            overlayRoot.Add(_root);
            SetVisibleImmediate(false);
            BuildNotice(overlayRoot);
        }

        public void Detach()
        {
            KillVisibilitySequence();
            _noticeHide?.Pause();
            _noticeHide = null;
            _notice?.RemoveFromHierarchy();
            _notice = null;
            _root?.RemoveFromHierarchy();
            _root = null;
            ReleaseGameCursor();
            _zoneReticle = null;
            _zoneReticleDriver = null;
            _pinpointerChip = null;
            _vitals = null;
        }

        /// <summary>
        /// Gives the Windows arrow back. In a round the pointer is the game's dot (or hidden under the reticle); anything
        /// that stops driving it (leaving the round, losing the body, detaching the HUD) must call this so the player
        /// is never left with a dot or no pointer in the lobby.
        /// </summary>
        public void ReleaseGameCursor()
        {
            _gameCursor.Release();
        }

        public void SetVisible(bool visible)
        {
            if (_root == null || _visible == visible)
            {
                return;
            }

            _visible = visible;
            if (visible)
            {
                PlayShow();
            }
            else
            {
                PlayHide();
            }
        }

        /// <summary>
        /// Brief top-centre line for a refusal the player should hear about (e.g. the map editor
        /// denied). Lives beside the HUD root, not inside it, so it shows while the HUD chrome is
        /// hidden (ghosts, modal panels).
        /// </summary>
        public void ShowNotice(string message)
        {
            if (_notice == null || string.IsNullOrEmpty(message))
            {
                return;
            }

            _notice.text = message;
            _notice.AddToClassList("main-hud-notice--visible");
            _noticeHide?.Pause();
            _noticeHide = _notice.schedule
                .Execute(() => _notice?.RemoveFromClassList("main-hud-notice--visible"))
                .StartingIn(NoticeDurationMs);
        }

        private void BuildNotice(VisualElement overlayRoot)
        {
            _notice = new Label();
            _notice.AddToClassList("main-hud-notice");
            _notice.AddToClassList("font-body");
            _notice.pickingMode = PickingMode.Ignore;
            foreach (StyleSheet styleSheet in _styleSheets)
            {
                if (styleSheet != null)
                {
                    _notice.styleSheets.Add(styleSheet);
                }
            }

            overlayRoot.Add(_notice);
        }

        public void SetAlertState(AlertStackState state)
        {
            _alertStack.SetState(state);
        }

        public void SetInternals(bool available, bool on)
        {
            _internalsChip.SetState(available, on);
        }

        public void SetMagboots(bool available, bool on)
        {
            _magbootsChip.SetState(available, on);
        }

        public void SetHelmet(bool available, bool on)
        {
            _helmetChip.SetState(available, on);
        }

        /// <summary>The disk pinpointer readout above the hands; null hides it (no pinpointer in hand).</summary>
        public void SetPinpointer(PinpointerReading? reading, float cameraYaw)
        {
            if (_pinpointerChip == null)
            {
                return;
            }

            if (reading == null)
            {
                _pinpointerChip.Hide();
            }
            else
            {
                _pinpointerChip.Show(reading.Value, cameraYaw);
            }
        }

        /// <summary>Greys the EVA switches while the body cannot work them.</summary>
        public void SetGearLocked(bool locked)
        {
            _internalsChip.SetLocked(locked);
            _magbootsChip.SetLocked(locked);
            _helmetChip.SetLocked(locked);
        }

        public void SetIntent(IntentType intent)
        {
            _intentModule.SetIntent(intent);
        }

        /// <summary>
        /// Pushes aim / recovery / visibility into the reticle driver and paints one composed frame, then sets the OS
        /// pointer: <paramref name="inRound"/> turns the Windows arrow into the game's dot.
        /// </summary>
        public void ApplyZoneReticle(
            bool visible,
            Vector2 screenPosition,
            string zoneLabel,
            bool inRange,
            float lockReadyProgress01,
            bool recharging,
            float bloom01 = 0f,
            ZoneReticleLook look = ZoneReticleLook.Brackets,
            bool inRound = false)
        {
            if (_zoneReticle == null || _zoneReticleDriver == null)
            {
                return;
            }

            // The owner's hover cursors (Unity null check: the controller is a Unity object).
            InteractionController controller = inRound ? InteractionController.Local : null;
            bool hasController = controller != null;
            HoverHand hand = hasController ? controller.HoverCursor.Hand : HoverHand.None;
            PlaceCursor place = hasController ? controller.HoverCursor.Place : PlaceCursor.None;
            CursorConfirmPose confirm = hasController ? controller.HoverCursor.ConfirmPose : default;

            _zoneReticleDriver.SetLook(look);

            // A throw or an aimed drop marks its own spot with the placing cross, so the reticle steps aside.
            _zoneReticleDriver.SetVisible(visible && place != PlaceCursor.Aim);
            _zoneReticleDriver.SetAimInput(screenPosition, zoneLabel, inRange);
            _zoneReticleDriver.SetRecoveryInput(lockReadyProgress01, recharging);
            _zoneReticleDriver.SetBloomInput(bloom01);
            _zoneReticleDriver.Tick(out ZoneReticleFrame frame);
            _zoneReticle.Apply(in frame);

            // Where the reticle is drawn over the world it is the cursor, so the pointer hides; over a panel (which can
            // cover the reticle) and everywhere else in the round the pointer is the OS-drawn dot. This check never
            // hides the reticle itself, because leftover uGUI canvases can keep it true over the world: the dot then
            // just sits on the reticle's centre.
            // Over a world object a click would grab, drag or operate, the dot turns into the matching hand, over one a
            // click with the held tool would work on into the wrench, and where a click would put the held item down (or a
            // throw or an aimed drop is on) into the placing cross. For a moment after the owner does something with it, it
            // confirms it: a grab shakes the closed hand, a let-go the open hand, a placing presses the cross in, a point
            // tilts the pointing hand, a use jabs the finger, tool work twists the wrench. A throw's or a drop's own aim cross
            // still wins over a confirmation, which then keeps its pose only if it shows the same icon.
            GameCursorMode cursorMode = GameCursorRules.Resolve(
                inRound,
                reticleDrawnOverWorld: frame.Visible && !InputInterface.IsPointerOverInterface(),
                hand: hand,
                place: place,
                confirm: confirm.Kind);
            bool posed = confirm.Kind != CursorConfirm.None && cursorMode == GameCursorRules.ConfirmMode(confirm.Kind);
            _gameCursor.Apply(
                cursorMode,
                cursorMode == GameCursorMode.Dot ? PixelsPerPanelUnit(_zoneReticle.Root.panel) : 1f,
                posed ? confirm.TiltDegrees : 0f,
                posed ? confirm.PressPixels : 0);
        }

        /// <summary>
        /// How many screen pixels one HUD panel unit covers (the panel scales with the screen width), read from the
        /// panel's own screen-to-panel mapping so it follows whatever scale mode the panel settings use. The pointer
        /// dot is sized with it to match the reticle's centre dot.
        /// </summary>
        private static float PixelsPerPanelUnit(IPanel panel)
        {
            if (panel == null)
            {
                return 1f;
            }

            const float probeScreenPx = 100f;
            Vector2 origin = InputInterface.ScreenToPanel(panel, Vector2.zero);
            Vector2 probe = InputInterface.ScreenToPanel(panel, new Vector2(probeScreenPx, 0f));
            float panelSpan = Mathf.Abs(probe.x - origin.x);
            return panelSpan > 0.0001f ? probeScreenPx / panelSpan : 1f;
        }

        public void NotifyZoneReticleConnectHit()
        {
            _zoneReticleDriver?.NotifyConnectHit();
        }

        public void SetEquipmentIcon(EquipmentGrid.Slot slot, UnityEngine.Sprite itemIcon)
        {
            SetEquipmentContents(slot, itemIcon, itemName: null);
        }

        public void SetEquipmentContents(EquipmentGrid.Slot slot, UnityEngine.Sprite itemIcon, string itemName)
        {
            _equipmentGrid.SetContents(slot, itemIcon, itemName);
        }

        public void SetGearIcon(HandsGearStrip.GearSlot slot, UnityEngine.Sprite itemIcon)
        {
            SetGearContents(slot, itemIcon, itemName: null);
        }

        public void SetGearContents(HandsGearStrip.GearSlot slot, UnityEngine.Sprite itemIcon, string itemName)
        {
            _handsGearStrip.SetGearContents(slot, itemIcon, itemName);
        }

        public void SetHandIcons(UnityEngine.Sprite leftItemIcon, UnityEngine.Sprite rightItemIcon)
        {
            _handsGearStrip.SetHandIcons(leftItemIcon, rightItemIcon);
        }

        public void SetHandContents(
            HandsGearStrip.HandSlot slot,
            UnityEngine.Sprite itemIcon,
            string itemName)
        {
            _handsGearStrip.SetHandContents(slot, itemIcon, itemName);
        }

        public void SetHandStackCount(HandsGearStrip.HandSlot slot, int count) => _handsGearStrip.SetHandStackCount(slot, count);

        public void SetGearStackCount(HandsGearStrip.GearSlot slot, int count) => _handsGearStrip.SetGearStackCount(slot, count);

        public void SetHandPending(HandsGearStrip.HandSlot slot, bool pending) => _handsGearStrip.SetHandPending(slot, pending);

        public void SetGearPending(HandsGearStrip.GearSlot slot, bool pending) => _handsGearStrip.SetGearPending(slot, pending);

        public void SetHandReserved(HandsGearStrip.HandSlot slot, bool reserved)
        {
            _handsGearStrip.SetHandReserved(slot, reserved);
        }

        public void SetHandsDualWield(bool dualWield) => _handsGearStrip.SetDualWield(dualWield);

        public void SetActiveHand(bool leftIsActive)
        {
            _handsGearStrip.SetActiveHand(leftIsActive);
        }

        public EquipmentGrid Equipment => _equipmentGrid;

        public HandsGearStrip HandsGear => _handsGearStrip;

        /// <summary>
        /// Slot and item names, and the EVA switches' and the Expand toggle's, show under the pointer only while examine
        /// (Shift) is held (owner, 2026-12-15; MainHud.uss, HandsGearStrip.uss, EquipmentGrid.uss).
        /// </summary>
        public void ShowSlotNames(bool show) => _root?.EnableInClassList("main-hud--examine", show);

        /// <summary>Shown at once, without the slide in: a preview window, which has no round to wait for.</summary>
        public void ShowImmediate() => SetVisibleImmediate(true);

        /// <summary>Health, body and internals down the right edge (main-hud.md §5), read from the local body each frame.</summary>
        public void RefreshVitals(GameObject player)
        {
            _vitalsHud.Refresh(player, _vitals);
        }

        private void SetVisibleImmediate(bool visible)
        {
            KillVisibilitySequence();
            _visible = visible;
            if (_root == null)
            {
                return;
            }

            _scale = 1f;
            _translateY = 0f;
            _root.style.opacity = visible ? 1f : 0f;
            _root.style.scale = new Scale(Vector3.one);
            _root.style.translate = new Translate(0f, 0f);
            _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void PlayShow()
        {
            KillVisibilitySequence();

            _scale = ShowScaleFrom;
            _translateY = ShowTranslateYFrom;
            _root.style.display = DisplayStyle.Flex;
            _root.style.opacity = 0f;
            _root.style.scale = new Scale(new Vector3(_scale, _scale, 1f));
            _root.style.translate = new Translate(0f, _translateY);

            _visibilitySequence = DOTween.Sequence();
            _visibilitySequence.Append(DOTween.To(
                    () => _root.style.opacity.value,
                    value => _root.style.opacity = value,
                    1f,
                    AnimDuration)
                .SetEase(Ease.OutCirc));
            _visibilitySequence.Join(DOTween.To(
                    () => _scale,
                    value =>
                    {
                        _scale = value;
                        _root.style.scale = new Scale(new Vector3(value, value, 1f));
                    },
                    1f,
                    AnimDuration)
                .SetEase(Ease.OutCirc));
            _visibilitySequence.Join(DOTween.To(
                    () => _translateY,
                    value =>
                    {
                        _translateY = value;
                        _root.style.translate = new Translate(0f, value);
                    },
                    0f,
                    AnimDuration)
                .SetEase(Ease.OutCirc));
        }

        private void PlayHide()
        {
            KillVisibilitySequence();

            _root.style.display = DisplayStyle.Flex;
            _visibilitySequence = DOTween.Sequence();
            _visibilitySequence.Append(DOTween.To(
                    () => _root.style.opacity.value,
                    value => _root.style.opacity = value,
                    0f,
                    AnimDuration)
                .SetEase(Ease.OutCirc));
            _visibilitySequence.Join(DOTween.To(
                    () => _scale,
                    value =>
                    {
                        _scale = value;
                        _root.style.scale = new Scale(new Vector3(value, value, 1f));
                    },
                    ShowScaleFrom,
                    AnimDuration)
                .SetEase(Ease.OutCirc));
            _visibilitySequence.Join(DOTween.To(
                    () => _translateY,
                    value =>
                    {
                        _translateY = value;
                        _root.style.translate = new Translate(0f, value);
                    },
                    ShowTranslateYFrom,
                    AnimDuration)
                .SetEase(Ease.OutCirc));
            _visibilitySequence.OnComplete(() =>
            {
                if (_root != null && !_visible)
                {
                    _root.style.display = DisplayStyle.None;
                }
            });
        }

        private void KillVisibilitySequence()
        {
            _visibilitySequence?.Kill();
            _visibilitySequence = null;
        }

        private void BuildTree()
        {
            _alertStack = new AlertIconStack(_alertIcons);
            VisualElement alertZone = BuildZone("main-hud__zone--alerts", _alertStack);

            _equipmentGrid = new EquipmentGrid(_icons);
            _equipmentGrid.SlotClicked += slot => EquipmentSlotClicked?.Invoke(slot);
            _equipmentGrid.SlotDragStarted += (slot, pos) => EquipmentDragStarted?.Invoke(slot, pos);
            _equipmentGrid.SlotDragMoved += (slot, pos) => EquipmentDragMoved?.Invoke(slot, pos);
            _equipmentGrid.SlotDragEnded += (slot, pos) => EquipmentDragEnded?.Invoke(slot, pos);
            VisualElement equipmentZone = BuildZone("main-hud__zone--equipment", _equipmentGrid);

            _handsGearStrip = new HandsGearStrip(_icons);
            _handsGearStrip.HandClickRequested += leftIsActive => HandSelectedRequested?.Invoke(leftIsActive);
            _handsGearStrip.GearSlotClicked += slot => GearSlotClicked?.Invoke(slot);
            _handsGearStrip.GearDragStarted += (slot, pos) => GearDragStarted?.Invoke(slot, pos);
            _handsGearStrip.GearDragMoved += (slot, pos) => GearDragMoved?.Invoke(slot, pos);
            _handsGearStrip.GearDragEnded += (slot, pos) => GearDragEnded?.Invoke(slot, pos);
            _handsGearStrip.HandDragStarted += (slot, pos) => HandDragStarted?.Invoke(slot, pos);
            _handsGearStrip.HandDragMoved += (slot, pos) => HandDragMoved?.Invoke(slot, pos);
            _handsGearStrip.HandDragEnded += (slot, pos) => HandDragEnded?.Invoke(slot, pos);
            VisualElement handsGearZone = BuildZone("main-hud__zone--hands-gear", _handsGearStrip);

            _internalsChip = new GearToggleChip(_alertIcons.Internals, "Internals");
            _internalsChip.Clicked += () => InternalsToggleRequested?.Invoke();

            _magbootsChip = new GearToggleChip(_alertIcons.Magboots, "Magboots");
            _magbootsChip.Clicked += () => MagbootsToggleRequested?.Invoke();

            _helmetChip = new GearToggleChip(_icons.Head, "Helmet");
            _helmetChip.Clicked += () => HelmetToggleRequested?.Invoke();

            // On the equipment toggle's row, off its right (owner, 2026-12-16; they were off the hands' right).
            VisualElement gearToggles = new();
            gearToggles.AddToClassList("gear-toggles");
            gearToggles.pickingMode = PickingMode.Ignore;
            gearToggles.Add(_internalsChip);
            gearToggles.Add(_magbootsChip);
            gearToggles.Add(_helmetChip);
            _equipmentGrid.ToggleSide.Add(gearToggles);

            // Disk pinpointer readout, centred above the two hand wells (MVP1 M14).
            VisualElement pinpointerHost = new();
            pinpointerHost.AddToClassList("pinpointer-chip-host");
            pinpointerHost.pickingMode = PickingMode.Ignore;
            _pinpointerChip = new PinpointerChip();
            pinpointerHost.Add(_pinpointerChip);
            _handsGearStrip.HandsGroup.Add(pinpointerHost);

            _intentModule = new IntentModule();
            _intentModule.ToggleRequested += () => IntentToggleRequested?.Invoke();
            VisualElement intentZone = BuildZone("main-hud__zone--intent", _intentModule);

            // Health, body and internals down the right edge, over the intent module (main-hud.md §5).
            _vitals = new VitalsColumn();
            _vitals.BodyClicked += _vitalsHud.ExamineSelf;
            _vitals.InternalsClicked += () => InternalsToggleRequested?.Invoke();
            VisualElement vitalsZone = BuildZone("main-hud__zone--vitals", _vitals);

            _zoneReticle = new ZoneTargetReticle();
            _zoneReticleDriver = new ZoneReticleDriver();

            // Each zone grows from the corner its USS anchors, at its HudSettings scale. The hands and the help/harm toggle
            // stay put; the others move off whatever they would overlap (HudLayout).
            HudFrame.Zone(_root, alertZone, HudElement.Alerts, HudPush.Left, HudFrame.Origin(100f, 0f));
            HudFrame.Zone(_root, equipmentZone, HudElement.Equipment, HudPush.Up, HudFrame.Origin(0f, 100f));
            HudFrame.Zone(_root, handsGearZone, HudElement.Hands, HudPush.Anchored, HudFrame.Origin(50f, 100f));
            HudFrame.Zone(_root, intentZone, HudElement.Intent, HudPush.Anchored, HudFrame.Origin(100f, 100f));
            HudFrame.Zone(_root, vitalsZone, HudElement.Vitals, HudPush.Up, HudFrame.Origin(100f, 100f));
            _root.Add(_zoneReticle.Root);
        }

        private static VisualElement BuildZone(string className, VisualElement child)
        {
            VisualElement zone = new();
            zone.AddToClassList("main-hud__zone");
            zone.AddToClassList(className);
            zone.pickingMode = PickingMode.Ignore;
            zone.Add(child);
            return zone;
        }
    }
}
