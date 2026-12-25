using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.UI.Computers;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Components;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Tests.EditMode
{
    /// <summary>Every device's window wears the one frame, which its shell brings (Components/DiegeticDeviceShell.uss), and none draws its own.</summary>
    public sealed class DeviceFrameTests
    {
        private const string Components = "Assets/Content/Systems/UI/MachineInterface/Components/";
        private const string Frame = Components + "DiegeticDeviceShell.uss";

        // Every layout the machine UI registers, so a new device is checked without being listed here. The wire panel is no device: it has no shell.
        private static IEnumerable<string> DeviceLayouts()
        {
            object assets = Resources.Load<MachineUiAssetCatalog>(MachineUiAssetPaths.ResourcesCatalogName).ToCatalogAssets();
            return typeof(MachineUiCatalogAssets).GetProperties()
                .Select(property => property.GetValue(assets)).OfType<VisualTreeAsset>()
                .Append(Resources.Load<VisualTreeAsset>(ComputerUi.TemplatePath))
                .Where(layout => layout.CloneTree().Q<DiegeticDeviceShell>() != null)
                .Select(AssetDatabase.GetAssetPath).Distinct();
        }

        private static string[] Sheets(string layout) =>
            AssetDatabase.GetDependencies(layout, true).Where(path => path.EndsWith(".uss", StringComparison.Ordinal)).ToArray();

        [Test]
        public void TheCatalog_ListsTheDevices() => Assert.GreaterOrEqual(DeviceLayouts().Count(), 23);

        // Guards: the coloured top edge drawn anywhere but the shell's own sheet, or not at all, as on the old grey windows
        [TestCaseSource(nameof(DeviceLayouts))]
        public void ItsWindow_WearsTheSharedFrame(string layout) =>
            CollectionAssert.AreEqual(new[] { Frame }, Sheets(layout).Where(path => File.ReadAllText(path).Contains("border-top-color: var(--device-color)")));

        // Guards: a new window adds this one sheet, so a part dropped from it leaves that window half drawn while the older ones, which list the parts too, look right
        [TestCase("Tokens/ui-tokens.uss")]
        [TestCase("Tokens/ss3d-tokens.uss")]
        [TestCase("Tokens/ss3d-typography.uss")]
        [TestCase("MachineInterface/Tokens/diegetic-tokens.uss")]
        [TestCase("MachineInterface/Tokens/diegetic-tones.uss")]
        [TestCase("MachineInterface/Tokens/device-categories.uss")]
        [TestCase("MachineInterface/Components/StatusDot.uss")]
        [TestCase("MachineInterface/Components/ConnectionStatusRow.uss")]
        public void TheFramesSheet_BringsAllItNeeds(string part) => CollectionAssert.Contains(Sheets(Frame), "Assets/Content/Systems/UI/" + part);

        // Guards: a device's own sheet growing a second frame, as the vending machine, dispensers and gravity generator had
        [TestCaseSource(nameof(DeviceLayouts))]
        public void ItsSheets_CopyNoFrame(string layout)
        {
            string[] copies = Sheets(layout).Where(path => path != Frame)
                .Where(path => File.ReadAllText(path) is var text
                    && (text.Contains("diegetic-device-shell__bezel") || text.Contains("diegetic-device-shell__close"))).ToArray();
            CollectionAssert.IsEmpty(copies);
        }

        // Guards: a rule Unity can't read drops the whole sheet, and the window opens unstyled while every other test here passes
        [TestCaseSource(nameof(DeviceLayouts))]
        public void ItsSheets_AreAllReadable(string layout) =>
            CollectionAssert.IsEmpty(Sheets(layout).Where(path => AssetDatabase.LoadAssetAtPath<StyleSheet>(path).importedWithErrors));
    }
}
