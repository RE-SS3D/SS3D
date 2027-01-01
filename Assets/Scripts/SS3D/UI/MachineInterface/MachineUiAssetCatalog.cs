using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Committed resolved refs for machine UI. Rebuild via
    /// <c>SS3D → Data → Rebuild All UI Catalogs</c> from <see cref="MachineUiAssetPaths"/>.
    /// Loaded at runtime with <c>Resources.Load</c>.
    /// </summary>
    [CreateAssetMenu(
        fileName = MachineUiAssetPaths.ResourcesCatalogName,
        menuName = "SS3D/UI/Machine UI Asset Catalog")]
    public sealed class MachineUiAssetCatalog : ScriptableObject
    {
        [SerializeField]
        private PanelSettings _panelSettings;

        [SerializeField]
        private StyleSheet _machineWindowStyle;

        [SerializeField]
        private StyleSheet _ss3dTokensStyle;

        [SerializeField]
        private StyleSheet _ss3dTypographyStyle;

        [SerializeField]
        private StyleSheet _diegeticTokensStyle;

        [SerializeField]
        private StyleSheet _diegeticTonesStyle;

        [SerializeField]
        private VisualTreeAsset _apcTemplate;

        [SerializeField]
        private StyleSheet _apcTemplateStyle;

        [SerializeField]
        private StyleSheet[] _apcComponentStyles;

        [SerializeField]
        private VisualTreeAsset _smesTemplate;

        [SerializeField]
        private StyleSheet _smesTemplateStyle;

        [SerializeField]
        private StyleSheet[] _smesComponentStyles;

        [SerializeField]
        private VisualTreeAsset _vendingTemplate;

        [SerializeField]
        private StyleSheet _vendingTemplateStyle;

        [SerializeField]
        private StyleSheet[] _vendingComponentStyles;

        [SerializeField]
        private VisualTreeAsset _idConsoleTemplate;

        [SerializeField]
        private StyleSheet _idConsoleTemplateStyle;

        [SerializeField]
        private VisualTreeAsset _gasPumpTemplate;

        [SerializeField]
        private StyleSheet _gasPumpTemplateStyle;

        [SerializeField]
        private StyleSheet[] _gasPumpComponentStyles;

        [SerializeField]
        private VisualTreeAsset _airAlarmTemplate;

        [SerializeField]
        private StyleSheet _airAlarmTemplateStyle;

        [SerializeField]
        private StyleSheet[] _airAlarmComponentStyles;

        [SerializeField]
        private VisualTreeAsset _scrubberTemplate;

        [SerializeField]
        private StyleSheet _scrubberTemplateStyle;

        [SerializeField]
        private StyleSheet[] _scrubberComponentStyles;

        [SerializeField]
        private VisualTreeAsset _ventTemplate;

        [SerializeField]
        private StyleSheet _ventTemplateStyle;

        [SerializeField]
        private StyleSheet[] _ventComponentStyles;

        [SerializeField]
        private VisualTreeAsset _filterTemplate;

        [SerializeField]
        private StyleSheet _filterTemplateStyle;

        [SerializeField]
        private StyleSheet[] _filterComponentStyles;

        [SerializeField]
        private VisualTreeAsset _mixerTemplate;

        [SerializeField]
        private StyleSheet _mixerTemplateStyle;

        [SerializeField]
        private StyleSheet[] _mixerComponentStyles;

        [SerializeField]
        private VisualTreeAsset _meterTemplate;

        [SerializeField]
        private StyleSheet _meterTemplateStyle;

        [SerializeField]
        private StyleSheet[] _meterComponentStyles;

        [SerializeField]
        private VisualTreeAsset _disposalUnitTemplate;

        [SerializeField]
        private StyleSheet _disposalUnitTemplateStyle;

        [SerializeField]
        private StyleSheet[] _disposalUnitComponentStyles;

        [SerializeField]
        private VisualTreeAsset _gravityGeneratorTemplate;

        [SerializeField]
        private StyleSheet _gravityGeneratorTemplateStyle;

        [SerializeField]
        private StyleSheet[] _gravityGeneratorComponentStyles;

        [SerializeField]
        private VisualTreeAsset _generatorTemplate;

        [SerializeField]
        private StyleSheet _generatorTemplateStyle;

        [SerializeField]
        private StyleSheet[] _generatorComponentStyles;

        [SerializeField]
        private VisualTreeAsset _gasAnalyzerTemplate;

        [SerializeField]
        private StyleSheet _gasAnalyzerTemplateStyle;

        [SerializeField]
        private StyleSheet[] _gasAnalyzerComponentStyles;

        [SerializeField]
        private VisualTreeAsset _reagentDispenserTemplate;

        [SerializeField]
        private StyleSheet _reagentDispenserTemplateStyle;

        [SerializeField]
        private StyleSheet[] _reagentDispenserComponentStyles;

        [SerializeField]
        private VisualTreeAsset _biogeneratorTemplate;

        [SerializeField]
        private VisualTreeAsset _seedExtractorTemplate;

        [SerializeField]
        private VisualTreeAsset _plantAnalyzerTemplate;

        [SerializeField]
        private StyleSheet _botanyTemplateStyle;

        [SerializeField]
        private VisualTreeAsset _chemicalHeaterTemplate;

        [SerializeField]
        private VisualTreeAsset _chemMasterTemplate;

        [SerializeField]
        private StyleSheet _chemMachinesTemplateStyle;

        [SerializeField]
        private VisualTreeAsset _destinationTaggerTemplate;

        [SerializeField]
        private StyleSheet _destinationTaggerTemplateStyle;

        [SerializeField]
        private StyleSheet[] _destinationTaggerComponentStyles;

        [SerializeField]
        private VisualTreeAsset _canisterTemplate;

        [SerializeField]
        private StyleSheet _canisterTemplateStyle;

        [SerializeField]
        private StyleSheet[] _canisterComponentStyles;

        [SerializeField]
        private VisualTreeAsset _operativeUplinkTemplate;

        [SerializeField]
        private StyleSheet _operativeUplinkTemplateStyle;

        [SerializeField]
        private StyleSheet[] _operativeUplinkComponentStyles;

        [SerializeField]
        private VisualTreeAsset _healthScannerTemplate;

        [SerializeField]
        private StyleSheet _healthScannerTemplateStyle;

        [SerializeField]
        private StyleSheet[] _healthScannerComponentStyles;

        [SerializeField]
        private VisualTreeAsset _wirePanelTemplate;

        [SerializeField]
        private StyleSheet _wirePanelTemplateStyle;

        [SerializeField]
        private VisualTreeAsset _handLabelerTemplate;

        [SerializeField]
        private StyleSheet _handLabelerTemplateStyle;

        [SerializeField]
        private VisualTreeAsset _photocopierTemplate;

        [SerializeField]
        private StyleSheet _photocopierTemplateStyle;

        [SerializeField]
        private VisualTreeAsset _machinePanelTemplate;

        [SerializeField]
        private StyleSheet _machinePanelTemplateStyle;

        [SerializeField]
        private VisualTreeAsset _supermatterMonitorTemplate;

        [SerializeField]
        private StyleSheet _supermatterMonitorTemplateStyle;

        [SerializeField]
        private VisualTreeAsset _commsConsoleTemplate;

        [SerializeField]
        private StyleSheet _commsConsoleTemplateStyle;

        public PanelSettings PanelSettings => _panelSettings;
        public StyleSheet MachineWindowStyle => _machineWindowStyle;
        public StyleSheet Ss3dTokensStyle => _ss3dTokensStyle;
        public StyleSheet Ss3dTypographyStyle => _ss3dTypographyStyle;
        public StyleSheet DiegeticTokensStyle => _diegeticTokensStyle;
        public StyleSheet DiegeticTonesStyle => _diegeticTonesStyle;

        public MachineUiCatalogAssets ToCatalogAssets()
        {
            return new MachineUiCatalogAssets
            {
                ApcTemplate = _apcTemplate,
                ApcTemplateStyle = _apcTemplateStyle,
                ApcComponentStyles = _apcComponentStyles,
                SmesTemplate = _smesTemplate,
                SmesTemplateStyle = _smesTemplateStyle,
                SmesComponentStyles = _smesComponentStyles,
                VendingTemplate = _vendingTemplate,
                VendingTemplateStyle = _vendingTemplateStyle,
                VendingComponentStyles = _vendingComponentStyles,
                IdConsoleTemplate = _idConsoleTemplate,
                IdConsoleTemplateStyle = _idConsoleTemplateStyle,
                GasPumpTemplate = _gasPumpTemplate,
                GasPumpTemplateStyle = _gasPumpTemplateStyle,
                GasPumpComponentStyles = _gasPumpComponentStyles,
                AirAlarmTemplate = _airAlarmTemplate,
                AirAlarmTemplateStyle = _airAlarmTemplateStyle,
                AirAlarmComponentStyles = _airAlarmComponentStyles,
                ScrubberTemplate = _scrubberTemplate,
                ScrubberTemplateStyle = _scrubberTemplateStyle,
                ScrubberComponentStyles = _scrubberComponentStyles,
                VentTemplate = _ventTemplate,
                VentTemplateStyle = _ventTemplateStyle,
                VentComponentStyles = _ventComponentStyles,
                FilterTemplate = _filterTemplate,
                FilterTemplateStyle = _filterTemplateStyle,
                FilterComponentStyles = _filterComponentStyles,
                MixerTemplate = _mixerTemplate,
                MixerTemplateStyle = _mixerTemplateStyle,
                MixerComponentStyles = _mixerComponentStyles,
                MeterTemplate = _meterTemplate,
                MeterTemplateStyle = _meterTemplateStyle,
                MeterComponentStyles = _meterComponentStyles,
                DisposalUnitTemplate = _disposalUnitTemplate,
                DisposalUnitTemplateStyle = _disposalUnitTemplateStyle,
                DisposalUnitComponentStyles = _disposalUnitComponentStyles,
                GravityGeneratorTemplate = _gravityGeneratorTemplate,
                GravityGeneratorTemplateStyle = _gravityGeneratorTemplateStyle,
                GravityGeneratorComponentStyles = _gravityGeneratorComponentStyles,
                GeneratorTemplate = _generatorTemplate,
                GeneratorTemplateStyle = _generatorTemplateStyle,
                GeneratorComponentStyles = _generatorComponentStyles,
                GasAnalyzerTemplate = _gasAnalyzerTemplate,
                GasAnalyzerTemplateStyle = _gasAnalyzerTemplateStyle,
                GasAnalyzerComponentStyles = _gasAnalyzerComponentStyles,
                ReagentDispenserTemplate = _reagentDispenserTemplate,
                ReagentDispenserTemplateStyle = _reagentDispenserTemplateStyle,
                ReagentDispenserComponentStyles = _reagentDispenserComponentStyles,
                BiogeneratorTemplate = _biogeneratorTemplate,
                SeedExtractorTemplate = _seedExtractorTemplate,
                PlantAnalyzerTemplate = _plantAnalyzerTemplate,
                BotanyTemplateStyle = _botanyTemplateStyle,
                ChemicalHeaterTemplate = _chemicalHeaterTemplate,
                ChemMasterTemplate = _chemMasterTemplate,
                ChemMachinesTemplateStyle = _chemMachinesTemplateStyle,
                DestinationTaggerTemplate = _destinationTaggerTemplate,
                DestinationTaggerTemplateStyle = _destinationTaggerTemplateStyle,
                DestinationTaggerComponentStyles = _destinationTaggerComponentStyles,
                CanisterTemplate = _canisterTemplate,
                CanisterTemplateStyle = _canisterTemplateStyle,
                CanisterComponentStyles = _canisterComponentStyles,
                OperativeUplinkTemplate = _operativeUplinkTemplate,
                OperativeUplinkTemplateStyle = _operativeUplinkTemplateStyle,
                OperativeUplinkComponentStyles = _operativeUplinkComponentStyles,
                HealthScannerTemplate = _healthScannerTemplate,
                HealthScannerTemplateStyle = _healthScannerTemplateStyle,
                HealthScannerComponentStyles = _healthScannerComponentStyles,
                WirePanelTemplate = _wirePanelTemplate,
                WirePanelTemplateStyle = _wirePanelTemplateStyle,
                HandLabelerTemplate = _handLabelerTemplate,
                HandLabelerTemplateStyle = _handLabelerTemplateStyle,
                PhotocopierTemplate = _photocopierTemplate,
                PhotocopierTemplateStyle = _photocopierTemplateStyle,
                MachinePanelTemplate = _machinePanelTemplate,
                MachinePanelTemplateStyle = _machinePanelTemplateStyle,
                SupermatterMonitorTemplate = _supermatterMonitorTemplate,
                SupermatterMonitorTemplateStyle = _supermatterMonitorTemplateStyle,
                CommsConsoleTemplate = _commsConsoleTemplate,
                CommsConsoleTemplateStyle = _commsConsoleTemplateStyle,
            };
        }

        public bool HasRequiredAssets(out string missingField)
        {
            if (_panelSettings == null)
            {
                missingField = nameof(_panelSettings);
                return false;
            }

            if (_machineWindowStyle == null
                || _ss3dTokensStyle == null
                || _ss3dTypographyStyle == null
                || _diegeticTokensStyle == null
                || _diegeticTonesStyle == null)
            {
                missingField = "shared styles";
                return false;
            }

            if (_apcTemplate == null || _apcTemplateStyle == null
                || _smesTemplate == null || _smesTemplateStyle == null
                || _vendingTemplate == null || _vendingTemplateStyle == null
                || _idConsoleTemplate == null || _idConsoleTemplateStyle == null
                || _gasPumpTemplate == null || _gasPumpTemplateStyle == null
                || _airAlarmTemplate == null || _airAlarmTemplateStyle == null
                || _scrubberTemplate == null || _scrubberTemplateStyle == null
                || _ventTemplate == null || _ventTemplateStyle == null)
            {
                missingField = "machine templates";
                return false;
            }

            missingField = null;
            return true;
        }

#if UNITY_EDITOR
        public void EditorAssign(
            PanelSettings panelSettings,
            StyleSheet machineWindowStyle,
            StyleSheet ss3dTokensStyle,
            StyleSheet ss3dTypographyStyle,
            StyleSheet diegeticTokensStyle,
            StyleSheet diegeticTonesStyle,
            VisualTreeAsset apcTemplate,
            StyleSheet apcTemplateStyle,
            StyleSheet[] apcComponentStyles,
            VisualTreeAsset smesTemplate,
            StyleSheet smesTemplateStyle,
            StyleSheet[] smesComponentStyles,
            VisualTreeAsset vendingTemplate,
            StyleSheet vendingTemplateStyle,
            StyleSheet[] vendingComponentStyles,
            VisualTreeAsset idConsoleTemplate,
            StyleSheet idConsoleTemplateStyle,
            VisualTreeAsset gasPumpTemplate,
            StyleSheet gasPumpTemplateStyle,
            StyleSheet[] gasPumpComponentStyles,
            VisualTreeAsset airAlarmTemplate,
            StyleSheet airAlarmTemplateStyle,
            StyleSheet[] airAlarmComponentStyles,
            VisualTreeAsset scrubberTemplate,
            StyleSheet scrubberTemplateStyle,
            StyleSheet[] scrubberComponentStyles,
            VisualTreeAsset ventTemplate,
            StyleSheet ventTemplateStyle,
            StyleSheet[] ventComponentStyles,
            VisualTreeAsset filterTemplate,
            StyleSheet filterTemplateStyle,
            StyleSheet[] filterComponentStyles,
            VisualTreeAsset mixerTemplate,
            StyleSheet mixerTemplateStyle,
            StyleSheet[] mixerComponentStyles,
            VisualTreeAsset meterTemplate,
            StyleSheet meterTemplateStyle,
            StyleSheet[] meterComponentStyles,
            VisualTreeAsset disposalUnitTemplate,
            StyleSheet disposalUnitTemplateStyle,
            StyleSheet[] disposalUnitComponentStyles,
            VisualTreeAsset destinationTaggerTemplate,
            StyleSheet destinationTaggerTemplateStyle,
            StyleSheet[] destinationTaggerComponentStyles,
            VisualTreeAsset canisterTemplate,
            StyleSheet canisterTemplateStyle,
            StyleSheet[] canisterComponentStyles,
            VisualTreeAsset operativeUplinkTemplate,
            StyleSheet operativeUplinkTemplateStyle,
            StyleSheet[] operativeUplinkComponentStyles,
            VisualTreeAsset healthScannerTemplate,
            StyleSheet healthScannerTemplateStyle,
            StyleSheet[] healthScannerComponentStyles,
            VisualTreeAsset wirePanelTemplate,
            StyleSheet wirePanelTemplateStyle,
            VisualTreeAsset handLabelerTemplate,
            StyleSheet handLabelerTemplateStyle,
            VisualTreeAsset photocopierTemplate,
            StyleSheet photocopierTemplateStyle,
            VisualTreeAsset machinePanelTemplate,
            StyleSheet machinePanelTemplateStyle,
            VisualTreeAsset supermatterMonitorTemplate,
            StyleSheet supermatterMonitorTemplateStyle,
            VisualTreeAsset commsConsoleTemplate,
            StyleSheet commsConsoleTemplateStyle,
            VisualTreeAsset reagentDispenserTemplate,
            StyleSheet reagentDispenserTemplateStyle,
            StyleSheet[] reagentDispenserComponentStyles,
            VisualTreeAsset biogeneratorTemplate,
            VisualTreeAsset seedExtractorTemplate,
            VisualTreeAsset plantAnalyzerTemplate,
            StyleSheet botanyTemplateStyle,
            VisualTreeAsset chemicalHeaterTemplate,
            VisualTreeAsset chemMasterTemplate,
            StyleSheet chemMachinesTemplateStyle,
            VisualTreeAsset gravityGeneratorTemplate,
            StyleSheet gravityGeneratorTemplateStyle,
            StyleSheet[] gravityGeneratorComponentStyles,
            VisualTreeAsset generatorTemplate,
            StyleSheet generatorTemplateStyle,
            StyleSheet[] generatorComponentStyles,
            VisualTreeAsset gasAnalyzerTemplate,
            StyleSheet gasAnalyzerTemplateStyle,
            StyleSheet[] gasAnalyzerComponentStyles)
        {
            _panelSettings = panelSettings;
            _machineWindowStyle = machineWindowStyle;
            _ss3dTokensStyle = ss3dTokensStyle;
            _ss3dTypographyStyle = ss3dTypographyStyle;
            _diegeticTokensStyle = diegeticTokensStyle;
            _diegeticTonesStyle = diegeticTonesStyle;
            _apcTemplate = apcTemplate;
            _apcTemplateStyle = apcTemplateStyle;
            _apcComponentStyles = apcComponentStyles;
            _smesTemplate = smesTemplate;
            _smesTemplateStyle = smesTemplateStyle;
            _smesComponentStyles = smesComponentStyles;
            _vendingTemplate = vendingTemplate;
            _vendingTemplateStyle = vendingTemplateStyle;
            _vendingComponentStyles = vendingComponentStyles;
            _idConsoleTemplate = idConsoleTemplate;
            _idConsoleTemplateStyle = idConsoleTemplateStyle;
            _gasPumpTemplate = gasPumpTemplate;
            _gasPumpTemplateStyle = gasPumpTemplateStyle;
            _gasPumpComponentStyles = gasPumpComponentStyles;
            _airAlarmTemplate = airAlarmTemplate;
            _airAlarmTemplateStyle = airAlarmTemplateStyle;
            _airAlarmComponentStyles = airAlarmComponentStyles;
            _scrubberTemplate = scrubberTemplate;
            _scrubberTemplateStyle = scrubberTemplateStyle;
            _scrubberComponentStyles = scrubberComponentStyles;
            _ventTemplate = ventTemplate;
            _ventTemplateStyle = ventTemplateStyle;
            _ventComponentStyles = ventComponentStyles;
            _filterTemplate = filterTemplate;
            _filterTemplateStyle = filterTemplateStyle;
            _filterComponentStyles = filterComponentStyles;
            _mixerTemplate = mixerTemplate;
            _mixerTemplateStyle = mixerTemplateStyle;
            _mixerComponentStyles = mixerComponentStyles;
            _meterTemplate = meterTemplate;
            _meterTemplateStyle = meterTemplateStyle;
            _meterComponentStyles = meterComponentStyles;
            _disposalUnitTemplate = disposalUnitTemplate;
            _disposalUnitTemplateStyle = disposalUnitTemplateStyle;
            _disposalUnitComponentStyles = disposalUnitComponentStyles;
            _destinationTaggerTemplate = destinationTaggerTemplate;
            _destinationTaggerTemplateStyle = destinationTaggerTemplateStyle;
            _destinationTaggerComponentStyles = destinationTaggerComponentStyles;
            _canisterTemplate = canisterTemplate;
            _canisterTemplateStyle = canisterTemplateStyle;
            _canisterComponentStyles = canisterComponentStyles;
            _operativeUplinkTemplate = operativeUplinkTemplate;
            _operativeUplinkTemplateStyle = operativeUplinkTemplateStyle;
            _operativeUplinkComponentStyles = operativeUplinkComponentStyles;
            _healthScannerTemplate = healthScannerTemplate;
            _healthScannerTemplateStyle = healthScannerTemplateStyle;
            _healthScannerComponentStyles = healthScannerComponentStyles;
            _wirePanelTemplate = wirePanelTemplate;
            _wirePanelTemplateStyle = wirePanelTemplateStyle;
            _handLabelerTemplate = handLabelerTemplate;
            _handLabelerTemplateStyle = handLabelerTemplateStyle;
            _photocopierTemplate = photocopierTemplate;
            _photocopierTemplateStyle = photocopierTemplateStyle;
            _machinePanelTemplate = machinePanelTemplate;
            _machinePanelTemplateStyle = machinePanelTemplateStyle;
            _supermatterMonitorTemplate = supermatterMonitorTemplate;
            _supermatterMonitorTemplateStyle = supermatterMonitorTemplateStyle;
            _commsConsoleTemplate = commsConsoleTemplate;
            _commsConsoleTemplateStyle = commsConsoleTemplateStyle;
            _reagentDispenserTemplate = reagentDispenserTemplate;
            _reagentDispenserTemplateStyle = reagentDispenserTemplateStyle;
            _reagentDispenserComponentStyles = reagentDispenserComponentStyles;
            _biogeneratorTemplate = biogeneratorTemplate;
            _seedExtractorTemplate = seedExtractorTemplate;
            _plantAnalyzerTemplate = plantAnalyzerTemplate;
            _botanyTemplateStyle = botanyTemplateStyle;
            _chemicalHeaterTemplate = chemicalHeaterTemplate;
            _chemMasterTemplate = chemMasterTemplate;
            _chemMachinesTemplateStyle = chemMachinesTemplateStyle;
            _gravityGeneratorTemplate = gravityGeneratorTemplate;
            _gravityGeneratorTemplateStyle = gravityGeneratorTemplateStyle;
            _gravityGeneratorComponentStyles = gravityGeneratorComponentStyles;
            _generatorTemplate = generatorTemplate;
            _generatorTemplateStyle = generatorTemplateStyle;
            _generatorComponentStyles = generatorComponentStyles;
            _gasAnalyzerTemplate = gasAnalyzerTemplate;
            _gasAnalyzerTemplateStyle = gasAnalyzerTemplateStyle;
            _gasAnalyzerComponentStyles = gasAnalyzerComponentStyles;
        }
#endif
    }
}
