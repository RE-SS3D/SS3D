using SS3D.UI.MachineInterface.Bindings;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Serialized asset refs for UI registration (filled from <see cref="MachineUiAssetCatalog"/>).
    /// </summary>
    public readonly struct MachineUiCatalogAssets
    {
        public VisualTreeAsset ApcTemplate { get; init; }
        public StyleSheet ApcTemplateStyle { get; init; }
        public StyleSheet[] ApcComponentStyles { get; init; }

        public VisualTreeAsset SmesTemplate { get; init; }
        public StyleSheet SmesTemplateStyle { get; init; }
        public StyleSheet[] SmesComponentStyles { get; init; }

        public VisualTreeAsset VendingTemplate { get; init; }
        public StyleSheet VendingTemplateStyle { get; init; }
        public StyleSheet[] VendingComponentStyles { get; init; }

        public VisualTreeAsset IdConsoleTemplate { get; init; }
        public StyleSheet IdConsoleTemplateStyle { get; init; }

        public VisualTreeAsset GasPumpTemplate { get; init; }
        public StyleSheet GasPumpTemplateStyle { get; init; }
        public StyleSheet[] GasPumpComponentStyles { get; init; }

        public VisualTreeAsset AirAlarmTemplate { get; init; }
        public StyleSheet AirAlarmTemplateStyle { get; init; }
        public StyleSheet[] AirAlarmComponentStyles { get; init; }

        public VisualTreeAsset ScrubberTemplate { get; init; }
        public StyleSheet ScrubberTemplateStyle { get; init; }
        public StyleSheet[] ScrubberComponentStyles { get; init; }

        public VisualTreeAsset VentTemplate { get; init; }
        public StyleSheet VentTemplateStyle { get; init; }
        public StyleSheet[] VentComponentStyles { get; init; }

        public VisualTreeAsset FilterTemplate { get; init; }
        public StyleSheet FilterTemplateStyle { get; init; }
        public StyleSheet[] FilterComponentStyles { get; init; }

        public VisualTreeAsset MixerTemplate { get; init; }
        public StyleSheet MixerTemplateStyle { get; init; }
        public StyleSheet[] MixerComponentStyles { get; init; }

        public VisualTreeAsset MeterTemplate { get; init; }
        public StyleSheet MeterTemplateStyle { get; init; }
        public StyleSheet[] MeterComponentStyles { get; init; }

        public VisualTreeAsset DisposalUnitTemplate { get; init; }
        public StyleSheet DisposalUnitTemplateStyle { get; init; }
        public StyleSheet[] DisposalUnitComponentStyles { get; init; }

        public VisualTreeAsset GravityGeneratorTemplate { get; init; }
        public StyleSheet GravityGeneratorTemplateStyle { get; init; }
        public StyleSheet[] GravityGeneratorComponentStyles { get; init; }
        public VisualTreeAsset GeneratorTemplate { get; init; }
        public StyleSheet GeneratorTemplateStyle { get; init; }
        public StyleSheet[] GeneratorComponentStyles { get; init; }
        public VisualTreeAsset GasAnalyzerTemplate { get; init; }
        public StyleSheet GasAnalyzerTemplateStyle { get; init; }
        public StyleSheet[] GasAnalyzerComponentStyles { get; init; }

        public VisualTreeAsset ReagentDispenserTemplate { get; init; }
        public StyleSheet ReagentDispenserTemplateStyle { get; init; }
        public StyleSheet[] ReagentDispenserComponentStyles { get; init; }

        public VisualTreeAsset BiogeneratorTemplate { get; init; }
        public VisualTreeAsset SeedExtractorTemplate { get; init; }
        public VisualTreeAsset PlantAnalyzerTemplate { get; init; }
        public StyleSheet BotanyTemplateStyle { get; init; }

        public VisualTreeAsset ChemicalHeaterTemplate { get; init; }
        public VisualTreeAsset ChemMasterTemplate { get; init; }
        public StyleSheet ChemMachinesTemplateStyle { get; init; }

        public VisualTreeAsset DestinationTaggerTemplate { get; init; }
        public StyleSheet DestinationTaggerTemplateStyle { get; init; }
        public StyleSheet[] DestinationTaggerComponentStyles { get; init; }

        public VisualTreeAsset CanisterTemplate { get; init; }
        public StyleSheet CanisterTemplateStyle { get; init; }
        public StyleSheet[] CanisterComponentStyles { get; init; }

        public VisualTreeAsset OperativeUplinkTemplate { get; init; }
        public StyleSheet OperativeUplinkTemplateStyle { get; init; }
        public StyleSheet[] OperativeUplinkComponentStyles { get; init; }
        public VisualTreeAsset HealthScannerTemplate { get; init; }
        public StyleSheet HealthScannerTemplateStyle { get; init; }
        public StyleSheet[] HealthScannerComponentStyles { get; init; }

        public VisualTreeAsset WirePanelTemplate { get; init; }
        public StyleSheet WirePanelTemplateStyle { get; init; }
        public VisualTreeAsset HandLabelerTemplate { get; init; }
        public StyleSheet HandLabelerTemplateStyle { get; init; }
        public VisualTreeAsset PhotocopierTemplate { get; init; }
        public StyleSheet PhotocopierTemplateStyle { get; init; }
        public VisualTreeAsset MachinePanelTemplate { get; init; }
        public StyleSheet MachinePanelTemplateStyle { get; init; }
        public VisualTreeAsset SupermatterMonitorTemplate { get; init; }
        public StyleSheet SupermatterMonitorTemplateStyle { get; init; }

        public VisualTreeAsset CommsConsoleTemplate { get; init; }
        public StyleSheet CommsConsoleTemplateStyle { get; init; }
    }

    /// <summary>
    /// Registers machine UI entries into <see cref="MachineInterfaceRegistry"/>.
    /// Asset refs come from <see cref="MachineUiAssetCatalog"/> (path catalog), not scene SerializeFields.
    /// </summary>
    public static class MachineUiCatalog
    {
        public static void RegisterAll(in MachineUiCatalogAssets assets)
        {
            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.Apc,
                Template = assets.ApcTemplate,
                TemplateStyle = assets.ApcTemplateStyle,
                ComponentStyles = assets.ApcComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new WardTakahashi.WtApcBinder(root),
            });

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.Smes,
                Template = assets.SmesTemplate,
                TemplateStyle = assets.SmesTemplateStyle,
                ComponentStyles = assets.SmesComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new WardTakahashi.WtSmesBinder(root),
            });

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.Vending,
                Template = assets.VendingTemplate,
                TemplateStyle = assets.VendingTemplateStyle,
                ComponentStyles = assets.VendingComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new VendingMachineBinder(root),
            });

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.IdConsole,
                Template = assets.IdConsoleTemplate,
                TemplateStyle = assets.IdConsoleTemplateStyle,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new IdConsoleBinder(root),
            });

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.Pump,
                Template = assets.GasPumpTemplate,
                TemplateStyle = assets.GasPumpTemplateStyle,
                ComponentStyles = assets.GasPumpComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new PumpInterfaceBinder(root),
            });

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.AirAlarm,
                Template = assets.AirAlarmTemplate,
                TemplateStyle = assets.AirAlarmTemplateStyle,
                ComponentStyles = assets.AirAlarmComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new AirAlarmInterfaceBinder(root),
            });

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.Scrubber,
                Template = assets.ScrubberTemplate,
                TemplateStyle = assets.ScrubberTemplateStyle,
                ComponentStyles = assets.ScrubberComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new ScrubberInterfaceBinder(root),
            });

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.Vent,
                Template = assets.VentTemplate,
                TemplateStyle = assets.VentTemplateStyle,
                ComponentStyles = assets.VentComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new VentInterfaceBinder(root),
            });

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.Filter,
                Template = assets.FilterTemplate,
                TemplateStyle = assets.FilterTemplateStyle,
                ComponentStyles = assets.FilterComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new FilterInterfaceBinder(root),
            });

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.Mixer,
                Template = assets.MixerTemplate,
                TemplateStyle = assets.MixerTemplateStyle,
                ComponentStyles = assets.MixerComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new MixerInterfaceBinder(root),
            });

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.Meter,
                Template = assets.MeterTemplate,
                TemplateStyle = assets.MeterTemplateStyle,
                ComponentStyles = assets.MeterComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new MeterInterfaceBinder(root),
            });

            if (assets.DisposalUnitTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.DisposalUnit,
                    Template = assets.DisposalUnitTemplate,
                    TemplateStyle = assets.DisposalUnitTemplateStyle,
                    ComponentStyles = assets.DisposalUnitComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new DisposalUnitBinder(root),
                });
            }

            if (assets.GravityGeneratorTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.GravityGenerator,
                    Template = assets.GravityGeneratorTemplate,
                    TemplateStyle = assets.GravityGeneratorTemplateStyle,
                    ComponentStyles = assets.GravityGeneratorComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new GravityGeneratorBinder(root),
                });
            }

            if (assets.GeneratorTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.Generator,
                    Template = assets.GeneratorTemplate,
                    TemplateStyle = assets.GeneratorTemplateStyle,
                    ComponentStyles = assets.GeneratorComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new GeneratorBinder(root),
                });
            }

            if (assets.GasAnalyzerTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.GasAnalyzer,
                    Template = assets.GasAnalyzerTemplate,
                    TemplateStyle = assets.GasAnalyzerTemplateStyle,
                    ComponentStyles = assets.GasAnalyzerComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new GasAnalyzerBinder(root),
                });
            }

            if (assets.ReagentDispenserTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.ReagentDispenser,
                    Template = assets.ReagentDispenserTemplate,
                    TemplateStyle = assets.ReagentDispenserTemplateStyle,
                    ComponentStyles = assets.ReagentDispenserComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new ReagentDispenserBinder(root),
                });
            }

            // Botany's three wear it too.
            if (assets.BiogeneratorTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.Biogenerator,
                    Template = assets.BiogeneratorTemplate,
                    TemplateStyle = assets.BotanyTemplateStyle,
                    ComponentStyles = assets.ReagentDispenserComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new BiogeneratorBinder(root),
                });
            }

            if (assets.SeedExtractorTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.SeedExtractor,
                    Template = assets.SeedExtractorTemplate,
                    TemplateStyle = assets.BotanyTemplateStyle,
                    ComponentStyles = assets.ReagentDispenserComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new SeedExtractorBinder(root),
                });
            }

            if (assets.PlantAnalyzerTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.PlantAnalyzer,
                    Template = assets.PlantAnalyzerTemplate,
                    TemplateStyle = assets.BotanyTemplateStyle,
                    ComponentStyles = assets.ReagentDispenserComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new PlantAnalyzerBinder(root),
                });
            }

            // Both wear the dispenser's sheet, with a few parts of their own over it.
            if (assets.ChemicalHeaterTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.ChemicalHeater,
                    Template = assets.ChemicalHeaterTemplate,
                    TemplateStyle = assets.ChemMachinesTemplateStyle,
                    ComponentStyles = assets.ReagentDispenserComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new ChemicalHeaterBinder(root),
                });
            }

            if (assets.ChemMasterTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.ChemMaster,
                    Template = assets.ChemMasterTemplate,
                    TemplateStyle = assets.ChemMachinesTemplateStyle,
                    ComponentStyles = assets.ReagentDispenserComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new ChemMasterBinder(root),
                });
            }

            if (assets.DestinationTaggerTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.DestinationTagger,
                    Template = assets.DestinationTaggerTemplate,
                    TemplateStyle = assets.DestinationTaggerTemplateStyle,
                    ComponentStyles = assets.DestinationTaggerComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new DestinationTaggerBinder(root),
                });
            }

            if (assets.CanisterTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.Canister,
                    Template = assets.CanisterTemplate,
                    TemplateStyle = assets.CanisterTemplateStyle,
                    ComponentStyles = assets.CanisterComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new CanisterInterfaceBinder(root),
                });
            }

            if (assets.OperativeUplinkTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.OperativeUplink,
                    Template = assets.OperativeUplinkTemplate,
                    TemplateStyle = assets.OperativeUplinkTemplateStyle,
                    ComponentStyles = assets.OperativeUplinkComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new OperativeUplinkBinder(root),
                });
            }

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.HealthScanner,
                Template = assets.HealthScannerTemplate,
                TemplateStyle = assets.HealthScannerTemplateStyle,
                ComponentStyles = assets.HealthScannerComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new HealthScanBinder(root),
            });

            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = MachineInterfaceIds.StasisBed,
                Template = assets.HealthScannerTemplate,
                TemplateStyle = assets.HealthScannerTemplateStyle,
                ComponentStyles = assets.HealthScannerComponentStyles,
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new HealthScanBinder(root),
            });

            if (assets.WirePanelTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.WirePanel,
                    Template = assets.WirePanelTemplate,
                    TemplateStyle = assets.WirePanelTemplateStyle,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new WirePanelBinder(root),
                });
            }

            if (assets.HandLabelerTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.HandLabeler,
                    Template = assets.HandLabelerTemplate,
                    TemplateStyle = assets.HandLabelerTemplateStyle,
                    ComponentStyles = assets.DestinationTaggerComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new HandLabelerBinder(root),
                });
            }

            if (assets.PhotocopierTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.Photocopier,
                    Template = assets.PhotocopierTemplate,
                    TemplateStyle = assets.PhotocopierTemplateStyle,
                    ComponentStyles = assets.DestinationTaggerComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new PhotocopierBinder(root),
                });
            }

            if (assets.MachinePanelTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.MachinePanel,
                    Template = assets.MachinePanelTemplate,
                    TemplateStyle = assets.MachinePanelTemplateStyle,
                    ComponentStyles = assets.DestinationTaggerComponentStyles,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new MachinePanelBinder(root),
                });
            }

            if (assets.SupermatterMonitorTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.SupermatterMonitor,
                    Template = assets.SupermatterMonitorTemplate,
                    TemplateStyle = assets.SupermatterMonitorTemplateStyle,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new SupermatterMonitorBinder(root),
                });
            }

            if (assets.CommsConsoleTemplate != null)
            {
                MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
                {
                    InterfaceId = MachineInterfaceIds.CommsConsole,
                    Template = assets.CommsConsoleTemplate,
                    TemplateStyle = assets.CommsConsoleTemplateStyle,
                    ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                    CreateBinder = root => new CommsConsoleBinder(root),
                });
            }
        }
    }
}
