using System.Linq;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Stable asset paths for machine UI templates and styles.
    /// Rebuild the committed catalog with <c>SS3D → Data → Rebuild All UI Catalogs</c>.
    /// </summary>
    public static class MachineUiAssetPaths
    {
        public const string ResourcesCatalogName = "MachineUiAssetCatalog";
        public const string CatalogAssetPath =
            "Assets/Content/Systems/UI/MachineInterface/Resources/MachineUiAssetCatalog.asset";

        public const string PanelSettings =
            "Assets/Content/Systems/UI/MachineInterface/MachineInterfacePanelSettings.asset";

        public const string MachineWindowStyle =
            "Assets/Content/Systems/UI/MachineInterface/Components/MachineWindow.uss";

        public const string Ss3dTokens =
            "Assets/Content/Systems/UI/Tokens/ss3d-tokens.uss";

        public const string Ss3dTypography =
            "Assets/Content/Systems/UI/Tokens/ss3d-typography.uss";

        public const string DiegeticTokens =
            "Assets/Content/Systems/UI/MachineInterface/Tokens/diegetic-tokens.uss";

        public const string DiegeticTones =
            "Assets/Content/Systems/UI/MachineInterface/Tokens/diegetic-tones.uss";

        public const string ApcTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/ApcPowerController.uxml";

        public const string ApcTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/ApcPowerController.uss";

        public const string SmesTemplate =
            "Assets/Content/Systems/UI/MachineInterface/WardTakahashi/WtSmesInterface.uxml";

        public const string SmesTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/WardTakahashi/WtChassis.uss";

        public const string VendingTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/VendingMachineInterface.uxml";

        public const string VendingTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/VendingMachineInterface.uss";

        public const string IdConsoleTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/IdConsoleInterface.uxml";

        public const string IdConsoleTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/IdConsoleInterface.uss";

        public const string GasPumpTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/PumpUnitInterface.uxml";

        public const string GasPumpTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/PumpUnitInterface.uss";

        public const string AirAlarmTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/AirAlarmInterface.uxml";

        public const string AirAlarmTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/AirAlarmInterface.uss";

        public const string ScrubberTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/ScrubberUnitInterface.uxml";

        public const string ScrubberTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/ScrubberUnitInterface.uss";

        public const string VentTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/VentUnitInterface.uxml";

        public const string VentTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/VentUnitInterface.uss";

        public const string FilterTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/FilterUnitInterface.uxml";

        public const string FilterTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/FilterUnitInterface.uss";

        public const string MixerTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/MixerUnitInterface.uxml";

        public const string MixerTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/MixerUnitInterface.uss";

        public const string MeterTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/GasMeterInterface.uxml";

        public const string MeterTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/GasMeterInterface.uss";

        public const string DisposalUnitTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/DisposalUnitInterface.uxml";

        public const string DisposalUnitTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/DisposalUnitInterface.uss";

        public static readonly string[] DisposalUnitComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/DiegeticDeviceShell.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusDot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceIdentityBlock.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GlanceableStatusChip.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/PanelSection.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ToggleSwitch.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/SteelButton.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusBadge.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceFooter.uss",
        };

        public const string GravityGeneratorTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/GravityGeneratorInterface.uxml";

        public const string GravityGeneratorTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/GravityGeneratorInterface.uss";

        public static readonly string[] GravityGeneratorComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/DiegeticDeviceShell.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusDot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceIdentityBlock.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GlanceableStatusChip.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/PanelSection.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ToggleSwitch.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusBadge.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceFooter.uss",
        };

        public const string GasAnalyzerTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/GasAnalyzerInterface.uxml";

        public const string GasAnalyzerTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/GasAnalyzerInterface.uss";

        /// <summary>The gravity generator's and its page, whose classes this one shares, and the gas panels' bar and rows.</summary>
        public static readonly string[] GasAnalyzerComponentStyles = GravityGeneratorComponentStyles.Concat(new[]
        {
            GravityGeneratorTemplateStyle,
            "Assets/Content/Systems/UI/MachineInterface/Components/GasMixBar.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GasCompositionRow.uss",
        }).ToArray();

        public const string ChemicalHeaterTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/ChemicalHeaterInterface.uxml";

        public const string ChemMasterTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/ChemMasterInterface.uxml";

        /// <summary>The heater's and the ChemMaster's own parts; the rest of their look is the dispenser's sheet.</summary>
        public const string ChemMachinesTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/ChemMachines.uss";

        public const string GeneratorTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/GeneratorInterface.uxml";

        public const string GeneratorTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/GeneratorInterface.uss";

        /// <summary>The gravity generator's, and its page, whose classes this one shares.</summary>
        public static readonly string[] GeneratorComponentStyles = GravityGeneratorComponentStyles.Append(GravityGeneratorTemplateStyle).ToArray();

        public const string ReagentDispenserTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/ReagentDispenserInterface.uxml";

        public const string ReagentDispenserTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/ReagentDispenserInterface.uss";

        public static readonly string[] ReagentDispenserComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/DiegeticDeviceShell.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusDot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceIdentityBlock.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GlanceableStatusChip.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusBadge.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/PanelSection.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/SteelButton.uss",
        };

        public const string DestinationTaggerTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/DestinationTaggerInterface.uxml";

        public const string DestinationTaggerTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/DestinationTaggerInterface.uss";

        public const string CanisterTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/GasCanisterInterface.uxml";

        public const string CanisterTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/GasCanisterInterface.uss";

        public const string OperativeUplinkTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/OperativeUplinkInterface.uxml";

        public const string OperativeUplinkTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/OperativeUplinkInterface.uss";

        public static readonly string[] OperativeUplinkComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/DiegeticDeviceShell.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusDot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceIdentityBlock.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/PanelSection.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/SteelButton.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/InventorySlot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceFooter.uss",
        };

        public const string HealthScannerTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/HealthScannerInterface.uxml";

        public const string HealthScannerTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/HealthScannerInterface.uss";

        public static readonly string[] HealthScannerComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/DiegeticDeviceShell.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusDot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ConnectionStatusRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceIdentityBlock.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GlanceableStatusChip.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/PanelSection.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusBadge.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceFooter.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/HealthScanDoll.uss",
        };

        public const string CargoConsoleTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/CargoConsoleInterface.uxml";

        public const string CargoConsoleTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/CargoConsoleInterface.uss";

        public const string WirePanelTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/WirePanelInterface.uxml";

        public const string WirePanelTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/WirePanelInterface.uss";

        public const string SupermatterMonitorTemplate =
            "Assets/Content/Systems/UI/MachineInterface/Templates/SupermatterMonitorInterface.uxml";

        public const string SupermatterMonitorTemplateStyle =
            "Assets/Content/Systems/UI/MachineInterface/Templates/SupermatterMonitorInterface.uss";

        public static readonly string[] CargoConsoleComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/DiegeticDeviceShell.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusDot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/SteelButton.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceFooter.uss",
        };

        public static readonly string[] ApcComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/DiegeticDeviceShell.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusDot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ConnectionStatusRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceIdentityBlock.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GlanceableStatusChip.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/PanelSection.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/PowerFlowRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/BatteryBar.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DiagnosticsList.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ChannelRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ToggleSwitch.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/AccessGatePanel.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/AccessGatedRegion.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/AccessStrip.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/SteelButton.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/Badge.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusBadge.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceFooter.uss",
        };

        public static readonly string[] SmesComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/DiegeticDeviceShell.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusDot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ConnectionStatusRow.uss",
        };

        public static readonly string[] VendingComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/DiegeticDeviceShell.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusDot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ConnectionStatusRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceIdentityBlock.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/PanelSection.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/AtmosIdReaderRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/SteelButton.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/InventorySlot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ProductCard.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ProductGrid.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DispenseTray.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ActionLog.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceFooter.uss",
        };

        public static readonly string[] AtmosBaseComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/DiegeticDeviceShell.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusDot.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ConnectionStatusRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceIdentityBlock.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GlanceableStatusChip.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/PanelSection.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ReadoutMetricTile.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GasBarRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/AtmosIdReaderRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ToggleSwitch.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/CompactFilterToggle.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/NumericStepper.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/SteelButton.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/StatusBadge.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/DeviceFooter.uss",
        };

        public static readonly string[] AirAlarmExtraComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/PresetModeButton.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/ConnectedDeviceRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/AirAlarmDeviceDetailPanel.uss",
        };

        public static readonly string[] VentExtraComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/PressureFlowReadout.uss",
        };

        public static readonly string[] GasLineExtraComponentStyles =
        {
            "Assets/Content/Systems/UI/MachineInterface/Components/GasMixBar.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GasPortCard.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GasFilterRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GasCompositionRow.uss",
            "Assets/Content/Systems/UI/MachineInterface/Components/GasHistoryBars.uss",
        };

        public static string[] BuildAtmosComponentStyles(bool includeAirAlarm, bool includeVent, bool includeGasLine = false)
        {
            int count = AtmosBaseComponentStyles.Length
                + (includeAirAlarm ? AirAlarmExtraComponentStyles.Length : 0)
                + (includeVent ? VentExtraComponentStyles.Length : 0)
                + (includeGasLine ? GasLineExtraComponentStyles.Length : 0);

            string[] paths = new string[count];
            int index = 0;
            for (int i = 0; i < AtmosBaseComponentStyles.Length; i++)
            {
                paths[index++] = AtmosBaseComponentStyles[i];
            }

            if (includeAirAlarm)
            {
                for (int i = 0; i < AirAlarmExtraComponentStyles.Length; i++)
                {
                    paths[index++] = AirAlarmExtraComponentStyles[i];
                }
            }

            if (includeVent)
            {
                for (int i = 0; i < VentExtraComponentStyles.Length; i++)
                {
                    paths[index++] = VentExtraComponentStyles[i];
                }
            }

            if (includeGasLine)
            {
                for (int i = 0; i < GasLineExtraComponentStyles.Length; i++)
                {
                    paths[index++] = GasLineExtraComponentStyles[i];
                }
            }

            return paths;
        }
    }
}
