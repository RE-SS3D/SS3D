using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Supermatter;
using SS3D.UI.MachineInterface;
using UnityEngine;

namespace EditorTests.Supermatter
{
    /// <summary>
    /// The supermatter monitor's data (plan phase 4, <c>monitor-data</c>): the snapshot built from a model,
    /// /tg/'s high-energy bonus, the wire format and the rows the approved bible card draws.
    /// </summary>
    public class SupermatterMonitorTests
    {
        private const int GasCount = AtmosConstants.DefaultGasCount;
        private static readonly int O2 = AtmosConstants.Oxygen.Value;
        private static readonly int N2 = AtmosConstants.Nitrogen.Value;
        private static readonly int Co2 = AtmosConstants.CarbonDioxide.Value;
        private static readonly int Plasma = AtmosConstants.Plasma.Value;

        private static readonly GasPanelRow[] Rows =
        {
            new() { Id = (byte)O2, Symbol = "O2", Name = "Oxygen", Color = new Color32(80, 160, 255, 255) },
            new() { Id = (byte)N2, Symbol = "N2", Name = "Nitrogen", Color = new Color32(200, 60, 60, 255) },
            new() { Id = (byte)Co2, Symbol = "CO2", Name = "Carbon dioxide", Color = new Color32(90, 90, 90, 255) },
            new() { Id = (byte)Plasma, Symbol = "Plasma", Name = "Plasma", Color = new Color32(255, 100, 200, 255), Toxic = true },
        };

        [Test]
        public void Snapshot_CarriesHeadlines_AndFactorsPerSecond()
        {
            SupermatterModel model = Run(1500f, Moles((N2, 300f), (O2, 100f)), 300f);
            SupermatterMonitorSnapshot snapshot = Build(model);

            Assert.IsTrue(snapshot.HasCrystal);
            Assert.AreEqual((byte)model.Status, snapshot.Status);
            Assert.AreEqual(model.InternalEnergy, snapshot.InternalEnergy);
            Assert.AreEqual(model.TemperatureLimit, snapshot.TemperatureLimitKelvin);
            Assert.AreEqual(model.Gas.TotalMoles, snapshot.Moles);
            Assert.AreEqual(model.InternalEnergyFactors.Count, snapshot.EnergyFactors.Length);
            Assert.AreEqual(SupermatterModel.DecayFactor, snapshot.EnergyFactors[3].Name);
            Assert.AreEqual(model.InternalEnergyFactors[3] * 2f, snapshot.EnergyFactors[3].Value, 1e-4f, "two steps a second");
            Assert.AreEqual(model.ZapTransmissionRate * model.InternalEnergy, snapshot.ArcPowerWatts, 1f, "no bonus below 5000 MeV");
            Assert.AreEqual(2, snapshot.ArcFactors.Length);
            Assert.AreEqual(-1f, snapshot.CountdownSeconds, "no countdown");
            Assert.AreEqual(0.75f, snapshot.Fractions[1], 0.01f, "N2 is three quarters of what's absorbed");
            Assert.AreEqual(0f, snapshot.Fractions[3]);
        }

        [Test]
        public void Snapshot_IntegrityFactors_AreDamageNegatedPerSecond()
        {
            // Hot plasma well over the limit: heating damage.
            SupermatterModel model = Run(1500f, Moles((Plasma, 300f)), 2000f);
            SupermatterMonitorSnapshot snapshot = Build(model);

            int heating = IndexOf(snapshot.IntegrityFactors, SupermatterModel.HeatingDamageFactor);
            Assert.Greater(model.DamageFactors.Get(SupermatterModel.HeatingDamageFactor), 0f);
            Assert.AreEqual(-2f * model.DamageFactors.Get(SupermatterModel.HeatingDamageFactor), snapshot.IntegrityFactors[heating].Value, 1e-5f);
        }

        [Test]
        public void HighEnergyBonus_MatchesTgMonitor()
        {
            Assert.AreEqual(0f, SupermatterMonitorSnapshotBuilder.HighEnergyBonus(5000f, 5.2e6f));

            // The bible's emergency state: 6100 MeV, 6.34 MW base + 1.08 MW gas → 124.6 MW bonus, 132 MW in all.
            float transmission = 7.42e6f;
            float bonus = SupermatterMonitorSnapshotBuilder.HighEnergyBonus(6100f, transmission);
            Assert.AreEqual((transmission + 19.52e6f * 3f) * 2f - transmission, bonus, 64f);
            Assert.AreEqual(132e6f, transmission + bonus, 0.5e6f);

            // 9100 MeV: four extra arc rounds, every arc ×4.
            Assert.AreEqual((1e7f + 29.12e6f * 4f) * 4f - 1e7f, SupermatterMonitorSnapshotBuilder.HighEnergyBonus(9100f, 1e7f), 256f);
        }

        [Test]
        public void Snapshot_AboveThreshold_ListsTheBonus()
        {
            // Cold CO₂: no heat power and no decay, so power holds at 6000 MeV.
            SupermatterModel model = Run(6000f, Moles((Co2, 300f)), 0f);
            SupermatterMonitorSnapshot snapshot = Build(model);

            Assert.AreEqual(3, snapshot.ArcFactors.Length);
            Assert.AreEqual(SupermatterMonitorSnapshotBuilder.HighEnergyBonusFactor, snapshot.ArcFactors[2].Name);
            Assert.AreEqual(snapshot.ArcFactors[0].Value + snapshot.ArcFactors[1].Value + snapshot.ArcFactors[2].Value, snapshot.ArcPowerWatts, 64f);
        }

        [Test]
        public void Snapshot_Countdown_OnlyWhileCountingDown()
        {
            var model = new SupermatterModel { CountingDown = true };
            Assert.AreEqual(9f, Build(model, 9f).CountdownSeconds);
            model.CountingDown = false;
            Assert.AreEqual(-1f, Build(model, 9f).CountdownSeconds);
        }

        [Test]
        public void Snapshot_WithoutCrystal_IsEmpty()
        {
            SupermatterMonitorSnapshot snapshot = Build(null);
            Assert.IsFalse(snapshot.HasCrystal);
            Assert.IsEmpty(snapshot.ArcFactors);
            Assert.AreEqual("No crystal", SupermatterMonitorSnapshotMapper.ToViewModel(snapshot).StatusText);
        }

        [Test]
        public void Snapshot_RoundTrips()
        {
            SupermatterModel model = Run(6000f, Moles((Co2, 300f)), 0f);
            model.CountingDown = true;
            SupermatterMonitorSnapshot original = Build(model, 7.5f);
            original.InterfaceId = MachineInterfaceIds.SupermatterMonitor;
            original.Subtitle = "Engine Room — Supermatter Monitor";

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteSupermatterMonitorSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            SupermatterMonitorSnapshot read = reader.ReadSupermatterMonitorSnapshot();
            reader.Store();
            writer.Store();

            Assert.AreEqual(original.InterfaceId, read.InterfaceId);
            Assert.AreEqual(original.Subtitle, read.Subtitle);
            Assert.AreEqual(original.Powered, read.Powered);
            Assert.AreEqual(original.Status, read.Status);
            Assert.AreEqual(original.ArcPowerWatts, read.ArcPowerWatts);
            Assert.AreEqual(7.5f, read.CountdownSeconds);
            Assert.AreEqual(original.ArcFactors.Length, read.ArcFactors.Length);
            Assert.AreEqual(original.ArcFactors[2].Name, read.ArcFactors[2].Name);
            Assert.AreEqual(original.WasteFactors[1].Value, read.WasteFactors[1].Value);
            Assert.AreEqual(Rows.Length, read.Gases.Length);
            Assert.AreEqual(original.Fractions[2], read.Fractions[2]);
        }

        [Test]
        public void ViewModel_DrawsTheSixRows_WithTheirFactors()
        {
            SupermatterModel model = Run(1350f, Moles((N2, 300f), (O2, 30f)), 230f);
            SupermatterMonitorSnapshot snapshot = Build(model);
            snapshot.Powered = true;
            SupermatterMonitorViewModel view = SupermatterMonitorSnapshotMapper.ToViewModel(snapshot);

            Assert.AreEqual("Normal", view.StatusText);
            Assert.AreEqual(StatusTone.Success, view.StatusTone);
            Assert.AreEqual(6, view.Metrics.Count);
            Assert.AreEqual(SupermatterMonitorSnapshotMapper.TemperatureKey, view.Metrics[4].Key);
            Assert.Greater(view.Metrics[4].LimitPercent, view.Metrics[4].BarPercent, "the gas is below its limit");
            Assert.AreEqual(StatusTone.Info, view.Metrics[2].Tone, "arc power stays neutral");
            Assert.IsTrue(view.Metrics[1].Factors.Exists(f => f.Name == "Internal power decay" && f.ValueText.StartsWith("−")));

            Assert.AreEqual("N2", view.Gases[0].Symbol, "largest first");
            Assert.IsTrue(view.Gases[0].Effects.Exists(e => e.Name == "Waste" && e.ValueText == "−250 %"));
            Assert.IsFalse(view.CountdownVisible);
        }

        [Test]
        public void ViewModel_States()
        {
            SupermatterMonitorSnapshot snapshot = Build(new SupermatterModel());
            snapshot.Powered = true;
            Assert.AreEqual("Inactive", SupermatterMonitorSnapshotMapper.ToViewModel(snapshot).StatusText);

            var model = new SupermatterModel { CountingDown = true };
            snapshot = Build(model, 8.2f);
            snapshot.Powered = true;
            SupermatterMonitorViewModel view = SupermatterMonitorSnapshotMapper.ToViewModel(snapshot);
            Assert.AreEqual("Delaminating", view.StatusText);
            Assert.AreEqual("DELAM", view.StatusBadge);
            Assert.IsTrue(view.CountdownVisible);
            Assert.AreEqual("Delamination in 9 s", view.CountdownTitle);

            snapshot.Powered = false;
            view = SupermatterMonitorSnapshotMapper.ToViewModel(snapshot);
            Assert.AreEqual("No power", view.StatusText);
            Assert.IsEmpty(view.Metrics, "a dark screen shows no numbers");
        }

        [Test]
        public void Formatting_FollowsTheCard()
        {
            Assert.AreEqual("1.44 MW", SupermatterMonitorSnapshotMapper.Watts(1.44e6f));
            Assert.AreEqual("132 MW", SupermatterMonitorSnapshotMapper.Watts(132e6f));
            Assert.AreEqual("0 W", SupermatterMonitorSnapshotMapper.Watts(0f));
            Assert.AreEqual("780 kW", SupermatterMonitorSnapshotMapper.Watts(779.51e3f));
            Assert.AreEqual("13.2 MW", SupermatterMonitorSnapshotMapper.Watts(13.24e6f));
            Assert.AreEqual("1 350", SupermatterMonitorSnapshotMapper.Grouped(1350f));
            Assert.AreEqual("313", SupermatterMonitorSnapshotMapper.Grouped(313.15f));
            Assert.AreEqual("−0.10", SupermatterMonitorSnapshotMapper.Signed(-0.1f, "F2"));
            Assert.AreEqual("Low moles heat resistance", SupermatterMonitorSnapshotMapper.SentenceCase(SupermatterModel.LowMolesResistanceFactor));
        }

        private static SupermatterMonitorSnapshot Build(SupermatterModel model, float countdown = 0f)
        {
            var snapshot = new SupermatterMonitorSnapshot { Powered = true };
            SupermatterMonitorSnapshotBuilder.Fill(ref snapshot, model, countdown, Rows);
            return snapshot;
        }

        private static int IndexOf(SupermatterMonitorFactor[] factors, string name)
        {
            for (int i = 0; i < factors.Length; i++)
            {
                if (factors[i].Name == name)
                    return i;
            }

            Assert.Fail($"no factor {name}");
            return -1;
        }

        private static SupermatterModel Run(float power, float[] moles, float temperature)
        {
            var model = new SupermatterModel { InternalEnergy = power };
            Step(model, moles, temperature);
            return model;
        }

        private static void Step(SupermatterModel model, float[] moles, float temperature)
        {
            model.Step(moles, GasCount, ref temperature, spaced: false, pressureKpa: 100f);
        }

        private static float[] Moles(params (int Gas, float Moles)[] gases)
        {
            float[] moles = new float[GasCount];
            foreach ((int gas, float amount) in gases)
                moles[gas] = amount;

            return moles;
        }
    }
}
