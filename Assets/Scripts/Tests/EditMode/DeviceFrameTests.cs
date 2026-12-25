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
    /// <summary>Every device's window wears the one frame, Components/DeviceFrame.uss, and none brings its own.</summary>
    public sealed class DeviceFrameTests
    {
        private const string Components = "Assets/Content/Systems/UI/MachineInterface/Components/";
        private const string Frame = Components + "DeviceFrame.uss";
        private const string Shell = Components + "DiegeticDeviceShell.uss";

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

        [TestCaseSource(nameof(DeviceLayouts))]
        public void ItsWindow_WearsTheSharedFrame(string layout)
        {
            DiegeticDeviceShell shell = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(layout).CloneTree().Q<DiegeticDeviceShell>();
            Assert.IsTrue(shell.ClassListContains("diegetic-device-shell--framed"), "add the class diegetic-device-shell--framed to its shell");
            CollectionAssert.Contains(Sheets(layout), Frame);
        }

        // Guards: a device's own sheet growing a second frame, as the vending machine, dispensers and gravity generator had
        [TestCaseSource(nameof(DeviceLayouts))]
        public void ItsSheets_CopyNoFrame(string layout)
        {
            string[] copies = Sheets(layout).Where(path => path != Frame && path != Shell)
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
