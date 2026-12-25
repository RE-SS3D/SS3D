using FishNet.Serializing;
using NUnit.Framework;
using SS3D.UI.MachineInterface;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The reagent dispenser's panel (UI bible "Reagent dispensers"): what crosses the network, and which of the bible's states
    /// a snapshot shows: ready, just poured, recharging, full, no vessel, and the drinks dispenser's words.
    /// </summary>
    public sealed class ReagentDispenserPanelTests
    {
        private static readonly DispenserReagentRow[] ChemTaps =
        {
            new() { Name = "Water", Color = new Color32(102, 153, 230, 255) },
            new() { Name = "Precursor A", Color = new Color32(179, 217, 77, 255) },
            new() { Name = "Precursor B", Color = new Color32(77, 128, 230, 255) },
            new() { Name = "Heat Precursor", Color = new Color32(230, 128, 51, 255) },
        };

        private static readonly int[] BeakerSteps = { 5, 10, 15, 20, 25, 30, 50 };

        [Test]
        public void Snapshot_RoundTrips()
        {
            ReagentDispenserInterfaceSnapshot original = Ready();
            original.MachineObjectId = 42;
            original.PouredTap = 2;
            original.PouredMl = 10f;
            original.Title = "Soda dispenser";

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteReagentDispenserInterfaceSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            ReagentDispenserInterfaceSnapshot read = reader.ReadReagentDispenserInterfaceSnapshot();

            Assert.AreEqual(42, read.MachineObjectId);
            Assert.AreEqual(original.InterfaceId, read.InterfaceId);
            Assert.AreEqual("Chemistry — Chem Dispenser", read.Subtitle);
            Assert.AreEqual(original.Drinks, read.Drinks);
            Assert.AreEqual("Soda dispenser", read.Title);
            Assert.AreEqual(4, read.Taps.Length);
            Assert.AreEqual("Precursor B", read.Taps[2].Name);
            Assert.AreEqual(new Color32(77, 128, 230, 255), read.Taps[2].Color);
            Assert.AreEqual(860f, read.ChargeMl);
            Assert.AreEqual(1000f, read.StoreMl);
            Assert.AreEqual(3f, read.RefillMlPerSecond);
            Assert.IsTrue(read.HasVessel);
            Assert.AreEqual("beaker", read.VesselName);
            Assert.IsTrue(read.VesselOpen);
            Assert.AreEqual(50f, read.CapacityMl);
            Assert.AreEqual(20f, read.VolumeMl);
            Assert.AreEqual(295.15f, read.VesselKelvin);
            Assert.AreEqual(2, read.Contents.Length);
            Assert.AreEqual(10f, read.Contents[1].Ml);
            CollectionAssert.AreEqual(BeakerSteps, read.StepsMl);
            Assert.AreEqual(1, read.StepIndex);
            Assert.AreEqual(2, read.PouredTap);
            Assert.AreEqual(10f, read.PouredMl);
        }

        [Test]
        public void Ready_PoursAtTheVesselsAmount()
        {
            ReagentDispenserInterfaceViewModel model = Map(Ready());

            Assert.AreEqual("Ready", model.StatusHeadline);
            Assert.AreEqual(StatusTone.Success, model.StatusTone);
            Assert.IsTrue(model.TapsEnabled);
            Assert.AreEqual(-1, model.LitTap);
            Assert.AreEqual("Press a tap to pour", model.TapsHint);
            Assert.IsTrue(model.AmountsEnabled);
            Assert.AreEqual(1, model.StepIndex);
            Assert.AreEqual(0.86f, model.ChargeFraction, 0.001f);
            Assert.AreEqual("860 mL left · refills 3 mL a second", model.ChargeWords);
            Assert.AreEqual("Beaker", model.Vessel.Title);
            Assert.AreEqual("22 °C · room temperature", model.Vessel.TemperatureWords);
            Assert.IsFalse(model.Vessel.Full);
            Assert.AreEqual("Chem dispenser", model.Title);
            Assert.AreEqual(string.Empty, model.PourWords);
        }

        [Test]
        public void APress_LightsItsTapForAMoment()
        {
            ReagentDispenserInterfaceSnapshot snapshot = Ready();
            snapshot.PouredTap = 2;
            snapshot.PouredMl = 10f;

            ReagentDispenserInterfaceViewModel model = Map(snapshot);

            Assert.AreEqual("+10 mL", model.StatusHeadline);
            Assert.AreEqual("Precursor B", model.StatusWords);
            Assert.AreEqual(2, model.LitTap);
            Assert.AreEqual("Poured 10 mL of Precursor B", model.TapsHint);
            Assert.IsTrue(model.TapsEnabled, "the next press is open at once");
        }

        [Test]
        public void ShortOfCharge_TheTapsWaitForTheRefill()
        {
            ReagentDispenserInterfaceSnapshot snapshot = Ready();
            snapshot.ChargeMl = 6f;

            ReagentDispenserInterfaceViewModel model = Map(snapshot);

            Assert.AreEqual("Recharging", model.StatusHeadline);
            Assert.AreEqual(StatusTone.Warning, model.StatusTone);
            Assert.AreEqual("6 mL left", model.StatusWords);
            Assert.IsFalse(model.TapsEnabled);
            Assert.IsTrue(model.ChargeLow);
            Assert.AreEqual("Not enough charge for 10 mL", model.TapsHint);
        }

        [Test]
        public void ChargeForWhatTheRoomTakes_StillPours()
        {
            ReagentDispenserInterfaceSnapshot snapshot = Ready();
            snapshot.VolumeMl = 46f;
            snapshot.ChargeMl = 6f;

            ReagentDispenserInterfaceViewModel model = Map(snapshot);

            Assert.IsTrue(model.TapsEnabled, "4 mL of room costs 4 mL of charge");
            Assert.AreEqual("Ready", model.StatusHeadline);
        }

        [Test]
        public void AFullVessel_AsksToBeTakenOut()
        {
            ReagentDispenserInterfaceSnapshot snapshot = Ready();
            snapshot.VolumeMl = 50f;

            ReagentDispenserInterfaceViewModel model = Map(snapshot);

            Assert.AreEqual("Full", model.StatusHeadline);
            Assert.AreEqual("Take it out", model.StatusWords);
            Assert.IsFalse(model.TapsEnabled);
            Assert.IsTrue(model.Vessel.Full);
            Assert.AreEqual("The beaker is full", model.TapsHint);
        }

        [Test]
        public void NoVessel_GreysTheTapsAndAmounts()
        {
            ReagentDispenserInterfaceSnapshot snapshot = Ready();
            snapshot.HasVessel = false;
            snapshot.StepsMl = new int[0];
            snapshot.Contents = new DispenserReagentRow[0];

            ReagentDispenserInterfaceViewModel model = Map(snapshot);

            Assert.AreEqual("No vessel", model.StatusHeadline);
            Assert.AreEqual("Put one in", model.StatusWords);
            Assert.IsFalse(model.TapsEnabled);
            Assert.IsFalse(model.AmountsEnabled);
            Assert.AreEqual(-1, model.StepIndex);
            Assert.AreEqual("Put a vessel in first", model.TapsHint);
            Assert.AreEqual("Vessel", model.Vessel.Title);
        }

        [Test]
        public void TheDrinksDispenser_PoursChilledWithoutRecipes()
        {
            ReagentDispenserInterfaceSnapshot snapshot = Ready();
            snapshot.Drinks = true;
            snapshot.DispenseKelvin = 274.5f;
            snapshot.VesselKelvin = 274.5f;
            snapshot.ChargeMl = 1000f;
            snapshot.VesselName = "drinking glass";

            ReagentDispenserInterfaceViewModel model = Map(snapshot);

            Assert.IsTrue(model.Drinks);
            Assert.AreEqual("Drinks dispenser", model.Title);
            Assert.AreEqual("BD-1 · drinks dispenser", model.ModelLabel);
            Assert.AreEqual("Pours chilled, at 1.4 °C", model.PourWords);
            Assert.AreEqual("1.4 °C · chilled", model.Vessel.TemperatureWords);
            Assert.AreEqual("1000 mL left", model.ChargeWords, "a full store doesn't say it refills");
            Assert.AreEqual("Drinking glass", model.Vessel.Title);
            Assert.AreEqual("A glass, a mug, a shaker", model.Vessel.EmptyWords);
        }

        private static ReagentDispenserInterfaceViewModel Map(ReagentDispenserInterfaceSnapshot snapshot) =>
            ReagentDispenserInterfaceSnapshotMapper.ToViewModel(snapshot);

        // The bible's "ready" state: a 50 mL beaker holding 10 mL each of water and Precursor A, pouring 10 a press.
        private static ReagentDispenserInterfaceSnapshot Ready() => new()
        {
            InterfaceId = MachineInterfaceIds.ReagentDispenser,
            Subtitle = "Chemistry — Chem Dispenser",
            Taps = ChemTaps,
            ChargeMl = 860f,
            StoreMl = 1000f,
            RefillMlPerSecond = 3f,
            HasVessel = true,
            VesselName = "beaker",
            VesselOpen = true,
            CapacityMl = 50f,
            VolumeMl = 20f,
            VesselKelvin = 295.15f,
            Contents = new[]
            {
                new DispenserReagentRow { Name = "Water", Color = ChemTaps[0].Color, Ml = 10f },
                new DispenserReagentRow { Name = "Precursor A", Color = ChemTaps[1].Color, Ml = 10f },
            },
            StepsMl = BeakerSteps,
            StepIndex = 1,
            PouredTap = -1,
        };
    }
}
