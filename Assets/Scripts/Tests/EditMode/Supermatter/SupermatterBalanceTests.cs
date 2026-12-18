using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Supermatter
{
    /// <summary>
    /// The engine as a whole on the real atmos grid, with combustion (supermatter-engine.plan.md balance-tests,
    /// Done when rows 1–3). These hold the heat-exchange and thermomachine constants to the target: the
    /// standard N₂ loop holds a 1500 MeV crystal with margin, and neglect ends in a delamination.
    /// </summary>
    public class SupermatterBalanceTests
    {
        private const int HeatExchangeSegments = 20;
        private const float ChamberNitrogenPerCell = 200f;
        private const float LoopNitrogen = 1500f;
        private const float StandardPower = 1500f;

        private List<GameObject> _instantiated;
        private SupermatterEngineRig _rig;
        private float _peakLoopKpa;

        [SetUp]
        public void SetUp() => _instantiated = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            _rig?.Dispose();
            _rig = null;
            _peakLoopKpa = 0f;
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void NitrogenEngine_At1500MeV_HoldsIntegrity_InAWorkingLoop()
        {
            _rig = BuildEngine();
            _rig.EmitterHoldMeV = StandardPower;

            RunLogged(600f);

            Assert.AreEqual(100f, _rig.Model.IntegrityPercent, 0.01f, _rig.Describe());
            Assert.Less(_rig.Model.Gas.Temperature, 0.8f * _rig.Model.TemperatureLimit, "margin below the limit: " + _rig.Describe());
            Assert.Greater(_rig.WasteFiltered, 0f, "the filter took waste out");
            Assert.Less(_peakLoopKpa, PipeStress.RatingKpa, "a working loop never strains its pipes");
        }

        // The plan expected lost cooling alone to burst the loop. It doesn't: the return vent keeps the loop's gas at its
        // standing charge, and heat alone brings that to about a quarter of the rating by the time the crystal goes.
        [Test]
        public void LoopWithoutCooling_StaysUnderThePipeRating_UntilTheDelamination()
        {
            _rig = BuildEngine(coolInSpace: false);
            _rig.EmitterHoldMeV = StandardPower;
            _rig.FreezerOn = false;
            _rig.FilterOn = false;

            RunLogged(1800f, rig => rig.Model.PastExplosionPoint);

            Assert.IsTrue(_rig.Model.PastExplosionPoint, _rig.Describe());
            Assert.Less(_peakLoopKpa, PipeStress.RatingKpa, _rig.Describe());
        }

        [Test]
        public void LoopWithoutCoolingOrReturn_PassesThePipeRating_BeforeTheDelamination()
        {
            _rig = BuildEngine(coolInSpace: false);
            _rig.EmitterHoldMeV = StandardPower;
            _rig.FreezerOn = false;
            _rig.FilterOn = false;
            _rig.ReturnOn = false;

            RunLogged(1800f, rig => rig.Model.PastExplosionPoint || _peakLoopKpa > PipeStress.RatingKpa);

            Assert.Greater(_peakLoopKpa, PipeStress.RatingKpa, _rig.Describe());
            Assert.IsFalse(_rig.Model.PastExplosionPoint, _rig.Describe());
        }

        [Test]
        public void Blackout_WithOnlyTheHeatExchangers_DoesNotDelaminate()
        {
            _rig = BuildEngine();
            _rig.EmitterHoldMeV = StandardPower;
            _rig.Run(120f);

            // Emitters and freezer lose power; the pump and the space loop keep going.
            _rig.EmitterHoldMeV = 0f;
            _rig.FreezerOn = false;
            RunLogged(600f);

            Assert.Greater(_rig.Model.IntegrityPercent, 50f, _rig.Describe());
            Assert.Less(_rig.Model.InternalEnergy, StandardPower, "power decays without emitters");
        }

        [Test]
        public void StoppedLoop_EndsInADelamination()
        {
            _rig = BuildEngine();
            _rig.EmitterHoldMeV = StandardPower;
            _rig.Run(60f);

            _rig.PumpOn = false;
            _rig.FilterOn = false;
            _rig.FreezerOn = false;
            RunLogged(3600f, rig => rig.Model.PastExplosionPoint);

            Assert.IsTrue(_rig.Model.PastExplosionPoint, _rig.Describe());
        }

        [Test]
        public void UnfilteredWaste_IgnitesTheChamber_AndIntegrityFalls()
        {
            _rig = BuildEngine();
            _rig.EmitterHoldMeV = StandardPower;
            _rig.FilterOn = false;

            RunLogged(1800f, rig => rig.Model.IntegrityPercent < 90f);

            Assert.Greater(_rig.ChamberMoles(AtmosConstants.CarbonDioxide), 1f, "plasma burned in the chamber: " + _rig.Describe());
            Assert.Less(_rig.Model.IntegrityPercent, 90f, _rig.Describe());
        }

        // Owner, 2026-12-17: an engine that ran hot could never be saved, because its vents shut at 200 kPa.
        [TestCase(false)]
        [TestCase(true)]
        public void OverheatedChamber_Recovers_OnceVentsCheckTheirPipe(bool scrubbersWide)
        {
            OverheatThenRestoreCooling();
            _rig.VentLineMinimumKpa = 150;
            _rig.ScrubbersWide = scrubbersWide;

            RunLogged(600f, rig => rig.Model.PastExplosionPoint);

            Assert.Less(_rig.Model.Gas.Temperature, _rig.Model.TemperatureLimit, _rig.Describe());
            Assert.Greater(_rig.Model.IntegrityPercent, 90f, _rig.Describe());
        }

        [Test]
        public void OverheatedChamber_IsLost_WhileVentsWaitForTheRoomToDropTo200Kpa()
        {
            OverheatThenRestoreCooling();
            _rig.VentRoomTargetKpa = 200;

            RunLogged(1800f, rig => rig.Model.PastExplosionPoint);

            Assert.IsTrue(_rig.Model.PastExplosionPoint, _rig.Describe());
        }

        /// <summary>Stops the loop until the chamber is at 500 kPa, then turns the emitters off and the cooling back on.</summary>
        private void OverheatThenRestoreCooling()
        {
            _rig = BuildEngine();
            _rig.EmitterHoldMeV = StandardPower;
            _rig.Run(60f);
            SetCooling(false);
            _rig.Run(600f, rig => rig.ChamberPressure() >= 500f);
            Assert.GreaterOrEqual(_rig.ChamberPressure(), 500f, _rig.Describe());

            _rig.EmitterHoldMeV = 0f;
            _rig.RealDevices = true;
            SetCooling(true);
        }

        private void SetCooling(bool on)
        {
            _rig.PumpOn = on;
            _rig.FilterOn = on;
            _rig.FreezerOn = on;
        }

        private SupermatterEngineRig BuildEngine(bool coolInSpace = true) =>
            new(_instantiated, HeatExchangeSegments, ChamberNitrogenPerCell, LoopNitrogen, coolInSpace);

        private void RunLogged(float seconds, System.Func<SupermatterEngineRig, bool> stop = null)
        {
            const float logEvery = 60f;
            for (float run = 0f; run < seconds; run += logEvery)
            {
                bool stopped = false;
                _rig.Run(Mathf.Min(logEvery, seconds - run), rig =>
                {
                    _peakLoopKpa = Mathf.Max(_peakLoopKpa, rig.Loop.GetPressure(AtmosConstants.DefaultGasCount));
                    return stopped = stop != null && stop(rig);
                });
                Debug.Log($"[SM balance] {TestContext.CurrentContext.Test.Name}: {_rig.Describe()}, loop peak {_peakLoopKpa:F0} kPa");
                if (stopped)
                    return;
            }
        }
    }
}
