using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using SS3D.Tests;
using SS3D.UI.MachineInterface;
using System;
using SS3D.Systems.Electricity;
using SS3D.Utils;

namespace EditorTests
{
    public class MachineInterfaceSnapshotTests : EditModeTest
    {
        [Test]
        public void ApcInterfaceSnapshotSerializer_RoundTrips()
        {
            ApcInterfaceSnapshot original = CreateApcSnapshot();

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteApcInterfaceSnapshot(original);

            ArraySegment<byte> segment = writer.GetArraySegment();
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            ApcInterfaceSnapshot roundTripped = reader.ReadApcInterfaceSnapshot();

            Assert.AreEqual(original.MachineObjectId, roundTripped.MachineObjectId);
            Assert.AreEqual(original.InterfaceId, roundTripped.InterfaceId);
            Assert.AreEqual(original.Title, roundTripped.Title);
            Assert.AreEqual(original.AreaName, roundTripped.AreaName);
            Assert.AreEqual(original.Breakers, roundTripped.Breakers);
            Assert.AreEqual(original.Powered, roundTripped.Powered);
            Assert.AreEqual(original.MainBreakerOn, roundTripped.MainBreakerOn);
            Assert.AreEqual(original.ChargeModeOn, roundTripped.ChargeModeOn);
            Assert.AreEqual(original.PowerState, roundTripped.PowerState);
            Assert.AreEqual(original.GridInputKw, roundTripped.GridInputKw);
            Assert.AreEqual(original.LoadOutputKw, roundTripped.LoadOutputKw);
            Assert.AreEqual(original.BatteryCharge, roundTripped.BatteryCharge);
            Assert.AreEqual(original.BatteryState, roundTripped.BatteryState);
            Assert.AreEqual(original.LightingLoadKw, roundTripped.LightingLoadKw);
            Assert.AreEqual(original.EquipmentLoadKw, roundTripped.EquipmentLoadKw);
            Assert.AreEqual(original.EnvironmentLoadKw, roundTripped.EnvironmentLoadKw);
            Assert.AreEqual(original.MultipleApcsInArea, roundTripped.MultipleApcsInArea);
            Assert.AreEqual(original.AccessGranted, roundTripped.AccessGranted);
            Assert.AreEqual(original.AccessScanning, roundTripped.AccessScanning);
            Assert.AreEqual(original.AccessDenied, roundTripped.AccessDenied);
            Assert.AreEqual(original.DiagnosticCount, roundTripped.DiagnosticCount);
            Assert.AreEqual(original.Diagnostic0.Glyph, roundTripped.Diagnostic0.Glyph);
            Assert.AreEqual(original.Diagnostic0.Text, roundTripped.Diagnostic0.Text);
            Assert.AreEqual(original.Diagnostic0.Tone, roundTripped.Diagnostic0.Tone);

            reader.Store();
            writer.Store();
        }

        [Test]
        public void SmesInterfaceSnapshotSerializer_RoundTrips()
        {
            SmesInterfaceSnapshot original = CreateSmesSnapshot();

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteSmesInterfaceSnapshot(original);

            ArraySegment<byte> segment = writer.GetArraySegment();
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            SmesInterfaceSnapshot roundTripped = reader.ReadSmesInterfaceSnapshot();

            Assert.AreEqual(original.MachineObjectId, roundTripped.MachineObjectId);
            Assert.AreEqual(original.InterfaceId, roundTripped.InterfaceId);
            Assert.AreEqual(original.Title, roundTripped.Title);
            Assert.AreEqual(original.Subtitle, roundTripped.Subtitle);
            Assert.AreEqual(original.PowerState, roundTripped.PowerState);
            Assert.AreEqual(original.ChargePct, roundTripped.ChargePct);
            Assert.AreEqual(original.ChargeTrend, roundTripped.ChargeTrend);
            Assert.AreEqual(original.InputCurrentKw, roundTripped.InputCurrentKw);
            Assert.AreEqual(original.OutputCurrentKw, roundTripped.OutputCurrentKw);
            Assert.AreEqual(original.InputMaxKw, roundTripped.InputMaxKw);
            Assert.AreEqual(original.OutputMaxKw, roundTripped.OutputMaxKw);
            Assert.AreEqual(original.InputEnabled, roundTripped.InputEnabled);
            Assert.AreEqual(original.OutputEnabled, roundTripped.OutputEnabled);
            Assert.AreEqual(original.InputActive, roundTripped.InputActive);
            Assert.AreEqual(original.OutputActive, roundTripped.OutputActive);
            Assert.AreEqual(original.ConnectionStateText, roundTripped.ConnectionStateText);
            Assert.AreEqual(original.AccessGranted, roundTripped.AccessGranted);
            Assert.AreEqual(original.AccessScanning, roundTripped.AccessScanning);
            Assert.AreEqual(original.AccessDenied, roundTripped.AccessDenied);

            reader.Store();
            writer.Store();
        }

        [Test]
        public void ApcSnapshotMapper_MapsOverloadState()
        {
            ApcInterfaceSnapshot snapshot = CreateApcSnapshot();
            snapshot.PowerState = (byte)ApcPowerState.Overload;

            ApcInterfaceViewModel model = ApcInterfaceSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual(ApcPowerState.Overload, model.State);
            Assert.AreEqual("GRID OVERLOAD", model.StatusHeadline);
            Assert.AreEqual(true, model.LightingOn);
            Assert.AreEqual(true, model.EquipmentOn);
            Assert.AreEqual(false, model.EnvironmentOn);
            Assert.AreEqual(1, model.Diagnostics.Count);
        }

        [Test]
        public void SmesSnapshotMapper_MapsFaultState()
        {
            SmesInterfaceSnapshot snapshot = CreateSmesSnapshot();
            snapshot.PowerState = (byte)SmesPowerState.Fault;

            SmesInterfaceViewModel model = SmesInterfaceSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual(SmesPowerState.Fault, model.State);
            Assert.AreEqual("FAULT", model.StatusBadgeText);
            Assert.AreEqual("Offline", model.ExteriorStatusWord);
        }

        [Test]
        public void VendingInterfaceSnapshotSerializer_RoundTrips()
        {
            VendingInterfaceSnapshot original = CreateVendingSnapshot();

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteVendingInterfaceSnapshot(original);

            ArraySegment<byte> segment = writer.GetArraySegment();
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            VendingInterfaceSnapshot roundTripped = reader.ReadVendingInterfaceSnapshot();

            Assert.AreEqual(original.MachineObjectId, roundTripped.MachineObjectId);
            Assert.AreEqual(original.InterfaceId, roundTripped.InterfaceId);
            Assert.AreEqual(original.Title, roundTripped.Title);
            Assert.AreEqual(original.IdState, roundTripped.IdState);
            Assert.AreEqual(original.RequiredAccess, roundTripped.RequiredAccess);
            Assert.AreEqual(original.Balance, roundTripped.Balance);
            Assert.AreEqual(original.Products, roundTripped.Products);
            Assert.AreEqual(original.TrayItemCount, roundTripped.TrayItemCount);
            Assert.AreEqual(original.Tray0.Name, roundTripped.Tray0.Name);
            Assert.AreEqual(original.Tray0.ItemId, roundTripped.Tray0.ItemId);
            Assert.AreEqual(original.LogEntryCount, roundTripped.LogEntryCount);
            Assert.AreEqual(original.Log0, roundTripped.Log0);

            reader.Store();
            writer.Store();
        }

        [Test]
        public void VendingSnapshotMapper_MapsTrayAndStock()
        {
            VendingInterfaceSnapshot snapshot = CreateVendingSnapshot();
            VendingInterfaceViewModel model = VendingInterfaceSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual(2, model.Products.Count);
            Assert.AreEqual("Ration Bar", model.Products[0].Name);
            Assert.AreEqual(1, model.TrayItems.Count);
            Assert.AreEqual("Space Cola", model.TrayItems[0].Name);
            Assert.AreEqual(1, model.ActionLog.Count);
        }

        [TestCase(VendingIdState.Locked, false)]
        [TestCase(VendingIdState.Scanning, false)]
        [TestCase(VendingIdState.NoCard, false)]
        [TestCase(VendingIdState.Denied, false)]
        [TestCase(VendingIdState.Granted, true)]
        [TestCase(VendingIdState.CheckOff, true)]
        public void VendingSnapshotMapper_UnlocksOnlyForAnAcceptedIdOrNoCheck(VendingIdState state, bool unlocked)
        {
            VendingInterfaceSnapshot snapshot = CreateVendingSnapshot();
            snapshot.IdState = state;

            VendingInterfaceViewModel model = VendingInterfaceSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual(!unlocked, model.Products[0].Locked);
            Assert.AreEqual(unlocked, model.Products[0].CanSelect);
            Assert.AreEqual(!unlocked, model.TrayItems[0].Locked);
        }

        [Test]
        public void VendingSnapshotMapper_BlocksOnlyWhatAKnownBalanceCantPayFor()
        {
            VendingInterfaceSnapshot snapshot = CreateVendingSnapshot();
            snapshot.Balance = 30;
            snapshot.Products[1].Stock = 4;
            snapshot.VendingProductIndex = VendingInterfaceSnapshot.NoVendingProduct;

            VendingInterfaceViewModel model = VendingInterfaceSnapshotMapper.ToViewModel(snapshot);
            Assert.IsTrue(model.Products[0].CanSelect, "25 of 30");
            Assert.IsFalse(model.Products[1].CanSelect, "50 of 30");
            Assert.IsFalse(model.Products[1].Affordable);
            Assert.AreEqual(3, model.Products[1].Index, "Buying names the product's place in the stock, not on the menu");

            snapshot.Balance = VendingInterfaceSnapshot.NoBalance;
            Assert.IsTrue(VendingInterfaceSnapshotMapper.ToViewModel(snapshot).Products[1].CanSelect,
                "With no account known, the server is the one to say no");
        }

        [TestCase(AccessLevel.None, "Needs a crew ID")]
        [TestCase(AccessLevel.Security, "Needs a Security ID")]
        [TestCase(AccessLevel.Command | AccessLevel.Bar, "Needs a Command or Bar ID")]
        public void VendingSnapshotMapper_NamesTheAccessTheMachineAsksFor(AccessLevel required, string expected)
        {
            VendingInterfaceSnapshot snapshot = CreateVendingSnapshot();
            snapshot.RequiredAccess = (ulong)required;

            Assert.AreEqual(expected, VendingInterfaceSnapshotMapper.ToViewModel(snapshot).AccessNeeded);
        }

        [TestCase("SodaCanBeepsSoda", "Soda Can Beeps Soda")]
        [TestCase("SecurityIDCard", "Security ID Card")]
        [TestCase("SecurityPDA", "Security PDA")]
        [TestCase("Light bulb", "Light bulb")]
        [TestCase("Multitool", "Multitool")]
        public void ProductNames_SpaceOutPrefabNames(string name, string expected)
        {
            Assert.AreEqual(expected, name.SpaceWords());
        }

        [Test]
        public void IdConsoleInterfaceSnapshotSerializer_RoundTrips()
        {
            IdConsoleInterfaceSnapshot original = new()
            {
                MachineObjectId = 9,
                InterfaceId = MachineInterfaceIds.IdConsole,
                Title = "ID CONSOLE",
                Subtitle = "Personnel Access Management",
                ModelLabel = "IDC-1",
                PromptText = "Edit access levels below.",
                EditorUnlocked = true,
                HasTargetCard = true,
                TargetName = "Alice",
                TargetJob = "Engineer",
                TargetAccessMask = (ulong)AccessLevel.Engineering,
                LogEntryCount = 1,
                Log0 = "Granted Engineering on Alice.",
            };

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteIdConsoleInterfaceSnapshot(original);

            ArraySegment<byte> segment = writer.GetArraySegment();
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            IdConsoleInterfaceSnapshot roundTripped = reader.ReadIdConsoleInterfaceSnapshot();

            Assert.AreEqual(original.TargetName, roundTripped.TargetName);
            Assert.AreEqual(original.TargetAccessMask, roundTripped.TargetAccessMask);
            Assert.AreEqual(original.Log0, roundTripped.Log0);

            reader.Store();
            writer.Store();
        }

        [Test]
        public void AirAlarmInterfaceSnapshotSerializer_RoundTripsVariableDeviceList()
        {
            AirAlarmInterfaceSnapshot original = new()
            {
                MachineObjectId = 12,
                InterfaceId = MachineInterfaceIds.AirAlarm,
                Title = "AIR ALARM",
                AreaName = "Medbay",
                ActiveMode = (byte)AirAlarmPresetMode.Panic,
                AlarmState = (byte)(AirAlarmState.LowPressure | AirAlarmState.LowOxygen),
                Indicator = (byte)AirAlarmIndicator.Repressurizing,
                HasSample = true,
                PressureKpa = 101.3f,
                OxygenFraction = 0.21f,
                NitrogenFraction = 0.78f,
                CarbonDioxideFraction = 0.01f,
                PlasmaFraction = 0.001f,
                TemperatureKelvin = 294f,
                ConnectedDevices = new System.Collections.Generic.List<AirAlarmDeviceSnapshot>
                {
                    new()
                    {
                        Id = "101",
                        Name = "Vent — North",
                        Kind = (byte)AirAlarmConnectedDeviceKind.Vent,
                        Powered = true,
                        TargetKpa = 101f,
                        ChecksLine = true,
                        LineMinimumKpa = 150,
                    },
                    new()
                    {
                        Id = "102",
                        Name = "Scrubber — South",
                        Kind = (byte)AirAlarmConnectedDeviceKind.Scrubber,
                        Powered = false,
                        FilterCo2 = true,
                        Siphons = true,
                        Wide = true,
                        FlowRate = 7,
                    },
                },
                ReadsSensor = true,
            };

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteAirAlarmInterfaceSnapshot(original);

            ArraySegment<byte> segment = writer.GetArraySegment();
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            AirAlarmInterfaceSnapshot roundTripped = reader.ReadAirAlarmInterfaceSnapshot();

            Assert.AreEqual(original.MachineObjectId, roundTripped.MachineObjectId);
            Assert.AreEqual(original.AreaName, roundTripped.AreaName);
            Assert.AreEqual(original.ActiveMode, roundTripped.ActiveMode);
            Assert.AreEqual(original.AlarmState, roundTripped.AlarmState);
            Assert.AreEqual(original.Indicator, roundTripped.Indicator);
            Assert.AreEqual(original.HasSample, roundTripped.HasSample);
            Assert.AreEqual(original.PlasmaFraction, roundTripped.PlasmaFraction);
            Assert.AreEqual(original.TemperatureKelvin, roundTripped.TemperatureKelvin);
            Assert.AreEqual(2, roundTripped.ConnectedDevices.Count);
            Assert.AreEqual("101", roundTripped.ConnectedDevices[0].Id);
            Assert.AreEqual("Scrubber — South", roundTripped.ConnectedDevices[1].Name);
            Assert.IsTrue(roundTripped.ReadsSensor && !roundTripped.WarnsOnUnsafeAir);
            CollectionAssert.AreEqual(original.ConnectedDevices, roundTripped.ConnectedDevices, "Every device setting survives");

            reader.Store();
            writer.Store();
        }

        [Test]
        public void AirAlarmSnapshotMapper_AppliesLiveGasTemperatureAndPressureReadings()
        {
            AirAlarmInterfaceSnapshot snapshot = new()
            {
                Scenario = (byte)AirAlarmScenario.Normal,
                HasSample = true,
                PressureKpa = 88.4f,
                TemperatureKelvin = 330f,
                OxygenFraction = 0.19f,
                NitrogenFraction = 0.75f,
                CarbonDioxideFraction = 0.04f,
                PlasmaFraction = 0.02f,
            };

            AirAlarmInterfaceViewModel model = AirAlarmInterfaceSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual("88.4 kPa", model.PressureText);
            Assert.AreEqual("56.9°C", model.TemperatureText);
            Assert.AreEqual(4, model.GasReadouts.Count);
            Assert.AreEqual(19f, model.GasReadouts[0].Percent, 0.1f);
            Assert.AreEqual(75f, model.GasReadouts[1].Percent, 0.1f);
            Assert.AreEqual(4f, model.GasReadouts[2].Percent, 0.1f);
            Assert.AreEqual(2f, model.GasReadouts[3].Percent, 0.1f);
        }

        [Test]
        public void AirAlarmWithWarningsOff_ShowsItsReadings_WithoutCallingThemUnsafe()
        {
            AirAlarmInterfaceSnapshot chamber = new() { PowerOk = true, HasSample = true, PressureKpa = 130f, NitrogenFraction = 1f, TemperatureKelvin = 175f };

            AirAlarmInterfaceViewModel quiet = AirAlarmInterfaceSnapshotMapper.ToViewModel(chamber);
            Assert.AreEqual("WARNINGS OFF", quiet.StatusHeadline);
            Assert.AreEqual("130.0 kPa", quiet.PressureText);
            Assert.That(quiet.GasReadouts, Has.None.Matches<AirAlarmGasReadout>(gas => gas.ValueTone is StatusTone.Warning or StatusTone.Danger));

            chamber.WarnsOnUnsafeAir = true;
            Assert.That(
                AirAlarmInterfaceSnapshotMapper.ToViewModel(chamber).GasReadouts,
                Has.Some.Matches<AirAlarmGasReadout>(gas => gas.ValueTone == StatusTone.Warning),
                "With warnings on, air without oxygen is marked");
        }

        [Test]
        public void AirAlarmDevices_CarryRoomAndLinePressure_AndListThem()
        {
            AirAlarmInterfaceSnapshot original = new()
            {
                InterfaceId = MachineInterfaceIds.AirAlarm,
                ConnectedDevices = new System.Collections.Generic.List<AirAlarmDeviceSnapshot>
                {
                    new() { Id = "1", Name = "Vent", Powered = true, RoomKpa = 101.2f, LineKpa = 340.4f },
                    new() { Id = "2", Name = "Scrubber", Kind = 1, Powered = false, RoomKpa = 98f, LineKpa = float.NaN },
                },
            };

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteAirAlarmInterfaceSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            AirAlarmInterfaceSnapshot read = reader.ReadAirAlarmInterfaceSnapshot();
            reader.Store();
            writer.Store();

            AirAlarmConnectedDevice vent = AirAlarmInterfaceSnapshotSerializer.ToConnectedDevice(read.ConnectedDevices[0]);
            AirAlarmConnectedDevice scrubber = AirAlarmInterfaceSnapshotSerializer.ToConnectedDevice(read.ConnectedDevices[1]);
            Assert.AreEqual("On · 101 / 340 kPa", SS3D.UI.MachineInterface.Bindings.AirAlarmInterfaceBinder.DeviceState(vent));
            Assert.AreEqual("Off · 98 kPa / no line", SS3D.UI.MachineInterface.Bindings.AirAlarmInterfaceBinder.DeviceState(scrubber));
        }

        [Test]
        public void ScrubberInterfaceSnapshotSerializer_RoundTripsFilterState()
        {
            ScrubberInterfaceSnapshot original = new()
            {
                MachineObjectId = 55,
                InterfaceId = MachineInterfaceIds.Scrubber,
                Title = "SCRUBBER",
                FlowRate = 7,
                FilterO2 = false,
                FilterN2 = true,
                FilterCo2 = true,
                FilterToxins = false,
                Siphons = true,
                Wide = true,
            };

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteScrubberInterfaceSnapshot(original);

            ArraySegment<byte> segment = writer.GetArraySegment();
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            ScrubberInterfaceSnapshot roundTripped = reader.ReadScrubberInterfaceSnapshot();

            Assert.AreEqual(original.FilterO2, roundTripped.FilterO2);
            Assert.AreEqual(original.FilterToxins, roundTripped.FilterToxins);
            Assert.AreEqual(7, roundTripped.FlowRate);
            Assert.IsTrue(roundTripped.Siphons && roundTripped.Wide);

            reader.Store();
            writer.Store();
        }

        [Test]
        public void VentInterfaceSnapshotSerializer_RoundTripsItsChecks()
        {
            VentInterfaceSnapshot original = new()
            {
                TargetPressureKpa = 900,
                LinePressureKpa = 340f,
                ChecksRoom = false,
                ChecksLine = true,
                LineMinimumKpa = 150,
            };

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteVentInterfaceSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            VentInterfaceSnapshot read = reader.ReadVentInterfaceSnapshot();

            Assert.AreEqual(900, read.TargetPressureKpa);
            Assert.AreEqual(340f, read.LinePressureKpa);
            Assert.IsTrue(read.ChecksLine && !read.ChecksRoom);
            Assert.AreEqual(150, read.LineMinimumKpa);

            reader.Store();
            writer.Store();
        }

        private static ApcInterfaceSnapshot CreateApcSnapshot()
        {
            return new ApcInterfaceSnapshot
            {
                MachineObjectId = 42,
                InterfaceId = MachineInterfaceIds.Apc,
                Title = "APC · TEST",
                AreaName = "Test Room",
                Breakers = ApcBreakers.AllAuto
                    .With(ApcControlFlags.Equipment, ApcChannelSetting.On)
                    .With(ApcControlFlags.Environment, ApcChannelSetting.Off),
                Powered = ApcControlFlags.Lighting | ApcControlFlags.Equipment,
                MainBreakerOn = true,
                ChargeModeOn = false,
                PowerState = (byte)ApcPowerState.Nominal,
                GridInputKw = 12.4f,
                LoadOutputKw = 9.8f,
                BatteryCharge = 0.92f,
                BatteryState = (byte)ApcBatteryState.Charged,
                LightingLoadKw = 2.1f,
                EquipmentLoadKw = 5.4f,
                EnvironmentLoadKw = 2.3f,
                MultipleApcsInArea = false,
                AccessGranted = true,
                AccessScanning = false,
                AccessDenied = false,
                DiagnosticCount = 1,
                Diagnostic0 = new ApcDiagnosticSnapshot
                {
                    Glyph = ">",
                    Text = "External power available.",
                    Tone = (byte)StatusTone.Success,
                },
            };
        }

        private static SmesInterfaceSnapshot CreateSmesSnapshot()
        {
            return new SmesInterfaceSnapshot
            {
                MachineObjectId = 84,
                InterfaceId = MachineInterfaceIds.Smes,
                Title = "SMES · TEST",
                Subtitle = "Engineering — Substation Storage Bank",
                PowerState = (byte)SmesPowerState.Nominal,
                ChargePct = 0.72f,
                ChargeTrend = (byte)SmesChargeTrend.Steady,
                InputCurrentKw = 3.2f,
                OutputCurrentKw = 4.1f,
                InputMaxKw = 10f,
                OutputMaxKw = 10f,
                InputEnabled = true,
                OutputEnabled = true,
                InputActive = true,
                OutputActive = true,
                ConnectionStateText = "Grid link nominal — both connections healthy.",
                AccessGranted = false,
                AccessScanning = true,
                AccessDenied = true,
            };
        }

        [Test]
        public void PumpInterfaceSnapshotSerializer_RoundTrips()
        {
            PumpInterfaceSnapshot original = CreatePumpSnapshot();
            original.Regulation = (byte)PumpRegulation.Volume;
            original.TargetLitresPerSecond = 750;

            PooledWriter writer = WriterPool.Retrieve();
            writer.WritePumpInterfaceSnapshot(original);

            ArraySegment<byte> segment = writer.GetArraySegment();
            PooledReader reader = ReaderPool.Retrieve(segment, null);
            PumpInterfaceSnapshot roundTripped = reader.ReadPumpInterfaceSnapshot();
            Assert.AreEqual(original.Regulation, roundTripped.Regulation);
            Assert.AreEqual(original.TargetLitresPerSecond, roundTripped.TargetLitresPerSecond);

            Assert.AreEqual(original.MachineObjectId, roundTripped.MachineObjectId);
            Assert.AreEqual(original.InterfaceId, roundTripped.InterfaceId);
            Assert.AreEqual(original.TargetOutletPressureKpa, roundTripped.TargetOutletPressureKpa);
            Assert.AreEqual(original.InletPressureKpa, roundTripped.InletPressureKpa);
            Assert.AreEqual(original.OutletPressureKpa, roundTripped.OutletPressureKpa);
            Assert.AreEqual(original.FlowMolesPerSecond, roundTripped.FlowMolesPerSecond);
            Assert.AreEqual(original.Scenario, roundTripped.Scenario);
            Assert.AreEqual(original.AccessGranted, roundTripped.AccessGranted);
            Assert.AreEqual(original.AccessScanning, roundTripped.AccessScanning);
            Assert.AreEqual(original.AccessDenied, roundTripped.AccessDenied);

            reader.Store();
            writer.Store();
        }

        [Test]
        public void PumpSnapshotMapper_MapsPumpingScenario()
        {
            PumpInterfaceSnapshot snapshot = CreatePumpSnapshot();
            snapshot.Scenario = (byte)PumpScenario.Pumping;
            snapshot.FlowMolesPerSecond = 0.55f;

            PumpInterfaceViewModel model = PumpInterfaceSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual(PumpScenario.Pumping, model.Scenario);
            Assert.AreEqual("PUMPING", model.StatusBadgeText);
            Assert.AreEqual("Flowing — 12.3 L/s", model.FlowStatusText);
        }

        [Test]
        public void PumpSnapshotMapper_VolumePump_ShowsItsSetRate_AndNeverHoldsForATarget()
        {
            PumpInterfaceSnapshot snapshot = CreatePumpSnapshot();
            snapshot.Regulation = (byte)PumpRegulation.Volume;
            snapshot.TargetOutletPressureKpa = 0;
            snapshot.TargetLitresPerSecond = 500;
            snapshot.Powered = true;
            snapshot.Connected = true;
            snapshot.OutletPressureKpa = 900f;

            PumpInterfaceViewModel model = PumpInterfaceSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual("500 L/s", model.TargetValueText);
            Assert.AreEqual("Set flow rate", model.TargetTitle);
            StringAssert.DoesNotContain("holding", model.StatusSubline);
        }

        [Test]
        public void PumpSnapshotMapper_Thermomachine_ShowsKelvinAndCelsius()
        {
            PumpInterfaceSnapshot snapshot = CreatePumpSnapshot();
            snapshot.Regulation = (byte)PumpRegulation.Temperature;
            snapshot.TargetOutletPressureKpa = 73;
            snapshot.InletPressureKpa = 293.15f;
            snapshot.Powered = true;
            snapshot.Connected = true;

            PumpInterfaceViewModel model = PumpInterfaceSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual("73 K (-200 °C)", model.TargetValueText);
            Assert.AreEqual("73 K (-200 °C)", model.OutletPressureText);
            Assert.AreEqual("293.2 K (20 °C)", model.InletPressureText);
        }

        [TestCase(false, "Closed — no throughput.")]
        [TestCase(true, "Open — both sides at the same pressure.")]
        public void PumpSnapshotMapper_Valve_DescribesItsPosition(bool open, string expected)
        {
            PumpInterfaceSnapshot snapshot = CreatePumpSnapshot();
            snapshot.Regulation = (byte)PumpRegulation.None;
            snapshot.TargetOutletPressureKpa = 0;
            snapshot.Powered = open;
            snapshot.Connected = true;

            Assert.AreEqual(expected, PumpInterfaceSnapshotMapper.ToViewModel(snapshot).StatusSubline);
        }

        private static PumpInterfaceSnapshot CreatePumpSnapshot()
        {
            return new PumpInterfaceSnapshot
            {
                MachineObjectId = 210,
                InterfaceId = MachineInterfaceIds.Pump,
                Title = "PUMP · TEST",
                ModelLabel = "PMP-22 · pipe pump unit",
                DeviceTitle = "PMP-22",
                Subtitle = "Room 1 — Pipe Pump",
                PowerOk = true,
                Powered = true,
                Connected = true,
                Scenario = (byte)PumpScenario.Idle,
                AccessGranted = true,
                AccessScanning = false,
                AccessDenied = false,
                TargetOutletPressureKpa = 4500,
                InletPressureKpa = 101.3f,
                OutletPressureKpa = 4487.6f,
                FlowMolesPerSecond = 0.55f,
            };
        }

        private static VendingInterfaceSnapshot CreateVendingSnapshot()
        {
            return new VendingInterfaceSnapshot
            {
                MachineObjectId = 126,
                InterfaceId = MachineInterfaceIds.Vending,
                Title = "YOUTOOL VENDOMAT",
                Subtitle = "Room 2 — Tool Dispenser",
                ModelLabel = "VND-7 · tool dispenser",
                ConnectionStatus = MachineStatusLine.Powered,
                StockedReadout = "1/2",
                PowerOk = true,
                IdState = VendingIdState.Granted,
                RequiredAccess = (ulong)AccessLevel.Security,
                Balance = 275,
                Products = new[]
                {
                    new VendingProductSnapshot { Index = 0, Name = "Ration Bar", ItemId = "Items:RationBar", Stock = 4, Price = 25 },
                    new VendingProductSnapshot
                    {
                        Index = 3, Name = "Water Pouch", ItemId = "Items:WaterPouch", Stock = 0, Price = 50,
                        Tier = VendorTier.Premium,
                    },
                },
                TrayItemCount = 1,
                Tray0 = new VendingTrayItemSnapshot { Name = "Space Cola", ItemId = "Items:SpaceCola" },
                LogEntryCount = 1,
                Log0 = "[07:45] Space Cola dispensed to tray",
            };
        }
    }
}
