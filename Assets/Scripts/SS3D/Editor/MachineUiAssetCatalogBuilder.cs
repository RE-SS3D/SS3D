#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using SS3D.UI.MachineInterface;

namespace SS3D.Editor
{
    /// <summary>
    /// Rebuilds the committed <see cref="MachineUiAssetCatalog"/> from <see cref="MachineUiAssetPaths"/>.
    /// Menu: use <see cref="UiCatalogRebuildAll"/> (do not add a per-surface rebuild MenuItem).
    /// </summary>
    public static class MachineUiAssetCatalogBuilder
    {
        /// <summary>
        /// Batchmode entry: rebuild catalog. Host-scene template clear was a one-shot migration (removed).
        /// Prefer <see cref="UiCatalogRebuildAll.RebuildAllBatch"/>.
        /// </summary>
        public static void RebuildCatalogAndClearHost()
        {
            if (!TryRebuildCatalog(out string rebuildError))
            {
                Debug.LogError(rebuildError);
                EditorApplication.Exit(1);
                return;
            }

            AssetDatabase.SaveAssets();
            Debug.Log("Machine UI path catalog rebuild succeeded.");
            EditorApplication.Exit(0);
        }

        public static bool TryRebuildCatalog(out string error)
        {
            error = null;
            List<string> missing = new();

            PanelSettings panelSettings = LoadRequired<PanelSettings>(MachineUiAssetPaths.PanelSettings, missing);
            StyleSheet machineWindowStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.MachineWindowStyle, missing);
            StyleSheet ss3dTokens = LoadRequired<StyleSheet>(MachineUiAssetPaths.Ss3dTokens, missing);
            StyleSheet ss3dTypography = LoadRequired<StyleSheet>(MachineUiAssetPaths.Ss3dTypography, missing);
            StyleSheet diegeticTokens = LoadRequired<StyleSheet>(MachineUiAssetPaths.DiegeticTokens, missing);
            StyleSheet diegeticTones = LoadRequired<StyleSheet>(MachineUiAssetPaths.DiegeticTones, missing);

            VisualTreeAsset apcTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.ApcTemplate, missing);
            StyleSheet apcStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.ApcTemplateStyle, missing);
            StyleSheet[] apcComponents = LoadStyleSheets(MachineUiAssetPaths.ApcComponentStyles, missing);

            VisualTreeAsset smesTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.SmesTemplate, missing);
            StyleSheet smesStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.SmesTemplateStyle, missing);
            StyleSheet[] smesComponents = LoadStyleSheets(MachineUiAssetPaths.SmesComponentStyles, missing);

            VisualTreeAsset vendingTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.VendingTemplate, missing);
            StyleSheet vendingStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.VendingTemplateStyle, missing);
            StyleSheet[] vendingComponents = LoadStyleSheets(MachineUiAssetPaths.VendingComponentStyles, missing);

            VisualTreeAsset idConsoleTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.IdConsoleTemplate, missing);
            StyleSheet idConsoleStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.IdConsoleTemplateStyle, missing);

            VisualTreeAsset gasPumpTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.GasPumpTemplate, missing);
            StyleSheet gasPumpStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.GasPumpTemplateStyle, missing);
            StyleSheet[] gasPumpComponents = LoadStyleSheets(
                MachineUiAssetPaths.BuildAtmosComponentStyles(includeAirAlarm: false, includeVent: true),
                missing);

            VisualTreeAsset airAlarmTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.AirAlarmTemplate, missing);
            StyleSheet airAlarmStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.AirAlarmTemplateStyle, missing);
            StyleSheet[] airAlarmComponents = LoadStyleSheets(
                MachineUiAssetPaths.BuildAtmosComponentStyles(includeAirAlarm: true, includeVent: false),
                missing);

            VisualTreeAsset scrubberTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.ScrubberTemplate, missing);
            StyleSheet scrubberStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.ScrubberTemplateStyle, missing);
            StyleSheet[] scrubberComponents = LoadStyleSheets(
                MachineUiAssetPaths.BuildAtmosComponentStyles(includeAirAlarm: false, includeVent: false),
                missing);

            VisualTreeAsset ventTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.VentTemplate, missing);
            StyleSheet ventStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.VentTemplateStyle, missing);
            StyleSheet[] ventComponents = LoadStyleSheets(
                MachineUiAssetPaths.BuildAtmosComponentStyles(includeAirAlarm: false, includeVent: true),
                missing);

            string[] gasLineStyles = MachineUiAssetPaths.BuildAtmosComponentStyles(
                includeAirAlarm: false,
                includeVent: false,
                includeGasLine: true);

            VisualTreeAsset filterTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.FilterTemplate, missing);
            StyleSheet filterStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.FilterTemplateStyle, missing);
            StyleSheet[] filterComponents = LoadStyleSheets(gasLineStyles, missing);

            VisualTreeAsset mixerTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.MixerTemplate, missing);
            StyleSheet mixerStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.MixerTemplateStyle, missing);
            StyleSheet[] mixerComponents = LoadStyleSheets(gasLineStyles, missing);

            VisualTreeAsset meterTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.MeterTemplate, missing);
            StyleSheet meterStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.MeterTemplateStyle, missing);
            StyleSheet[] meterComponents = LoadStyleSheets(gasLineStyles, missing);

            VisualTreeAsset disposalTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.DisposalUnitTemplate, missing);
            StyleSheet disposalStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.DisposalUnitTemplateStyle, missing);
            StyleSheet[] disposalComponents = LoadStyleSheets(MachineUiAssetPaths.DisposalUnitComponentStyles, missing);
            VisualTreeAsset dispenserTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.ReagentDispenserTemplate, missing);
            StyleSheet dispenserStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.ReagentDispenserTemplateStyle, missing);
            StyleSheet[] dispenserComponents = LoadStyleSheets(MachineUiAssetPaths.ReagentDispenserComponentStyles, missing);
            VisualTreeAsset biogeneratorTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.BiogeneratorTemplate, missing);
            VisualTreeAsset seedExtractorTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.SeedExtractorTemplate, missing);
            VisualTreeAsset plantAnalyzerTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.PlantAnalyzerTemplate, missing);
            StyleSheet botanyStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.BotanyTemplateStyle, missing);
            VisualTreeAsset heaterTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.ChemicalHeaterTemplate, missing);
            VisualTreeAsset chemMasterTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.ChemMasterTemplate, missing);
            StyleSheet chemMachinesStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.ChemMachinesTemplateStyle, missing);
            VisualTreeAsset gravityTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.GravityGeneratorTemplate, missing);
            StyleSheet gravityStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.GravityGeneratorTemplateStyle, missing);
            StyleSheet[] gravityComponents = LoadStyleSheets(MachineUiAssetPaths.GravityGeneratorComponentStyles, missing);
            VisualTreeAsset generatorTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.GeneratorTemplate, missing);
            StyleSheet generatorStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.GeneratorTemplateStyle, missing);
            StyleSheet[] generatorComponents = LoadStyleSheets(MachineUiAssetPaths.GeneratorComponentStyles, missing);
            VisualTreeAsset gasAnalyzerTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.GasAnalyzerTemplate, missing);
            StyleSheet gasAnalyzerStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.GasAnalyzerTemplateStyle, missing);
            StyleSheet[] gasAnalyzerComponents = LoadStyleSheets(MachineUiAssetPaths.GasAnalyzerComponentStyles, missing);
            VisualTreeAsset taggerTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.DestinationTaggerTemplate, missing);
            StyleSheet taggerStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.DestinationTaggerTemplateStyle, missing);

            VisualTreeAsset canisterTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.CanisterTemplate, missing);
            StyleSheet canisterStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.CanisterTemplateStyle, missing);
            StyleSheet[] canisterComponents = LoadStyleSheets(
                MachineUiAssetPaths.BuildAtmosComponentStyles(includeAirAlarm: false, includeVent: true),
                missing);

            VisualTreeAsset uplinkTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.OperativeUplinkTemplate, missing);
            StyleSheet uplinkStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.OperativeUplinkTemplateStyle, missing);
            StyleSheet[] uplinkComponents = LoadStyleSheets(MachineUiAssetPaths.OperativeUplinkComponentStyles, missing);
            VisualTreeAsset healthScannerTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.HealthScannerTemplate, missing);
            StyleSheet healthScannerStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.HealthScannerTemplateStyle, missing);
            StyleSheet[] healthScannerComponents = LoadStyleSheets(MachineUiAssetPaths.HealthScannerComponentStyles, missing);


            VisualTreeAsset wirePanelTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.WirePanelTemplate, missing);
            StyleSheet wirePanelStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.WirePanelTemplateStyle, missing);
            VisualTreeAsset handLabelerTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.HandLabelerTemplate, missing);
            StyleSheet handLabelerStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.HandLabelerTemplateStyle, missing);
            VisualTreeAsset photocopierTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.PhotocopierTemplate, missing);
            StyleSheet photocopierStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.PhotocopierTemplateStyle, missing);
            VisualTreeAsset machinePanelTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.MachinePanelTemplate, missing);
            StyleSheet machinePanelStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.MachinePanelTemplateStyle, missing);

            VisualTreeAsset supermatterMonitorTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.SupermatterMonitorTemplate, missing);
            StyleSheet supermatterMonitorStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.SupermatterMonitorTemplateStyle, missing);

            VisualTreeAsset commsConsoleTemplate = LoadRequired<VisualTreeAsset>(MachineUiAssetPaths.CommsConsoleTemplate, missing);
            StyleSheet commsConsoleStyle = LoadRequired<StyleSheet>(MachineUiAssetPaths.CommsConsoleTemplateStyle, missing);

            if (missing.Count > 0)
            {
                error = "Machine UI asset catalog rebuild failed. Missing assets:\n- "
                    + string.Join("\n- ", missing);
                return false;
            }

            string directory = Path.GetDirectoryName(MachineUiAssetPaths.CatalogAssetPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
                AssetDatabase.Refresh();
            }

            MachineUiAssetCatalog catalog =
                AssetDatabase.LoadAssetAtPath<MachineUiAssetCatalog>(MachineUiAssetPaths.CatalogAssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<MachineUiAssetCatalog>();
                AssetDatabase.CreateAsset(catalog, MachineUiAssetPaths.CatalogAssetPath);
            }

            catalog.EditorAssign(
                panelSettings,
                machineWindowStyle,
                ss3dTokens,
                ss3dTypography,
                diegeticTokens,
                diegeticTones,
                apcTemplate,
                apcStyle,
                apcComponents,
                smesTemplate,
                smesStyle,
                smesComponents,
                vendingTemplate,
                vendingStyle,
                vendingComponents,
                idConsoleTemplate,
                idConsoleStyle,
                gasPumpTemplate,
                gasPumpStyle,
                gasPumpComponents,
                airAlarmTemplate,
                airAlarmStyle,
                airAlarmComponents,
                scrubberTemplate,
                scrubberStyle,
                scrubberComponents,
                ventTemplate,
                ventStyle,
                ventComponents,
                filterTemplate,
                filterStyle,
                filterComponents,
                mixerTemplate,
                mixerStyle,
                mixerComponents,
                meterTemplate,
                meterStyle,
                meterComponents,
                disposalTemplate,
                disposalStyle,
                disposalComponents,
                taggerTemplate,
                taggerStyle,
                disposalComponents,
                canisterTemplate,
                canisterStyle,
                canisterComponents,
                uplinkTemplate,
                uplinkStyle,
                uplinkComponents,
                healthScannerTemplate,
                healthScannerStyle,
                healthScannerComponents,
                wirePanelTemplate,
                wirePanelStyle,
                handLabelerTemplate,
                handLabelerStyle,
                photocopierTemplate,
                photocopierStyle,
                machinePanelTemplate,
                machinePanelStyle,
                supermatterMonitorTemplate,
                supermatterMonitorStyle,
                commsConsoleTemplate,
                commsConsoleStyle,
                dispenserTemplate,
                dispenserStyle,
                dispenserComponents,
                biogeneratorTemplate,
                seedExtractorTemplate,
                plantAnalyzerTemplate,
                botanyStyle,
                heaterTemplate,
                chemMasterTemplate,
                chemMachinesStyle,
                gravityTemplate,
                gravityStyle,
                gravityComponents,
                generatorTemplate,
                generatorStyle,
                generatorComponents,
                gasAnalyzerTemplate,
                gasAnalyzerStyle,
                gasAnalyzerComponents);

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return true;
        }

        private static T LoadRequired<T>(string path, List<string> missing) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                missing.Add(path);
            }

            return asset;
        }

        private static StyleSheet[] LoadStyleSheets(string[] paths, List<string> missing)
        {
            StyleSheet[] sheets = new StyleSheet[paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                sheets[i] = LoadRequired<StyleSheet>(paths[i], missing);
            }

            return sheets;
        }
    }
}
#endif
