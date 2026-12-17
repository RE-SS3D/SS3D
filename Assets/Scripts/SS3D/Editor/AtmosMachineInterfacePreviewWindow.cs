#if UNITY_EDITOR
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Bindings;
using SS3D.UI.MachineInterface.Components;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Editor
{
    public class AtmosMachineInterfacePreviewWindow : EditorWindow
    {
        private enum PreviewPanel
        {
            AirAlarm,
            Scrubber,
            Vent,
            Pump,
            Filter,
            Mixer,
            Meter,
        }

        private PreviewPanel _panel = PreviewPanel.AirAlarm;
        private TemplateContainer _panelRoot;
        private VisualElement _root;
        private bool _stylesApplied;

        private AirAlarmInterfaceBinder _airAlarmBinder;
        private ScrubberInterfaceBinder _scrubberBinder;
        private VentInterfaceBinder _ventBinder;

        private PumpInterfaceBinder _pumpBinder;
        private FilterInterfaceBinder _filterBinder;
        private MixerInterfaceBinder _mixerBinder;
        private MeterInterfaceBinder _meterBinder;

        private AirAlarmInterfaceViewModel _airAlarmModel = AirAlarmInterfaceViewModel.CreateNormal();
        private ScrubberInterfaceViewModel _scrubberModel = ScrubberInterfaceViewModel.CreateFiltering();
        private VentInterfaceViewModel _ventModel = VentInterfaceViewModel.CreateIdle();
        private PumpInterfaceViewModel _pumpModel = PumpInterfaceViewModel.CreateIdle();
        private FilterInterfaceViewModel _filterModel = FilterInterfaceViewModel.CreatePreview(FilterScenario.Filtering);
        private MixerInterfaceViewModel _mixerModel = MixerInterfaceViewModel.CreatePreview(MixerScenario.Mixing);
        private MeterInterfaceViewModel _meterModel = MeterInterfaceViewModel.CreatePreview(MeterScenario.Nominal);

        [MenuItem("SS3D/Machine Interface/Preview Air Alarm Panel")]
        public static void OpenAirAlarm()
        {
            Open(PreviewPanel.AirAlarm);
        }

        [MenuItem("SS3D/Machine Interface/Preview Scrubber Panel")]
        public static void OpenScrubber()
        {
            Open(PreviewPanel.Scrubber);
        }

        [MenuItem("SS3D/Machine Interface/Preview Vent Panel")]
        public static void OpenVent()
        {
            Open(PreviewPanel.Vent);
        }

        [MenuItem("SS3D/Machine Interface/Preview Filter Panel")]
        public static void OpenFilter()
        {
            Open(PreviewPanel.Filter);
        }

        [MenuItem("SS3D/Machine Interface/Preview Mixer Panel")]
        public static void OpenMixer()
        {
            Open(PreviewPanel.Mixer);
        }

        [MenuItem("SS3D/Machine Interface/Preview Meter Panel")]
        public static void OpenMeter()
        {
            Open(PreviewPanel.Meter);
        }

        [MenuItem("SS3D/Machine Interface/Preview Pump Panel")]
        public static void OpenPump()
        {
            Open(PreviewPanel.Pump);
        }

        private static void Open(PreviewPanel panel)
        {
            AtmosMachineInterfacePreviewWindow window = GetWindow<AtmosMachineInterfacePreviewWindow>();
            window._panel = panel;
            window.titleContent = new GUIContent(GetTitle(panel));
            window.minSize = new Vector2(900, 760);
            window.RebuildPanel();
            window.Show();
        }

        private void CreateGUI()
        {
            _root = rootVisualElement;
            _root.style.flexGrow = 1;
            _root.style.backgroundColor = new Color(0.04f, 0.04f, 0.05f);

            ApplyDocumentStyles(_root);
            BuildToolbar();
            RebuildPanel();
        }

        private void BuildToolbar()
        {
            VisualElement existing = _root.Q<VisualElement>("preview-toolbar");
            existing?.RemoveFromHierarchy();

            VisualElement toolbar = new();
            toolbar.name = "preview-toolbar";
            toolbar.style.flexDirection = FlexDirection.Row;
            toolbar.style.flexWrap = Wrap.Wrap;
            toolbar.style.paddingLeft = 8;
            toolbar.style.paddingRight = 8;
            toolbar.style.paddingTop = 8;
            toolbar.style.paddingBottom = 8;

            toolbar.Add(CreatePanelButton("Air Alarm", PreviewPanel.AirAlarm));
            toolbar.Add(CreatePanelButton("Scrubber", PreviewPanel.Scrubber));
            toolbar.Add(CreatePanelButton("Vent", PreviewPanel.Vent));
            toolbar.Add(CreatePanelButton("Pump", PreviewPanel.Pump));
            toolbar.Add(CreatePanelButton("Filter", PreviewPanel.Filter));
            toolbar.Add(CreatePanelButton("Mixer", PreviewPanel.Mixer));
            toolbar.Add(CreatePanelButton("Meter", PreviewPanel.Meter));
            toolbar.Add(CreateActionButton("Toggle ID Access", ToggleAccess));
            toolbar.Add(CreateActionButton("Select Device", CycleSelectedDevice));

            foreach (Button scenarioButton in CreateScenarioButtons())
            {
                toolbar.Add(scenarioButton);
            }

            _root.Insert(0, toolbar);
        }

        private Button CreatePanelButton(string label, PreviewPanel panel)
        {
            Button button = new(() =>
            {
                _panel = panel;
                titleContent = new GUIContent(GetTitle(panel));
                RebuildPanel();
            })
            { text = label };
            button.style.marginRight = 6;
            button.style.marginBottom = 6;
            return button;
        }

        private Button CreateActionButton(string label, System.Action action)
        {
            Button button = new(action) { text = label };
            button.style.marginRight = 6;
            button.style.marginBottom = 6;
            return button;
        }

        private Button[] CreateScenarioButtons()
        {
            return _panel switch
            {
                PreviewPanel.AirAlarm => new[]
                {
                    CreateScenarioButton("Normal", () => SetAirAlarmScenario(AirAlarmInterfaceViewModel.CreateNormal())),
                    CreateScenarioButton("Warning", () => SetAirAlarmScenario(AirAlarmInterfaceViewModel.CreateWarning())),
                    CreateScenarioButton("Danger", () => SetAirAlarmScenario(AirAlarmInterfaceViewModel.CreateDanger())),
                },
                PreviewPanel.Scrubber => new[]
                {
                    CreateScenarioButton("Filtering", () => SetScrubberScenario(ScrubberInterfaceViewModel.CreateFiltering())),
                    CreateScenarioButton("Idle", () => SetScrubberScenario(ScrubberInterfaceViewModel.CreateIdle())),
                    CreateScenarioButton("Overload", () => SetScrubberScenario(ScrubberInterfaceViewModel.CreateOverloaded())),
                    CreateScenarioButton("Fault", () => SetScrubberScenario(ScrubberInterfaceViewModel.CreateFault())),
                },
                PreviewPanel.Filter => new[]
                {
                    CreateScenarioButton("Idle", () => SetFilterScenario(FilterScenario.Idle)),
                    CreateScenarioButton("Filtering", () => SetFilterScenario(FilterScenario.Filtering)),
                    CreateScenarioButton("Stalled", () => SetFilterScenario(FilterScenario.Stalled)),
                },
                PreviewPanel.Mixer => new[]
                {
                    CreateScenarioButton("Idle", () => SetMixerScenario(MixerScenario.Idle)),
                    CreateScenarioButton("Mixing", () => SetMixerScenario(MixerScenario.Mixing)),
                    CreateScenarioButton("Stopped", () => SetMixerScenario(MixerScenario.Stopped)),
                },
                PreviewPanel.Meter => new[]
                {
                    CreateScenarioButton("Nominal", () => SetMeterScenario(MeterScenario.Nominal)),
                    CreateScenarioButton("High", () => SetMeterScenario(MeterScenario.NearRating)),
                    CreateScenarioButton("Over", () => SetMeterScenario(MeterScenario.Overpressure)),
                    CreateScenarioButton("Toxic", () => SetMeterScenario(MeterScenario.Contaminated)),
                    CreateScenarioButton("Vacuum", () => SetMeterScenario(MeterScenario.Vacuum)),
                },
                PreviewPanel.Pump => new[]
                {
                    CreateScenarioButton("Idle", () => SetPumpScenario(PumpInterfaceViewModel.CreateIdle())),
                    CreateScenarioButton("Pumping", () => SetPumpScenario(PumpInterfaceViewModel.CreatePumping())),
                    CreateScenarioButton("Starved", () => SetPumpScenario(PumpInterfaceViewModel.CreateStarved())),
                    CreateScenarioButton("Fault", () => SetPumpScenario(PumpInterfaceViewModel.CreateFault())),
                },
                PreviewPanel.Vent => new[]
                {
                    CreateScenarioButton("Idle", () => SetVentScenario(VentInterfaceViewModel.CreateIdle())),
                    CreateScenarioButton("Pressurize", () => SetVentScenario(VentInterfaceViewModel.CreatePressurizing())),
                    CreateScenarioButton("Depressurize", () => SetVentScenario(VentInterfaceViewModel.CreateDepressurizing())),
                    CreateScenarioButton("Fault", () => SetVentScenario(VentInterfaceViewModel.CreateFault())),
                },
                _ => new[]
                {
                    CreateScenarioButton("Normal", () => SetAirAlarmScenario(AirAlarmInterfaceViewModel.CreateNormal())),
                    CreateScenarioButton("Warning", () => SetAirAlarmScenario(AirAlarmInterfaceViewModel.CreateWarning())),
                    CreateScenarioButton("Danger", () => SetAirAlarmScenario(AirAlarmInterfaceViewModel.CreateDanger())),
                },
            };
        }

        private Button CreateScenarioButton(string label, System.Action action)
        {
            Button button = new(action) { text = label };
            button.style.marginRight = 6;
            button.style.marginBottom = 6;
            return button;
        }

        private void ToggleAccess()
        {
            switch (_panel)
            {
                case PreviewPanel.AirAlarm:
                    _airAlarmModel.AccessGranted = !_airAlarmModel.AccessGranted;
                    _airAlarmBinder?.Bind(_airAlarmModel);
                    break;
                case PreviewPanel.Scrubber:
                    _scrubberModel.AccessGranted = !_scrubberModel.AccessGranted;
                    _scrubberBinder?.Bind(_scrubberModel);
                    break;
                case PreviewPanel.Filter:
                    _filterModel.AccessGranted = !_filterModel.AccessGranted;
                    _filterBinder?.Bind(_filterModel);
                    break;
                case PreviewPanel.Mixer:
                    _mixerModel.AccessGranted = !_mixerModel.AccessGranted;
                    _mixerBinder?.Bind(_mixerModel);
                    break;
                case PreviewPanel.Pump:
                    _pumpModel.AccessGranted = !_pumpModel.AccessGranted;
                    _pumpBinder?.Bind(_pumpModel);
                    break;
                case PreviewPanel.Vent:
                    _ventModel.AccessGranted = !_ventModel.AccessGranted;
                    _ventBinder?.Bind(_ventModel);
                    break;
                default:
                    _airAlarmModel.AccessGranted = !_airAlarmModel.AccessGranted;
                    _airAlarmBinder?.Bind(_airAlarmModel);
                    break;
            }
        }

        private void CycleSelectedDevice()
        {
            if (_panel != PreviewPanel.AirAlarm || _airAlarmModel.ConnectedDevices.Count == 0)
            {
                return;
            }

            int currentIndex = _airAlarmModel.ConnectedDevices.FindIndex(d => d.Id == _airAlarmModel.SelectedDeviceId);
            int nextIndex = (currentIndex + 1) % (_airAlarmModel.ConnectedDevices.Count + 1);
            _airAlarmModel.SelectedDeviceId = nextIndex >= _airAlarmModel.ConnectedDevices.Count
                ? null
                : _airAlarmModel.ConnectedDevices[nextIndex].Id;
            _airAlarmBinder?.Bind(_airAlarmModel);
        }

        private void WireAirAlarmPreviewBinder(AirAlarmInterfaceBinder binder)
        {
            binder.BoolControlChanged += (controlId, isOn) =>
            {
                AirAlarmInterfaceInteractionLogic.ApplyBool(_airAlarmModel, controlId, isOn);
                binder.Bind(_airAlarmModel);
            };

            binder.NumericControlChanged += (controlId, delta) =>
            {
                AirAlarmInterfaceInteractionLogic.ApplyNumeric(_airAlarmModel, controlId, delta);
                binder.Bind(_airAlarmModel);
            };

            binder.ActionControlChanged += (controlId, value) =>
            {
                if (controlId == MachineInterfaceControlIds.Atmos.ReadId)
                {
                    if (_airAlarmModel.AccessGranted)
                    {
                        _airAlarmModel.AccessGranted = false;
                        _airAlarmModel.AccessScanning = false;
                        _airAlarmModel.AccessDenied = false;
                        _airAlarmModel.SelectedDeviceId = null;
                    }
                    else if (!_airAlarmModel.AccessScanning)
                    {
                        _airAlarmModel.AccessScanning = true;
                        _airAlarmModel.AccessDenied = false;
                        _airAlarmModel.AccessGranted = true;
                        _airAlarmModel.AccessScanning = false;
                        _airAlarmModel.AccessDenied = false;
                    }
                }
                else
                {
                    AirAlarmInterfaceInteractionLogic.ApplyAction(_airAlarmModel, controlId, value);
                }

                binder.Bind(_airAlarmModel);
            };
        }

        private void SetAirAlarmScenario(AirAlarmInterfaceViewModel model)
        {
            model.AccessGranted = _airAlarmModel.AccessGranted;
            model.SelectedDeviceId = _airAlarmModel.SelectedDeviceId;
            _airAlarmModel = model;
            _airAlarmBinder?.Bind(_airAlarmModel);
        }

        private void SetScrubberScenario(ScrubberInterfaceViewModel model)
        {
            model.AccessGranted = _scrubberModel.AccessGranted;
            _scrubberModel = model;
            _scrubberBinder?.Bind(_scrubberModel);
        }

        private void SetFilterScenario(FilterScenario scenario)
        {
            bool granted = _filterModel.AccessGranted;
            _filterModel = FilterInterfaceViewModel.CreatePreview(scenario);
            _filterModel.AccessGranted = granted;
            _filterBinder?.Bind(_filterModel);
        }

        private void SetMixerScenario(MixerScenario scenario)
        {
            bool granted = _mixerModel.AccessGranted;
            _mixerModel = MixerInterfaceViewModel.CreatePreview(scenario);
            _mixerModel.AccessGranted = granted;
            _mixerBinder?.Bind(_mixerModel);
        }

        private void SetMeterScenario(MeterScenario scenario)
        {
            _meterModel = MeterInterfaceViewModel.CreatePreview(scenario);
            _meterBinder?.Bind(_meterModel);
        }

        private void SetPumpScenario(PumpInterfaceViewModel model)
        {
            model.AccessGranted = _pumpModel.AccessGranted;
            _pumpModel = model;
            _pumpBinder?.Bind(_pumpModel);
        }

        private void SetVentScenario(VentInterfaceViewModel model)
        {
            model.AccessGranted = _ventModel.AccessGranted;
            _ventModel = model;
            _ventBinder?.Bind(_ventModel);
        }

        private void RebuildPanel()
        {
            _panelRoot?.RemoveFromHierarchy();

            string templatePath = _panel switch
            {
                PreviewPanel.Scrubber => "Assets/Content/Systems/UI/MachineInterface/Templates/ScrubberUnitInterface.uxml",
                PreviewPanel.Vent => "Assets/Content/Systems/UI/MachineInterface/Templates/VentUnitInterface.uxml",
                PreviewPanel.Pump => "Assets/Content/Systems/UI/MachineInterface/Templates/PumpUnitInterface.uxml",
                PreviewPanel.Filter => MachineUiAssetPaths.FilterTemplate,
                PreviewPanel.Mixer => MachineUiAssetPaths.MixerTemplate,
                PreviewPanel.Meter => MachineUiAssetPaths.MeterTemplate,
                _ => "Assets/Content/Systems/UI/MachineInterface/Templates/AirAlarmInterface.uxml",
            };

            VisualTreeAsset template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(templatePath);
            _panelRoot = template != null ? template.CloneTree() : new TemplateContainer();

            DiegeticDeviceShell shell = _panelRoot.Q<DiegeticDeviceShell>("device-shell");
            ApplyPanelStyles(_panelRoot, shell, templatePath);
            _panelRoot.style.alignSelf = Align.Center;
            _panelRoot.style.flexShrink = 1;
            _panelRoot.style.maxHeight = Length.Percent(100);
            _panelRoot.style.marginTop = 16;
            _root.Add(_panelRoot);

            switch (_panel)
            {
                case PreviewPanel.Scrubber:
                    _scrubberBinder = new ScrubberInterfaceBinder(_panelRoot);
                    _scrubberBinder.Bind(_scrubberModel);
                    break;
                case PreviewPanel.Vent:
                    _ventBinder = new VentInterfaceBinder(_panelRoot);
                    _ventBinder.Bind(_ventModel);
                    break;
                case PreviewPanel.Filter:
                    _filterBinder = new FilterInterfaceBinder(_panelRoot);
                    _filterBinder.Bind(_filterModel);
                    break;
                case PreviewPanel.Mixer:
                    _mixerBinder = new MixerInterfaceBinder(_panelRoot);
                    _mixerBinder.Bind(_mixerModel);
                    break;
                case PreviewPanel.Meter:
                    _meterBinder = new MeterInterfaceBinder(_panelRoot);
                    _meterBinder.Bind(_meterModel);
                    break;
                case PreviewPanel.Pump:
                    _pumpBinder = new PumpInterfaceBinder(_panelRoot);
                    _pumpBinder.Bind(_pumpModel);
                    break;
                default:
                    _airAlarmBinder = new AirAlarmInterfaceBinder(_panelRoot);
                    WireAirAlarmPreviewBinder(_airAlarmBinder);
                    _airAlarmBinder.Bind(_airAlarmModel);
                    break;
            }

            BuildToolbar();
        }

        private void ApplyDocumentStyles(VisualElement documentRoot)
        {
            if (_stylesApplied)
            {
                return;
            }

            AddStyleSheet(
                documentRoot,
                "Assets/Content/Systems/UI/MachineInterface/MachineInterfaceTheme.uss",
                "Assets/Content/Systems/UI/Tokens/ss3d-tokens.uss",
                "Assets/Content/Systems/UI/Tokens/ss3d-typography.uss",
                "Assets/Content/Systems/UI/MachineInterface/Tokens/diegetic-tokens.uss",
                "Assets/Content/Systems/UI/MachineInterface/Tokens/diegetic-tones.uss");

            _stylesApplied = true;
        }

        private static void ApplyPanelStyles(TemplateContainer panel, DiegeticDeviceShell shell, string templatePath)
        {
            string templateUss = templatePath.Replace(".uxml", ".uss");
            string[] sharedPaths =
            {
                templateUss,
                "Assets/Content/Systems/UI/MachineInterface/Components/DiegeticDeviceShell.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/StatusDot.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/ConnectionStatusRow.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/DeviceIdentityBlock.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/GlanceableStatusChip.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/PanelSection.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/ReadoutMetricTile.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/GasBarRow.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/AtmosIdReaderRow.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/PresetModeButton.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/ConnectedDeviceRow.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/AirAlarmDeviceDetailPanel.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/PressureFlowReadout.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/ToggleSwitch.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/CompactFilterToggle.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/NumericStepper.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/SteelButton.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/StatusBadge.uss",
                "Assets/Content/Systems/UI/MachineInterface/Components/DeviceFooter.uss",
            };

            AddStyleSheets(panel, sharedPaths);

            if (shell == null)
            {
                return;
            }

            AddStyleSheets(shell, sharedPaths);
            if (shell.ScreenContent != null)
            {
                AddStyleSheets(shell.ScreenContent, sharedPaths);
            }
        }

        private static void AddStyleSheets(VisualElement target, params string[] stylePaths)
        {
            foreach (string path in stylePaths)
            {
                AddStyleSheet(target, path);
            }
        }

        private static void AddStyleSheet(VisualElement target, params string[] stylePaths)
        {
            foreach (string path in stylePaths)
            {
                StyleSheet styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (styleSheet != null && !target.styleSheets.Contains(styleSheet))
                {
                    target.styleSheets.Add(styleSheet);
                }
            }
        }

        private static string GetTitle(PreviewPanel panel)
        {
            return panel switch
            {
                PreviewPanel.Scrubber => "Scrubber Unit",
                PreviewPanel.Vent => "Vent Unit",
                PreviewPanel.Pump => "Pump Unit",
                PreviewPanel.Filter => "Filter Unit",
                PreviewPanel.Mixer => "Mixer Unit",
                PreviewPanel.Meter => "Gas Meter",
                _ => "Air Alarm",
            };
        }
    }
}
#endif
