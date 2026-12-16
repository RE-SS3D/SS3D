using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Supermatter;

namespace EditorTests.Supermatter
{
    /// <summary>
    /// The crystal model against values worked out by hand from /tg/'s formulas (<c>SM/supermatter.dm</c>,
    /// digest §1–§2), one factor at a time.
    /// </summary>
    public class SupermatterModelTests
    {
        private const int Gases = AtmosConstants.DefaultGasCount;
        private static readonly int O2 = AtmosConstants.Oxygen.Value;
        private static readonly int N2 = AtmosConstants.Nitrogen.Value;
        private static readonly int Co2 = AtmosConstants.CarbonDioxide.Value;
        private static readonly int Steam = AtmosConstants.WaterVapour.Value;
        private static readonly int Plasma = AtmosConstants.Plasma.Value;

        [Test]
        public void PowerDecay_IsCubicThenLinear()
        {
            Assert.AreEqual(8f, SupermatterModel.PowerDecay(1000f), 0.001f);
            Assert.AreEqual(64f, SupermatterModel.PowerDecay(2000f), 0.01f);
            Assert.AreEqual(1000f, SupermatterModel.PowerDecay(5000f), 0.1f);
            Assert.AreEqual(5045.98f, SupermatterModel.PowerDecay(10000f), 0.1f);

            // The two pieces meet without a step near 5881 MeV.
            Assert.AreEqual(SupermatterModel.PowerDecay(5880f), SupermatterModel.PowerDecay(5882f), 2f);
        }

        [Test]
        public void GasMix_WeighsEachGasByShare_AndClampsHeatPowerAndInhibition()
        {
            var mix = new SupermatterGasMix();
            mix.Read(Moles((N2, 100f)), Gases, 300f);
            Assert.AreEqual(-2.5f, mix.HeatModifier, 1e-5f);
            Assert.AreEqual(0f, mix.HeatPowerGeneration, 1e-5f, "N₂'s −1 clamps to no heat power");

            mix.Read(Moles((Plasma, 50f), (O2, 50f)), Gases, 300f);
            Assert.AreEqual(7f, mix.HeatModifier, 1e-5f);
            Assert.AreEqual(0.275f, mix.PowerTransmission, 1e-5f);
            Assert.AreEqual(1f, mix.HeatPowerGeneration, 1e-5f);

            mix.Read(Moles((Co2, 10f)), Gases, 300f);
            Assert.AreEqual(1f, mix.PowerlossInhibition, 1e-5f);

            mix.Read(Moles((N2, 70f), (Steam, 30f)), Gases, 300f);
            Assert.AreEqual(1.55f, mix.HeatModifier, 1e-5f, "a third of steam undoes nitrogen's cooling");
            Assert.AreEqual(-0.075f, mix.PowerTransmission, 1e-5f);

            mix.Read(Moles((N2, 0.005f)), Gases, 300f);
            Assert.AreEqual(0f, mix.HeatModifier, "below 0.01 mol the gas counts as none");
        }

        [Test]
        public void InternalEnergy_InNitrogen_OnlyDecays()
        {
            SupermatterModel model = Run(1500f, Moles((N2, 300f)), 300f);
            Assert.AreEqual(1500f - 27f, model.InternalEnergy, 0.01f);
            Assert.AreEqual(-27f, model.InternalEnergyFactors.Get(SupermatterModel.DecayFactor), 0.01f);
        }

        [Test]
        public void InternalEnergy_OxygenTurnsHeatIntoPower()
        {
            SupermatterModel model = Run(0f, Moles((O2, 300f)), 300f);
            Assert.AreEqual(50f, model.InternalEnergyFactors.Get(SupermatterModel.HeatPowerFactor), 0.001f);
            Assert.AreEqual(50f - 0.001f, model.InternalEnergy, 0.001f);
        }

        [Test]
        public void InternalEnergy_CarbonDioxideCancelsDecay()
        {
            SupermatterModel model = Run(2000f, Moles((Co2, 300f)), 300f);
            Assert.AreEqual(-68.921f, model.InternalEnergyFactors.Get(SupermatterModel.DecayFactor), 0.01f);
            Assert.AreEqual(68.921f, model.InternalEnergyFactors.Get(SupermatterModel.DecayNegationFactor), 0.01f);
            Assert.AreEqual(2050f, model.InternalEnergy, 0.01f);
        }

        [Test]
        public void ExternalPower_AndProjectiles_FeedTheNextStep()
        {
            var model = new SupermatterModel();
            model.AbsorbProjectile(30f, bullet: false);
            Step(model, Moles((N2, 300f)), 300f);
            Assert.AreEqual(60f, model.InternalEnergyFactors.Get(SupermatterModel.ExternalPowerFactor), 1e-4f);
            Assert.AreEqual(0f, model.Damage, 1e-4f, "a laser does no damage");

            model.AbsorbProjectile(20f, bullet: true);
            Step(model, Moles((N2, 300f)), 300f);
            Assert.AreEqual(40f, model.InternalEnergyFactors.Get(SupermatterModel.ExternalPowerFactor), 1e-4f);
            Assert.AreEqual(4f, model.DamageFactors.Get(SupermatterModel.ExternalDamageFactor), 1e-4f);
        }

        [Test]
        public void MatterTrickle_DrainsATenthAStep_AtLeastForty()
        {
            var model = new SupermatterModel();
            model.AddMatter(800f);
            Step(model, Moles((N2, 300f)), 300f);
            Assert.AreEqual(80f, model.InternalEnergyFactors.Get(SupermatterModel.TrickleFactor), 1e-4f);
            Assert.AreEqual(720f, model.MatterTrickle, 1e-3f);

            model = new SupermatterModel();
            model.AddMatter(100f);
            Step(model, Moles((N2, 300f)), 300f);
            Assert.AreEqual(40f, model.InternalEnergyFactors.Get(SupermatterModel.TrickleFactor), 1e-4f);
        }

        [Test]
        public void TemperatureLimit_RisesWithFewMoles()
        {
            Assert.AreEqual(626.3f, Run(0f, Moles((N2, 50f)), 300f).TemperatureLimit, 0.01f);
            Assert.AreEqual(469.725f, Run(0f, Moles((N2, 150f)), 300f).TemperatureLimit, 0.01f);
            Assert.AreEqual(313.15f, Run(0f, Moles((N2, 300f)), 300f).TemperatureLimit, 0.01f);
        }

        [Test]
        public void Damage_HeatingAndHealing_AroundTheLimit()
        {
            SupermatterModel hot = Run(0f, Moles((N2, 300f)), 313.15f + 2400f);
            Assert.AreEqual(0.1f, hot.DamageFactors.Get(SupermatterModel.HeatingDamageFactor), 1e-4f);

            SupermatterModel hotter = Run(0f, Moles((N2, 300f)), 313.15f + 6000f);
            Assert.AreEqual(0.15f, hotter.DamageFactors.Get(SupermatterModel.HeatingDamageFactor), 1e-4f);

            var cool = new SupermatterModel { Damage = 1f };
            Step(cool, Moles((N2, 300f)), 13.15f);
            Assert.AreEqual(-0.05f, cool.DamageFactors.Get(SupermatterModel.HealingFactor), 1e-4f);
            Assert.AreEqual(0.95f, cool.Damage, 1e-4f);
        }

        [Test]
        public void Damage_FromChargeMolesAndSpace()
        {
            // CO₂ holds power steady, so the charge is the starting power plus T/6.
            SupermatterModel charged = Run(7000f, Moles((Co2, 300f)), 313.15f);
            Assert.AreEqual((7000f + 313.15f / 6f - 5000f) / 40000f, charged.DamageFactors.Get(SupermatterModel.ChargeDamageFactor), 1e-4f);

            Assert.AreEqual(0.05f, Run(0f, Moles((N2, 1960f)), 300f).DamageFactors.Get(SupermatterModel.MolarDamageFactor), 1e-4f);
            Assert.AreEqual(0.1f, Run(0f, Moles((N2, 3400f)), 300f).DamageFactors.Get(SupermatterModel.MolarDamageFactor), 1e-4f);

            var spaced = new SupermatterModel { InternalEnergy = 1500f };
            float temperature = 300f;
            spaced.Step(Moles((N2, 300f)), Gases, ref temperature, spaced: true, pressureKpa: 100f);
            Assert.AreEqual(1473f * 0.000125f, spaced.DamageFactors.Get(SupermatterModel.SpaceDamageFactor), 1e-5f);
            Assert.AreEqual(0f, spaced.DamageFactors.Get(SupermatterModel.HealingFactor), "no healing in space");
        }

        [Test]
        public void ExternalDamage_ShrinksTowardTheEmergencyPoint()
        {
            var model = new SupermatterModel { Damage = 60f };
            model.AddExternalDamage(10f);
            Step(model, Moles((N2, 300f)), 300f);
            Assert.AreEqual(2f, model.DamageFactors.Get(SupermatterModel.ExternalDamageFactor), 1e-4f);
        }

        [Test]
        public void Waste_InNitrogen_IsHalved()
        {
            var model = new SupermatterModel { InternalEnergy = 1500f };
            float[] moles = Moles((N2, 100f));
            float temperature = 300f;
            model.Step(moles, Gases, ref temperature, spaced: false, pressureKpa: 100f);

            Assert.AreEqual(0.5f, model.WasteMultiplier, 1e-5f);
            Assert.AreEqual(419.68f, temperature, 0.01f);
            Assert.AreEqual(0.7365f, moles[Plasma], 1e-4f);
            Assert.AreEqual(2.6298f, moles[O2], 1e-3f);
            Assert.AreEqual(100f, moles[N2], 1e-5f, "the gas it took all goes back");
        }

        [Test]
        public void Waste_InPlasma_RunsThirtyTimesDirtierThanNitrogen()
        {
            var model = new SupermatterModel { InternalEnergy = 1000f };
            float[] moles = Moles((Plasma, 100f));
            float temperature = 300f;
            model.Step(moles, Gases, ref temperature, spaced: false, pressureKpa: 100f);
            Assert.AreEqual(15f, model.WasteMultiplier, 1e-4f);
            // ~1041 MeV after heat gain and decay: 1041 × 0.65 × 15 / 650 ≈ 15.6 mol of new plasma (multiplier 15 against N₂'s 0.5).
            Assert.AreEqual(15.6f, moles[Plasma] - 100f, 0.1f);
        }

        [Test]
        public void NoGas_NoWaste()
        {
            var model = new SupermatterModel { InternalEnergy = 1000f };
            float[] moles = new float[Gases];
            float temperature = AtmosConstants.SpaceTemperature;
            model.Step(moles, Gases, ref temperature, spaced: true, pressureKpa: 0f);
            Assert.AreEqual(0f, moles[Plasma]);
            Assert.AreEqual(0f, moles[O2]);
            Assert.Greater(model.Damage, 0f, "space wears it down");
        }

        [Test]
        public void Status_FollowsDamageAndCountdown()
        {
            Assert.AreEqual(SupermatterStatus.Inactive, Run(0f, Moles((N2, 300f)), 100f).Status);
            Assert.AreEqual(SupermatterStatus.Normal, Run(1000f, Moles((N2, 300f)), 100f).Status);
            Assert.AreEqual(SupermatterStatus.Notify, Run(1000f, Moles((N2, 300f)), 290f).Status);
            Assert.AreEqual(SupermatterStatus.Inactive, Run(0f, Moles((N2, 300f)), 290f).Status, "no energy reads Inactive, not Near limit");
            Assert.AreEqual(SupermatterStatus.Warning, new SupermatterModel { Damage = 5f }.Status);
            Assert.AreEqual(SupermatterStatus.Danger, new SupermatterModel { Damage = 60f }.Status);
            Assert.AreEqual(SupermatterStatus.Emergency, new SupermatterModel { Damage = 75f }.Status);
            Assert.AreEqual(SupermatterStatus.Delaminating, new SupermatterModel { CountingDown = true }.Status);
        }

        [Test]
        public void NormalZap_DischargesATenth_OnTheIntervalPowerSets()
        {
            // Cold CO₂: no heat power and no decay, so power holds at 1000 MeV.
            var model = new SupermatterModel { InternalEnergy = 1000f };
            Step(model, Moles((Co2, 300f)), 0f);
            Assert.AreEqual(52000f, model.Zaps.NormalZapEnergy, 0.5f);
            Assert.AreEqual(468000f, model.Zaps.NormalPool, 0.5f);

            // Every 4 − 1 = 3 s at 1000 MeV: the next arc is on the 8th step (4 s).
            int nextZap = 0;
            for (int step = 2; step <= 10 && nextZap == 0; step++)
            {
                Step(model, Moles((Co2, 300f)), 0f);
                if (model.Zaps.NormalZapEnergy > 0f)
                    nextZap = step;
            }

            Assert.AreEqual(8, nextZap);
        }

        [Test]
        public void HighPowerZaps_ByBand_TakeATenthTogether()
        {
            Assert.AreEqual(0, SupermatterZapAccumulator.HighPowerZapCount(5000f));
            Assert.AreEqual(2, SupermatterZapAccumulator.HighPowerZapCount(6000f));
            Assert.AreEqual(3, SupermatterZapAccumulator.HighPowerZapCount(8000f));
            Assert.AreEqual(4, SupermatterZapAccumulator.HighPowerZapCount(9500f));

            var model = new SupermatterModel { InternalEnergy = 8000f };
            Step(model, Moles((Co2, 300f)), 0f);
            Assert.AreEqual(3, model.Zaps.HighZapCount);
            float total = 0f;
            for (int i = 0; i < model.Zaps.HighZapCount; i++)
                total += model.Zaps.HighZapEnergy(i);

            Assert.AreEqual(1.28e6f, total, 10f);
        }

        private static SupermatterModel Run(float power, float[] moles, float temperature)
        {
            var model = new SupermatterModel { InternalEnergy = power };
            Step(model, moles, temperature);
            return model;
        }

        private static void Step(SupermatterModel model, float[] moles, float temperature)
        {
            model.Step(moles, Gases, ref temperature, spaced: false, pressureKpa: 100f);
        }

        private static float[] Moles(params (int Gas, float Moles)[] gases)
        {
            float[] moles = new float[Gases];
            foreach ((int gas, float amount) in gases)
                moles[gas] = amount;

            return moles;
        }
    }
}
