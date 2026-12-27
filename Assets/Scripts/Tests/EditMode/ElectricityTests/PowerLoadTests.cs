using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using SS3D.Tests;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The electricity tick works from kept sums and looks at single machines only when something changed or runs short
    /// (<see cref="PowerLoad"/>). These hold it to noticing every change, and to leaving machines alone otherwise.
    /// </summary>
    public class PowerLoadTests
    {
        private const float Hour = 3600f;
        private const float Tolerance = 0.001f;

        [Test]
        public void ATickWithEnoughPower_LooksAtNoMachine()
        {
            Machine light = new(2f, PowerChannel.Lighting);
            PowerLoad room = new(new[] { light });
            Cell cell = new(5f);
            AreaApcPowerDistribution.PowerRoom(cell, 2f, room, ApcControlFlags.All, Hour);
            int reads = light.Reads;

            for (int i = 0; i < 10; i++)
            {
                AreaApcPowerDistribution.PowerRoom(cell, 2f, room, ApcControlFlags.All, Hour);
            }

            Assert.AreEqual(reads, light.Reads);
            Assert.AreEqual(1, light.Writes);
            Assert.AreEqual(PowerStatus.Powered, light.PowerStatus);
        }

        [Test]
        public void ACircuitWithNoSource_SwitchesItsMachinesOffOnce_AndLeavesThemAlone()
        {
            Machine machine = new(1f, PowerChannel.Equipment) { PowerStatus = PowerStatus.Powered };
            Circuit circuit = new();
            circuit.AddElectricDevice(machine);
            circuit.UpdateCircuitPower(Hour);
            Assert.AreEqual(PowerStatus.Inactive, machine.PowerStatus);
            int reads = machine.Reads;
            int writes = machine.Writes;

            circuit.UpdateCircuitPower(Hour);

            Assert.AreEqual(reads, machine.Reads);
            Assert.AreEqual(writes, machine.Writes);
        }

        [Test]
        public void AChangedDraw_CountsFromTheNextTick()
        {
            Machine door = new(1f, PowerChannel.Environment);
            PowerLoad room = new(new[] { door });
            Cell cell = new(10f);
            AreaApcPowerDistribution.PowerRoom(cell, 0f, room, ApcControlFlags.All, Hour);
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(9f).Within(Tolerance));

            door.PowerNeededKw = 3f;
            room.DrawChanged();
            AreaApcPowerDistribution.PowerRoom(cell, 0f, room, ApcControlFlags.All, Hour);

            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(6f).Within(Tolerance));
            Assert.AreEqual(1, door.Writes, "it kept its power throughout");
        }

        [Test]
        public void ASwitchedChannel_FollowsTheSwitch()
        {
            Machine light = new(1f, PowerChannel.Lighting);
            Machine vendor = new(1f, PowerChannel.Equipment);
            PowerLoad room = new(new[] { light, vendor });
            Cell cell = new(100f);

            AreaApcPowerDistribution.PowerRoom(cell, 0f, room, ApcControlFlags.All, Hour);
            AreaApcPowerDistribution.PowerRoom(cell, 0f, room, ApcControlFlags.Lighting, Hour);
            Assert.AreEqual(PowerStatus.Powered, light.PowerStatus);
            Assert.AreEqual(PowerStatus.Inactive, vendor.PowerStatus);
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(97f).Within(Tolerance), "the vendor drew nothing in the second tick");

            AreaApcPowerDistribution.PowerRoom(cell, 0f, room, ApcControlFlags.None, Hour);
            Assert.AreEqual(PowerStatus.Inactive, light.PowerStatus);

            AreaApcPowerDistribution.PowerRoom(cell, 0f, room, ApcControlFlags.All, Hour);
            Assert.AreEqual(PowerStatus.Powered, light.PowerStatus);
            Assert.AreEqual(PowerStatus.Powered, vendor.PowerStatus);
        }

        [Test]
        public void AfterAShortage_EverythingComesBack()
        {
            Machine light = new(2f, PowerChannel.Lighting);
            Machine vendor = new(2f, PowerChannel.Equipment);
            PowerLoad room = new(new[] { light, vendor });

            AreaApcPowerDistribution.PowerRoom(null, 4f, room, ApcControlFlags.All, Hour);
            AreaApcPowerDistribution.PowerRoom(null, 2f, room, ApcControlFlags.All, Hour);
            Assert.AreEqual(PowerStatus.Powered, light.PowerStatus);
            Assert.AreEqual(PowerStatus.Inactive, vendor.PowerStatus);

            AreaApcPowerDistribution.PowerRoom(null, 4f, room, ApcControlFlags.All, Hour);
            Assert.AreEqual(PowerStatus.Powered, vendor.PowerStatus);
            Assert.AreEqual(1, light.Writes, "the light never flickered");
        }

        [Test]
        public void AChargerWithNoGridPowerLeft_IsOffWithoutBeingAskedAgain_AndComesBackWithTheGrid()
        {
            Machine light = new(1f, PowerChannel.Lighting);
            Charger charger = new();
            PowerLoad room = new(new IPowerConsumer[] { light, charger });
            Cell cell = new(100f);
            AreaApcPowerDistribution.PowerRoom(cell, 0f, room, ApcControlFlags.All, Hour);
            int reads = light.Reads;

            AreaApcPowerDistribution.PowerRoom(cell, 0f, room, ApcControlFlags.All, Hour);
            Assert.AreEqual(reads, light.Reads);
            Assert.AreEqual(PowerStatus.Powered, light.PowerStatus);
            Assert.AreEqual(PowerStatus.Inactive, charger.PowerStatus);
            Assert.AreEqual(0, charger.Funded);
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(98f).Within(Tolerance), "the cell paid for the light alone");

            AreaApcPowerDistribution.PowerRoom(cell, 3f, room, ApcControlFlags.All, Hour);
            Assert.AreEqual(PowerStatus.Powered, charger.PowerStatus);
            Assert.AreEqual(1, charger.Funded);
        }

        [Test]
        public void AGridThatExactlyCoversTheRoomAndItsCharger_IsEnough()
        {
            // As floats, thirds and tenths added per channel and taken apart again don't come back to the same figure.
            Machine light = new(0.1f, PowerChannel.Lighting);
            Machine vent = new(1f / 3f, PowerChannel.Environment);
            Charger charger = new();
            PowerLoad room = new(new IPowerConsumer[] { light, vent, charger });
            Cell cell = new(5f);
            float exact = room.DemandKw(ApcControlFlags.All);
            AreaApcPowerDistribution.PowerRoom(cell, exact, room, ApcControlFlags.All, Hour);
            int reads = light.Reads;

            AreaApcPowerDistribution.PowerRoom(cell, exact, room, ApcControlFlags.All, Hour);

            Assert.AreEqual(reads, light.Reads, "not a shortage");
            Assert.AreEqual(2, charger.Funded);
        }

        [Test]
        public void AConsumerItsRoomTakesOver_LeavesTheCircuitsSum()
        {
            Machine first = new(1f, PowerChannel.Equipment);
            Machine second = new(2f, PowerChannel.Equipment);
            HashSet<IPowerConsumer> roomFed = new();
            Circuit circuit = new();
            circuit.AddElectricDevice(first);
            circuit.AddElectricDevice(second);
            circuit.SetCableDistributionFilter(consumer => !roomFed.Contains(consumer));
            Assert.AreEqual(3f, circuit.GetStats(null).TotalDemandKw);

            roomFed.Add(second);
            circuit.ResortConsumers();

            Assert.AreEqual(1f, circuit.GetStats(null).TotalDemandKw);
        }

        [Test]
        public void ACircuitsConsumer_ReachesItsSumThroughTheIndex()
        {
            Machine machine = new(1f, PowerChannel.Equipment);
            PowerLoads loads = new();
            Circuit circuit = new();
            circuit.AddElectricDevice(machine);
            circuit.SetCableDistributionFilter(_ => true, loads);
            Assert.AreEqual(1f, circuit.GetStats(null).TotalDemandKw);

            machine.PowerNeededKw = 5f;
            loads.DrawChanged(machine);

            Assert.AreEqual(5f, circuit.GetStats(null).TotalDemandKw);
        }

        [Test]
        public void ARealConsumersNewDraw_ReachesItsRoomsSum()
        {
            GameObject host = new("ElectricityDrawTest");
            ElectricitySubSystem electricity = host.AddComponent<ElectricitySubSystem>();
            BasicPowerConsumer door = host.AddComponent<BasicPowerConsumer>();
            MachinePowerConsumer lathe = host.AddComponent<MachinePowerConsumer>();
            PrivateFields.Set(lathe, "_powerConsumptionIdle", 1f);
            PrivateFields.Set(lathe, "_powerConsumptionInUse", 10f);
            PowerLoad room = new(new IPowerConsumer[] { door, lathe });
            PowerLoads loads = (PowerLoads)PrivateFields.Get(electricity, "_loads");
            loads.Assign(door, room);
            loads.Assign(lathe, room);
            SubSystems.Register(electricity);
            try
            {
                Assert.AreSame(electricity, SubSystems.Get<ElectricitySubSystem>());
                float Draw() => room.DemandKw(ApcControlFlags.All);
                Assert.That(Draw(), Is.EqualTo(2f).Within(Tolerance));

                door.SetPowerNeeded(3f);
                Assert.That(Draw(), Is.EqualTo(4f).Within(Tolerance), "a new standing draw");
                lathe.IsIdle = false;
                Assert.That(Draw(), Is.EqualTo(13f).Within(Tolerance), "in use");
                lathe.InUseScale = 2f;
                Assert.That(Draw(), Is.EqualTo(23f).Within(Tolerance), "better parts");

                door.UseEnergyOnce(5000f * electricity.TickSeconds);
                Assert.That(Draw(), Is.EqualTo(28f).Within(Tolerance), "5 kW more for one tick");
                ((Action)PrivateFields.Get(electricity, "OnTick")).Invoke();
                Assert.That(Draw(), Is.EqualTo(23f).Within(Tolerance), "and gone after it");
            }
            finally
            {
                SubSystems.Unregister(electricity);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        /// <summary>
        /// A consumer whose draw changes unannounced would keep its old figure. Only these two classes work out a draw, and both
        /// announce it: a third one must call <c>ElectricitySubSystem.NotifyDrawChanged</c> before it joins this list.
        /// </summary>
        [Test]
        public void OnlyConsumersThatAnnounceTheirDraw_WorkOneOut()
        {
            string[] declaring = typeof(IPowerConsumer).Assembly.GetTypes()
                .Where(type => type.IsClass && !type.IsAbstract && typeof(IPowerConsumer).IsAssignableFrom(type))
                .Select(type => type.GetProperty(nameof(IPowerConsumer.PowerNeeded))?.DeclaringType?.Name ?? type.Name)
                .Distinct()
                .OrderBy(name => name)
                .ToArray();

            CollectionAssert.AreEqual(new[] { nameof(BasicPowerConsumer), nameof(MachinePowerConsumer) }, declaring);
        }

        private sealed class Machine : IPowerConsumer
        {
            private PowerStatus _status = PowerStatus.Inactive;

            private readonly PowerChannel _channel;

            public Machine(float kw, PowerChannel channel)
            {
                PowerNeededKw = kw;
                _channel = channel;
            }

            public float PowerNeededKw { get; set; }

            /// <summary>Every look at it, not only at its draw: a tick that has nothing to do here asks it nothing.</summary>
            public int Reads { get; private set; }
            public int Writes { get; private set; }
            public PlacedTileObject TileObject => null;

            public PowerChannel Channel
            {
                get
                {
                    Reads++;
                    return _channel;
                }
            }

            public float PowerNeeded
            {
                get
                {
                    Reads++;
                    return PowerNeededKw;
                }
            }

            public PowerStatus PowerStatus
            {
                get
                {
                    Reads++;
                    return _status;
                }

                set
                {
                    _status = value;
                    Writes++;
                }
            }
        }

        private sealed class Charger : IGridOnlyConsumer
        {
            public int Funded { get; private set; }
            public float PowerNeeded => 2f;
            public PowerChannel Channel => PowerChannel.Equipment;
            public PlacedTileObject TileObject => null;
            public PowerStatus PowerStatus { get; set; } = PowerStatus.Inactive;
            public void ServerOnFunded(float kw, float tickSeconds) => Funded++;
        }

        private sealed class Cell : IPowerStorage
        {
            public Cell(float kwh) => StoredEnergyKwh = kwh;

            public PlacedTileObject TileObject => null;
            public bool IsOn => true;
            public float StoredEnergyKwh { get; private set; }
            public float MaxCapacityKwh => 1000f;
            public float RemainingCapacityKwh => MaxCapacityKwh - StoredEnergyKwh;
            public float MaxChargeRateKw => 1000f;
            public float MaxDischargeRateKw => 1000f;
            public float MaxDeliverableKw(float tickSeconds) => PowerStorageMath.MaxDeliverableKw(StoredEnergyKwh, MaxDischargeRateKw, tickSeconds);

            public float AddPowerKw(float kw, float tickSeconds)
            {
                StoredEnergyKwh += ElectricityUnits.KwToKwh(kw, tickSeconds);
                return kw;
            }

            public float RemovePowerKw(float kw, float tickSeconds)
            {
                StoredEnergyKwh -= ElectricityUnits.KwToKwh(kw, tickSeconds);
                return kw;
            }
        }
    }
}
