#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using SS3D.Systems.Abilities;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.UI;
using SS3D.Systems.Health;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Settings;
using SS3D.UI.MainHud;
using SS3D.UI.MainHud.Abilities;
using SS3D.UI.MainHud.Components;
using SS3D.UI.MainHud.Vitals;
using SS3D.UI.MachineInterface.Components;
using SS3D.UI.Shell.Hud;
using SS3D.UI.StoragePanel;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Editor
{
    /// <summary>
    /// The whole in-round HUD on sample data, for tuning <see cref="HudSettings"/>: hands and gear, worn gear, help/harm,
    /// vitals, alerts, the ability bar, the OOC column (its history open or closed), radio cards with an announcement,
    /// speech bubbles over two people with the compose box mid-line over a third, and a storage panel opened from the
    /// back slot. It is drawn at a chosen screen size and scaled to fit the window;
    /// scales, compact panels and the overlap push follow the settings live, as in Play. Nothing is wired to the game.
    /// </summary>
    public sealed class HudPreviewWindow : EditorWindow
    {
        public enum PreviewResolution { HD1080 = 0, HD720 = 1, QHD1440 = 2, Ultrawide = 3 }

        private const string OocStyle = "Assets/Content/Systems/UI/Comms/OocColumn/OocColumn.uss";
        private const string FeedStyle = "Assets/Content/Systems/UI/Comms/Feed/CommsFeed.uss";
        private const string SpeechStyle = "Assets/Content/Systems/UI/Comms/LocalSpeechBubbles/LocalSpeechBubble.uss";
        private const string RadioIcon = "Assets/Art/Icons/External/delapouite/radio-tower.svg";
        private const string Tokens = "Assets/Content/Systems/UI/Tokens/ui-tokens.uss";
        private const string HudPanelSettings = "Assets/Content/Systems/UI/Interactions/RadialInteractionMenu/HudOverlayPanelSettings.asset";
        private const string Ss3dTokens = "Assets/Content/Systems/UI/Tokens/ss3d-tokens.uss";
        private const string Ss3dTypography = "Assets/Content/Systems/UI/Tokens/ss3d-typography.uss";
        private const string GhostJump = "Assets/Content/Systems/Abilities/GhostJump.asset";
        private const string SampleIcons = "Assets/Art/Graphics/UI/Interactions/InteractionIcons/";

        private PreviewResolution _resolution;
        private bool _oocOpen = true;
        private bool _storageOpen = true;
        private VisualElement _stage;
        private Vector2 _fittedPanel;
        private VisualElement _frame;
        private VisualElement _layer;
        private MainHudView _hud;
        private AbilityBarView _abilities;
        private OocColumnView _ooc;
        private CommsFeedView _feed;
        private LocalSpeechBubbleView _speech;
        private bool _composeShown = true;
        private StoragePanelView _panel;
        private InventorySlot _backSlot;
        private Sprite _openIcon;
        private IVisualElementScheduledItem _refresh;
        private readonly List<UnityEngine.Object> _made = new();

        [MenuItem("SS3D/UI/Preview HUD")]
        public static void OpenWindow()
        {
            HudPreviewWindow window = GetWindow<HudPreviewWindow>();
            window.titleContent = new GUIContent("HUD · Visual Preview");
            window.minSize = new Vector2(800, 500);
            window.Show();
        }

        public void CreateGUI()
        {
            rootVisualElement.Clear();
            Toolbar toolbar = new();
            EnumField resolution = new(_resolution);
            resolution.RegisterValueChangedCallback(e => { _resolution = (PreviewResolution)e.newValue; Fit(); ShowSpeech(); });
            toolbar.Add(resolution);
            ToolbarToggle ooc = new() { text = "OOC history", value = _oocOpen };
            ooc.RegisterValueChangedCallback(e => { _oocOpen = e.newValue; RenderOoc(); });
            toolbar.Add(ooc);
            ToolbarToggle compose = new() { text = "Compose box", value = _composeShown };
            compose.RegisterValueChangedCallback(e => { _composeShown = e.newValue; ShowSpeech(); });
            toolbar.Add(compose);
            ToolbarToggle storage = new() { text = "Storage panel", value = _storageOpen };
            storage.RegisterValueChangedCallback(e => { _storageOpen = e.newValue; ShowPanel(); });
            toolbar.Add(storage);
            toolbar.Add(new ToolbarButton(() => SettingsService.OpenProjectSettings("Project/SS3D/UI/HUD")) { text = "HUD settings" });
            toolbar.Add(new ToolbarButton(Build) { text = "Rebuild" });
            toolbar.Add(new Label("Sample data · edits to HUD settings show live"));
            rootVisualElement.Add(toolbar);

            _stage = new VisualElement { name = "preview-stage" };
            _stage.style.flexGrow = 1;
            _stage.style.overflow = Overflow.Hidden;
            _stage.style.backgroundColor = Color.black;
            rootVisualElement.Add(_stage);
            _frame = new VisualElement { name = "reference-frame" };
            _frame.style.position = Position.Absolute;
            _frame.style.transformOrigin = new TransformOrigin(0, 0);
            _frame.style.overflow = Overflow.Hidden;
            _frame.style.backgroundColor = new Color(0.17f, 0.16f, 0.19f);
            // An editor window draws text with the advanced generator, which can't use the HUD's static font assets.
            _frame.style.unityTextGenerator = TextGeneratorType.Standard;
            _stage.Add(_frame);
            _stage.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            // An edited screen-size row in HUD settings resizes the panel, as it does in Play.
            _stage.schedule.Execute(() =>
            {
                if (PanelSize() == _fittedPanel) return;
                Fit();
                ShowSpeech();
            }).Every(250);
            Build();
        }

        private Vector2 ScreenSize() => _resolution switch
        {
            PreviewResolution.HD720 => new Vector2(1280, 720),
            PreviewResolution.QHD1440 => new Vector2(2560, 1440),
            PreviewResolution.Ultrawide => new Vector2(2560, 1080),
            _ => new Vector2(1920, 1080),
        };

        // The HUD panel's size on the chosen screen: the screen over the screen size's scale (HUD settings), as
        // PlayerDisplayApplier scales the shell panel in the game (the player's UI Scale left at 100 %).
        private Vector2 PanelSize()
        {
            Vector2 screen = ScreenSize();
            return screen / HudSettings.Current.ScreenScaleFor(screen.y);
        }

        private void Fit()
        {
            if (_frame == null) return;
            Vector2 size = PanelSize();
            _fittedPanel = size;
            _frame.style.width = size.x;
            _frame.style.height = size.y;
            float scale = Mathf.Min(_stage.contentRect.width / size.x, _stage.contentRect.height / size.y);
            if (float.IsNaN(scale) || scale <= 0) return;
            _frame.style.scale = new Scale(new Vector3(scale, scale, 1));
            _frame.style.left = (_stage.contentRect.width - size.x * scale) / 2;
            _frame.style.top = (_stage.contentRect.height - size.y * scale) / 2;
        }

        private void Build()
        {
            Teardown();
            _layer = new VisualElement { name = "hud-layer", pickingMode = PickingMode.Ignore };
            _layer.style.position = Position.Absolute;
            _layer.style.left = 0;
            _layer.style.top = 0;
            _layer.style.right = 0;
            _layer.style.bottom = 0;
            // What the game's HUD layer has: its panel's theme (the default font and controls), then the shell's sheets.
            PanelSettings hudPanel = AssetDatabase.LoadAssetAtPath<PanelSettings>(HudPanelSettings);
            if (hudPanel != null && hudPanel.themeStyleSheet != null) _layer.styleSheets.Add(hudPanel.themeStyleSheet);
            foreach (string path in new[] { Ss3dTokens, Ss3dTypography, Tokens })
            {
                StyleSheet sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (sheet != null) _layer.styleSheets.Add(sheet);
            }
            _frame.Add(_layer);
            HudLayout.SetScreen(_layer, true);

            BuildSpeech();
            BuildMainHud();
            BuildAbilities();
            BuildFeed();
            BuildOoc();
            ShowPanel();
            _refresh = _layer.schedule.Execute(Refresh).Every(250);
            Fit();
        }

        private void BuildMainHud()
        {
            MainHudAssetCatalog catalog = Resources.Load<MainHudAssetCatalog>("MainHudAssetCatalog");
            if (catalog == null)
            {
                _layer.Add(new Label("No MainHudAssetCatalog: run SS3D → Data → Rebuild All UI Catalogs."));
                return;
            }

            StyleSheet[] sheets =
            {
                catalog.MainHudStyle, catalog.AlertIconStackStyle, catalog.IntentModuleStyle, catalog.HandsGearStripStyle,
                catalog.EquipmentGridStyle, catalog.InventorySlotStyle,
            };
            _hud = new MainHudView(sheets, catalog.Icons, catalog.AlertIcons);
            _hud.Attach(_layer);
            _hud.ShowImmediate();

            _hud.SetHandContents(HandsGearStrip.HandSlot.Left, Icon("Fix"), "Wrench");
            _hud.SetHandContents(HandsGearStrip.HandSlot.Right, Icon("Honk"), "Bike horn");
            _hud.SetActiveHand(true);
            _hud.SetGearContents(HandsGearStrip.GearSlot.Back, Icon("ContainerStore"), "Backpack");
            _hud.SetGearContents(HandsGearStrip.GearSlot.Belt, Icon("Construct"), "Toolbelt");
            _hud.SetGearContents(HandsGearStrip.GearSlot.Id, Icon("Lock"), "ID card");
            // A pen in the left pocket, the right one empty: a pocket shows its one item like the belt (2026-12-16).
            _hud.SetGearContents(HandsGearStrip.GearSlot.PocketLeft, AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Icons/Rendered/Pen.png"), "Pen");
            _hud.SetEquipmentContents(EquipmentGrid.Slot.Head, Icon("Look"), "Hard hat");
            _hud.SetEquipmentContents(EquipmentGrid.Slot.Shirt, Icon("Reinforce"), "Jumpsuit");
            _hud.SetEquipmentContents(EquipmentGrid.Slot.Feet, Icon("Climb"), "Work boots");
            _hud.Equipment.SetExpanded(true);

            Sprite open = catalog.Icons.OpenStorage;
            _openIcon = open;
            foreach (HandsGearStrip.GearSlot slot in new[] { HandsGearStrip.GearSlot.Back, HandsGearStrip.GearSlot.Belt })
            {
                InventorySlot well = _hud.HandsGear.GetGearInventorySlot(slot);
                well.OpenButtonIcon = open;
                well.ShowOpenButton = true;
            }

            _backSlot = _hud.HandsGear.GetGearInventorySlot(HandsGearStrip.GearSlot.Back);
            _hud.SetAlertState(new AlertStackState { Hunger = AlertSeverity.Warning, LowPressure = AlertSeverity.Critical });

            VitalsColumn vitals = _layer.Q<VitalsColumn>();
            if (vitals != null)
            {
                VitalsPart[] parts = new VitalsPart[HealthConstants.ZoneCount];
                for (int i = 0; i < parts.Length; i++) parts[i].Color = new Color(0.25f, 0.85f, 0.3f);
                parts[parts.Length - 1].Color = new Color(0.95f, 0.75f, 0.2f);
                vitals.SetShown(true);
                vitals.SetHealth(VitalsHealthBand.Sore);
                vitals.SetBody(parts);
                vitals.SetInternals(VitalsInternals.Off);
            }
        }

        private void BuildAbilities()
        {
            AbilityBarAssetCatalog catalog = AssetDatabase.LoadAssetAtPath<AbilityBarAssetCatalog>(AbilityBarAssetPaths.Catalog);
            if (catalog == null) return;
            _abilities = new AbilityBarView();
            _abilities.Attach(_layer, catalog);
            // The living's bar in the top-left corner: the EVA switches, internals on, magboots and the helmet off; then
            // a panel ability, as a ghost's jump.
            AbilitySlotModel slots = new();
            slots.Add(new SampleSwitch(Switch("internals", "Internals", "Assets/Art/Icons/Alerts/internals.png"), true));
            slots.Add(new SampleSwitch(Switch("magboots", "Magboots", "Assets/Art/Icons/Alerts/magboots.png"), false));
            slots.Add(new SampleSwitch(Switch("helmet", "Helmet", "Assets/Art/Icons/Inventory/BeepHead.png"), false));
            AbilityDefinition ghost = AssetDatabase.LoadAssetAtPath<AbilityDefinition>(GhostJump);
            if (ghost != null) slots.Add(new SampleAbility(ghost, false));
            // Internals and magboots print their own keys, as in the game (AbilitySubSystem.KeyLabel).
            _abilities.Render(slots, slot => slot switch { 0 => "N", 1 => "G", _ => AbilitySlotModel.DefaultKeyLabel(slot) });
            _abilities.SetVisible(true);
        }

        private void BuildFeed()
        {
            _feed = new CommsFeedView(AssetDatabase.LoadAssetAtPath<StyleSheet>(FeedStyle), AssetDatabase.LoadAssetAtPath<VectorImage>(RadioIcon));
            _feed.Attach(_layer);
            _feed.PushRadio("COMMON", "Lena Grimaldi", "Anyone near medbay? Need a hand with the airlock.", new Color(0.3f, 0.8f, 0.4f));
            _feed.PushRadio("ENGINEERING", "Rory Lindqvist", "Power's back on the east wing.", new Color(0.95f, 0.65f, 0.2f));
            _feed.ShowAnnouncement("ALL-STATION", "All crew to the bridge for a briefing in five minutes.", "Lena Grimaldi", "Captain",
                Department.Command);

            ActionFeedModel actions = new();
            actions.Add(ActionMessageSubSystem.FormatColoured(ActionMessageKeys.PointAtThing, "Rory Lindqvist", "toolbox", null),
                ActionFeedKind.Routine, gesture: true, Time.time);
            actions.Add(ActionMessageSubSystem.FormatColoured(ActionMessageKeys.TakeOpen, "Kai Brandt", null, "wrench"),
                ActionFeedKind.Hostile, gesture: false, Time.time);
            for (int i = 0; i < 2; i++)
                actions.Add(ActionMessageSubSystem.FormatColoured(ActionMessageKeys.Hug, "Lena Grimaldi", "you", null),
                    ActionFeedKind.AimedAtYou, gesture: false, Time.time);
            actions.Add("Remove your headgear first.", ActionFeedKind.Refusal, gesture: false, Time.time);
            _feed.ShowActions(actions.Lines);
            // Once the banner is laid out, the feed moves down from under it.
            _layer.schedule.Execute(() => _feed?.Tick()).ExecuteLater(200);
        }

        // The Overlay layer's speech, under the HUD as in the round: subtitles over two people (bottom-left screen
        // coordinates, where LocalSpeechAnchor would put them), and the compose box over the player. The spots are
        // placed on a 1080p screen and scaled to the chosen one, so the people stay where they'd stand.
        private void BuildSpeech()
        {
            VisualElement host = new() { name = "local-speech-overlay", pickingMode = PickingMode.Ignore };
            host.style.position = Position.Absolute;
            host.style.left = 0;
            host.style.top = 0;
            host.style.right = 0;
            host.style.bottom = 0;
            _layer.Add(host);
            _speech = new LocalSpeechBubbleView(AssetDatabase.LoadAssetAtPath<StyleSheet>(SpeechStyle));
            _speech.Attach(host);
            ShowSpeech();
        }

        private void ShowSpeech()
        {
            if (_speech == null) return;
            Vector2 screen = PanelSize();
            float sx = screen.x / 1920f;
            float sy = screen.y / 1080f;
            _speech.ShowBubble(0, 700f * sx, 640f * sy, "Lena Grimaldi", "Has anyone seen my wrench? It was right here.", SpeechMode.Speak,
                AudibilityTier.Clear, 1f, 0, Department.Engineering);
            // Her older line, stacked a bubble higher (SpeechStacks does it by the bubble's height, which doesn't scale).
            _speech.ShowBubble(1, 700f * sx, (640f * sy) + 50f, "Lena Grimaldi", "Hello?", SpeechMode.Speak, AudibilityTier.Clear, 0.7f, 1,
                Department.Engineering);
            _speech.ShowBubble(2, 1250f * sx, 600f * sy, "Dr. Rory Lindqvist", "GET OUT OF MEDBAY", SpeechMode.Shout, AudibilityTier.Clear, 1f, 0,
                Department.Medical);
            _speech.HideBubblesFrom(3);
            if (_composeShown)
            {
                _speech.ShowDraft(960f * sx, 560f * sy, "You", SpeechMode.Speak);
                _speech.FillDraft("on my way, hold on");
            }
            else
            {
                _speech.HideDraft();
            }
        }

        private void BuildOoc()
        {
            _ooc = new OocColumnView(AssetDatabase.LoadAssetAtPath<StyleSheet>(OocStyle)) { CanReply = _ => false };
            _ooc.Attach(_layer);
            _ooc.SetShown(true);
            _ooc.SetTabPosition(PlayerDisplaySettings.DefaultOocColumnTabPosition);
            _ooc.SetOptions(OocColumnFilter.None, true);
            RenderOoc();
        }

        private void RenderOoc()
        {
            if (_ooc == null) return;
            const string Pointed = "Rory Lindqvist is pointing at the toolbox.";
            const string Spoken = "Has anyone seen my wrench?";
            const string Radioed = "plasma leak in the turbine hall";
            const string RadioChannel = "Assets/Content/Data/Comms/Channels/Engineering.asset";
            string[] said =
            {
                "anyone know where the disk is kept on this map?", "sorry, lagged", "brb, doorbell",
                "who keeps bolting the bridge doors", "the round ends in 5 minutes", "gg all, that was a fun one",
                "is there a wiki page for the chem dispenser?", "medbay is on fire again", "anyone want to play clown",
                "nice shot with the extinguisher", "how do I open my backpack?", "click the little grid in its corner",
                "thanks!", Spoken, Radioed, "anyone seen the captain", "he went to the bar", Pointed, "of course he did",
            };
            OocChannel[] channels = { OocChannel.Ooc, OocChannel.Looc, OocChannel.Ooc, OocChannel.Admin, OocChannel.Dead };
            string[] names = { "JOHN", "LARS VAN-DIJK", "HENK", "KAI", "ROSA" };
            List<OocColumnModel.Shown> shown = new();
            int count = _oocOpen ? said.Length : 3;
            for (int i = said.Length - count; i < said.Length; i++)
            {
                OocChatMessage message = said[i] switch
                {
                    Pointed => new OocChatMessage { Channel = OocChannel.Action, Text = Pointed },
                    Spoken => new OocChatMessage { Channel = OocChannel.Local, Character = "Lena Grimaldi", Text = Spoken },
                    Radioed => HeardLines.Radio(new CommsMessage { Sender = "Marcus Voss", Text = Radioed }, "Engineering", AssetDatabase.LoadAssetAtPath<CommsChannel>(RadioChannel).Color),
                    _ => new OocChatMessage { Channel = channels[i % channels.Length], Sender = names[i % names.Length], Text = said[i] },
                };
                message.Id = i + 1;
                shown.Add(new OocColumnModel.Shown(message, 1f));
            }

            _ooc.SetOpen(_oocOpen);
            _ooc.Render(shown);
        }

        /// <summary>The backpack's panel, over the back slot as StoragePanelLayout puts it, in the storage panels' frame.</summary>
        private void ShowPanel()
        {
            _panel?.RemoveFromHierarchy();
            _panel = null;
            if (_backSlot != null) _backSlot.OpenButtonActive = _storageOpen;
            StoragePanelAssetCatalog catalog = Resources.Load<StoragePanelAssetCatalog>(StoragePanelAssetPaths.ResourcesCatalogName);
            if (!_storageOpen || _layer == null || catalog == null || _backSlot == null) return;

            HudFrame frame = HudFrame.Screen(_layer, HudElement.StoragePanels, HudPush.None);
            if (!frame.styleSheets.Contains(catalog.StoragePanelStyle))
            {
                frame.styleSheets.Add(catalog.StoragePanelStyle);
                frame.styleSheets.Add(catalog.InventorySlotStyle);
            }

            _panel = new StoragePanelView(_openIcon)
            {
                Anchor = _backSlot,
                Compact = HudSettings.Current.CompactStoragePanels,
            };
            _panel.style.position = Position.Absolute;
            _panel.ShowSample("Backpack", new Vector2Int(6, 3), new[] { Icon("Eat"), Icon("Inject"), Icon("Fix"), Icon("Music") });
            _panel.RegisterCallback<GeometryChangedEvent>(_ => PlacePanel());
            frame.Add(_panel);
        }

        private void PlacePanel()
        {
            if (_panel?.parent == null || _backSlot?.panel == null) return;
            VisualElement frame = _panel.parent;
            Rect slot = frame.WorldToLocal(_backSlot.worldBound);
            Rect screen = new(0f, 0f, frame.layout.width, frame.layout.height);
            Vector2 position = StoragePanelPlacement.Place(slot.center.x, slot, StoragePanelPlacement.SlotGapPx, _panel.layout.size, screen, null);
            _panel.style.left = position.x;
            _panel.style.top = position.y;
            _panel.RefreshTether();
        }

        /// <summary>Four times a second: what HudSettings changes that the HUD doesn't pick up by itself.</summary>
        private void Refresh()
        {
            if (_panel == null) return;
            bool compact = HudSettings.Current.CompactStoragePanels;
            if (_panel.Compact != compact) _panel.Compact = compact;
            PlacePanel();
        }

        private void Teardown()
        {
            _refresh?.Pause();
            _refresh = null;
            _hud?.Detach();
            _abilities?.Detach();
            _ooc?.Detach();
            _feed?.Detach();
            _speech?.Detach();
            _speech = null;
            _hud = null;
            _abilities = null;
            _ooc = null;
            _feed = null;
            _panel = null;
            _backSlot = null;
            if (_layer != null)
            {
                HudLayout.SetScreen(_layer, false);
                _layer.RemoveFromHierarchy();
                _layer = null;
            }

            foreach (UnityEngine.Object made in _made)
                if (made != null) DestroyImmediate(made);
            _made.Clear();
        }

        private static Sprite Icon(string name) => AssetDatabase.LoadAssetAtPath<Sprite>(SampleIcons + name + ".png");

        private AbilityDefinition Switch(string id, string name, string spritePath)
        {
            AbilityDefinition definition = CreateInstance<AbilityDefinition>();
            definition.hideFlags = HideFlags.HideAndDontSave;
            definition.Configure("preview-" + id, name, string.Empty, null, AssetDatabase.LoadAssetAtPath<Sprite>(spritePath));
            _made.Add(definition);
            return definition;
        }

        private void OnDisable() => Teardown();

        private sealed class SampleAbility : IAbilitySource
        {
            public SampleAbility(AbilityDefinition definition, bool active)
            {
                Definition = definition;
                IsActive = active;
            }

            public event Action StateChanged
            {
                add { }
                remove { }
            }

            public AbilityDefinition Definition { get; }

            public bool IsActive { get; }

            public bool IsLocked => false;

            public UnityEngine.InputSystem.InputAction Hotkey => null;

            public void Activate()
            {
            }
        }

        private sealed class SampleSwitch : IAbilitySwitch
        {
            public SampleSwitch(AbilityDefinition definition, bool on)
            {
                Definition = definition;
                IsActive = on;
            }

            public event Action StateChanged
            {
                add { }
                remove { }
            }

            public AbilityDefinition Definition { get; }

            public bool IsActive { get; }

            public bool IsLocked => false;

            public UnityEngine.InputSystem.InputAction Hotkey => null;

            public void Activate()
            {
            }
        }
    }
}
#endif
