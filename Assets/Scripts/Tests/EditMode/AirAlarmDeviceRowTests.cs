using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Tests;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Bindings;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace EditorTests
{
    // Guards: the air alarm's connected-device rows survive a refresh, so a click whose press and release straddle one
    // still lands (owner, 2026-12-13: about half the clicks were lost) · Not cheaper because: this is the cheap tier
    public class AirAlarmDeviceRowTests : EditModeTest
    {
        [Test]
        public void Refresh_KeepsTheRows_AndUpdatesThemInPlace()
        {
            var root = new VisualElement();
            var list = new VisualElement { name = "device-list" };
            root.Add(list);
            var binder = new AirAlarmInterfaceBinder(root);

            binder.Bind(Model(Device("vent-1", true), Device("scrubber-1", true)));
            var first = new List<VisualElement>(list.Children());
            Assert.AreEqual(2, first.Count, "One row per device");

            binder.Bind(Model(Device("vent-1", false), Device("scrubber-1", true)));
            CollectionAssert.AreEqual(first, new List<VisualElement>(list.Children()), "A refresh keeps the same rows");
            StringAssert.StartsWith("Off", ((ConnectedDeviceRow)first[0]).StateText, "The kept row shows the new state");

            binder.Bind(Model(Device("vent-1", true)));
            Assert.AreEqual(1, list.childCount, "A device that left takes its row with it");
            Assert.AreSame(first[0], list[0], "The remaining row is still the same one");

            binder.Bind(Model(Device("vent-1", true), Device("scrubber-2", true), Device("vent-2", true)));
            Assert.AreEqual(3, list.childCount, "New devices get rows");
            Assert.AreSame(first[0], list[0], "Adding rows keeps the existing one");
        }

        [Test]
        public void ABrokenVent_IsListedAsBroken_NotAsOn()
        {
            AirAlarmConnectedDevice vent = Device("vent-1", true);
            StringAssert.StartsWith("On", AirAlarmInterfaceBinder.DeviceState(vent));
            vent.FanBroken = true;
            StringAssert.StartsWith("Broken", AirAlarmInterfaceBinder.DeviceState(vent));
        }

        private static AirAlarmInterfaceViewModel Model(params AirAlarmConnectedDevice[] devices) =>
            new() { ConnectedDevices = new List<AirAlarmConnectedDevice>(devices) };

        private static AirAlarmConnectedDevice Device(string id, bool powered) => new()
        {
            Id = id,
            Name = id,
            Kind = id.StartsWith("vent") ? AirAlarmConnectedDeviceKind.Vent : AirAlarmConnectedDeviceKind.Scrubber,
            Powered = powered,
        };
    }
}
