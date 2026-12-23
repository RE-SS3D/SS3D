using System.Collections.Generic;
using System.Reflection;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Gravity;
using SS3D.Systems.Tile;
using SS3D.Tests;
using SS3D.UI.MachineInterface;
using UnityEngine;

namespace EditorTests.Gravity
{
    /// <summary>
    /// The gravity generator's panel (the UI bible's "Gravity generator", after /tg/ <c>GravityGenerator.jsx</c>): what
    /// crosses the network and what it says.
    /// </summary>
    public class GravityGeneratorPanelTests
    {
        [Test]
        public void Snapshot_RoundTrips()
        {
            GravityGeneratorInterfaceSnapshot original = new()
            {
                MachineObjectId = 7,
                InterfaceId = MachineInterfaceIds.GravityGenerator,
                Subtitle = "Gravity Generator · Engineering",
                Operational = true,
                Breaker = true,
                On = true,
                Charging = GravityChargeState.Discharging,
                ChargePercent = 64,
                Powered = true,
            };

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteGravityGeneratorInterfaceSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);

            Assert.That(reader.ReadGravityGeneratorInterfaceSnapshot(), Is.EqualTo(original));
        }

        [Test]
        public void ChargeMode_FollowsTg()
        {
            Assert.That(Map(true, true, GravityChargeState.Idle, 100).ChargeModeText, Is.EqualTo("Fully charged"));
            Assert.That(Map(true, true, GravityChargeState.Idle, 100).ChargeModeTone, Is.EqualTo(StatusTone.Success));
            Assert.That(Map(false, false, GravityChargeState.Idle, 0).ChargeModeText, Is.EqualTo("Not charging"));
            Assert.That(Map(false, false, GravityChargeState.Idle, 0).ChargeModeTone, Is.EqualTo(StatusTone.Danger));
            Assert.That(Map(true, false, GravityChargeState.Charging, 40).ChargeModeText, Is.EqualTo("Charging"));
            Assert.That(Map(false, true, GravityChargeState.Discharging, 40).ChargeModeText, Is.EqualTo("Discharging"));
            Assert.That(Map(false, true, GravityChargeState.Discharging, 40).ChargeModeTone, Is.EqualTo(StatusTone.Warning));
        }

        [Test]
        public void ChargeHint_SaysTheTimeToFullOrEmpty()
        {
            // The charge moves 1 % a second either way.
            Assert.That(Map(true, false, GravityChargeState.Charging, 46).ChargeHint, Is.EqualTo("Full in 54 s"));
            Assert.That(Map(false, true, GravityChargeState.Discharging, 62).ChargeHint, Does.StartWith("Empty in 62 s"));
            Assert.That(Map(false, true, GravityChargeState.Discharging, 62).ChargeHint, Does.Contain("breaker"));
            Assert.That(Map(true, true, GravityChargeState.Discharging, 18, powered: false).ChargeHint, Does.Contain("APC"));
        }

        [Test]
        public void Chip_SaysWhetherTheStationHasGravity()
        {
            GravityGeneratorInterfaceViewModel running = Map(true, true, GravityChargeState.Idle, 100);
            Assert.That(running.StatusHeadline, Is.EqualTo("Gravity on"));
            Assert.That(running.StatusTone, Is.EqualTo(StatusTone.Success));

            GravityGeneratorInterfaceViewModel runningDown = Map(false, true, GravityChargeState.Discharging, 62);
            Assert.That(runningDown.StatusHeadline, Is.EqualTo("Gravity on"));
            Assert.That(runningDown.StatusTone, Is.EqualTo(StatusTone.Warning));

            GravityGeneratorInterfaceViewModel spinningUp = Map(true, false, GravityChargeState.Charging, 46);
            Assert.That(spinningUp.StatusHeadline, Is.EqualTo("Gravity off"));
            Assert.That(spinningUp.StatusTone, Is.EqualTo(StatusTone.Warning));

            GravityGeneratorInterfaceViewModel off = Map(false, false, GravityChargeState.Idle, 0);
            Assert.That(off.StatusHeadline, Is.EqualTo("Gravity off"));
            Assert.That(off.StatusTone, Is.EqualTo(StatusTone.Danger));
        }

        [Test]
        public void RoomPower_ReadsApartFromTheBreaker()
        {
            GravityGeneratorInterfaceViewModel dead = Map(true, true, GravityChargeState.Discharging, 18, powered: false);
            Assert.That(dead.RoomPowered, Is.False);
            Assert.That(dead.PowerOn, Is.True);
            Assert.That(dead.RoomPowerText, Does.Contain("APC"));

            GravityGeneratorInterfaceViewModel running = Map(true, true, GravityChargeState.Idle, 100);
            Assert.That(running.RoomPowered, Is.True);
            Assert.That(running.RoomPowerText, Does.Contain("3 kW"));
        }

        [TestCase(100, StatusTone.Success)]
        [TestCase(70, StatusTone.Success)]
        [TestCase(69, StatusTone.Warning)]
        [TestCase(30, StatusTone.Warning)]
        [TestCase(29, StatusTone.Danger)]
        [TestCase(0, StatusTone.Danger)]
        public void ChargeBar_GoodAverageBad(int percent, StatusTone tone)
        {
            Assert.That(GravityGeneratorInterfaceSnapshotMapper.ChargeTone(percent), Is.EqualTo(tone));
        }

        [Test]
        public void PowerSwitch_ShowsTheBreaker()
        {
            GravityGeneratorInterfaceViewModel model = Map(false, true, GravityChargeState.Discharging, 50);
            Assert.That(model.PowerOn, Is.False);
            Assert.That(model.PowerLocked, Is.False);
            Assert.That(model.ChargePercent, Is.EqualTo(50));
        }

        [Test]
        public void Broken_ShowsNoData_AndLocksThePower()
        {
            GravityGeneratorInterfaceViewModel model = GravityGeneratorInterfaceSnapshotMapper.ToViewModel(new GravityGeneratorInterfaceSnapshot
            {
                Operational = false,
            });
            Assert.That(model.Operational, Is.False);
            Assert.That(model.PowerLocked, Is.True);
            Assert.That(model.ChargeModeText, Is.EqualTo("No data available"));
        }

        /// <summary>The breaker drops the whole station, so the press itself is checked, not only the opening of the panel.</summary>
        [Test]
        public void BreakerPress_NeedsSomeoneWhoCanOperateIt_OrAnAdminGhost()
        {
            GameObject host = new("Generator");
            try
            {
                NetworkObject networkObject = host.AddComponent<NetworkObject>();
                host.AddComponent<PlacedTileObject>();
                GravityGenerator generator = host.AddComponent<GravityGenerator>();
                GravityGeneratorInterfaceController panel = host.AddComponent<GravityGeneratorInterfaceController>();
                PrivateFields.Set(networkObject, "<IsServerInitialized>k__BackingField", true);
                PrivateFields.Set(generator, "_networkObjectCache", networkObject);
                PrivateFields.Set(panel, "_networkObjectCache", networkObject);
                NetworkConnection viewer = new() { ClientId = 1 };
                const byte breaker = MachineInterfaceControlIds.Gravity.Breaker;

                Assert.That(Press(panel, viewer, breaker, false), Is.False, "no body to press with");
                Assert.That(generator.Breaker, Is.True);

                ((HashSet<NetworkConnection>)PrivateFields.Get(panel, "_lockBypassViewers")).Add(viewer);
                Assert.That(Press(panel, viewer, (byte)(breaker + 1), false), Is.False, "not the breaker");
                Assert.That(generator.Breaker, Is.True);
                Assert.That(Press(panel, viewer, breaker, false), Is.True, "an admin ghost with Admin Interact on");
                Assert.That(generator.Breaker, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        private static bool Press(GravityGeneratorInterfaceController panel, NetworkConnection viewer, byte controlId, bool value)
        {
            PrivateFields.Set(panel, "<LastControlConnection>k__BackingField", viewer);
            MethodInfo apply = typeof(GravityGeneratorInterfaceController).GetMethod("ApplyControl", BindingFlags.Instance | BindingFlags.NonPublic);
            return (bool)apply.Invoke(panel, new object[] { controlId, value });
        }

        private static GravityGeneratorInterfaceViewModel Map(bool breaker, bool on, GravityChargeState charging, byte charge, bool powered = true) =>
            GravityGeneratorInterfaceSnapshotMapper.ToViewModel(new GravityGeneratorInterfaceSnapshot
            {
                Operational = true,
                Breaker = breaker,
                On = on,
                Charging = charging,
                ChargePercent = charge,
                Powered = powered,
            });
    }
}
