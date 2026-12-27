using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Tests;
using System.Reflection;
using UnityEngine;

namespace EditorTests.Atmospherics
{
    public sealed class AtmosPortDeviceTests
    {
        [TestCase(0f, 0, false)]
        [TestCase(50f, 0, false)]
        [TestCase(101f, 101, false)]
        [TestCase(101.0f, 102, true)]
        [TestCase(150f, 101, false)]
        public void Vent_ShouldVentToTurf_RespectsTargetPressure(float turfPressureKpa, int targetKpa, bool expected)
        {
            Assert.AreEqual(expected, VentController.ShouldVentToTurf(turfPressureKpa, targetKpa));
        }

        [Test]
        public void Vent_ChecksTheRoom_FillsItFromAWeakerLine_ToItsTargetAndNoFurther()
        {
            Assert.AreEqual(20f, Vent(roomKpa: 0f, roomTarget: 101, lineKpa: 40f), 0.001f, "rated flow, whatever the line's pressure");
            Assert.AreEqual(AtmosPipeThermo.GetMolesForPressure(1f, 293f, AtmosConstants.CellVolume), Vent(roomKpa: 100f, roomTarget: 101, lineKpa: 40f), 0.001f);
            Assert.AreEqual(0f, Vent(roomKpa: 101f, roomTarget: 101, lineKpa: 4000f));
        }

        [Test]
        public void Vent_ChecksItsLine_EmptiesItIntoAnyRoom_DownToItsMinimum()
        {
            Assert.AreEqual(20f, Vent(roomKpa: 900f, roomTarget: null, lineKpa: 300f, lineMinimum: 0), 0.001f, "an overheated chamber doesn't shut it");
            Assert.AreEqual(AtmosPipeThermo.GetMolesForPressure(2f, 293f, 10f), Vent(roomKpa: 900f, roomTarget: null, lineKpa: 152f, lineMinimum: 150), 0.001f);
            Assert.AreEqual(0f, Vent(roomKpa: 0f, roomTarget: null, lineKpa: 150f, lineMinimum: 150));
        }

        [Test]
        public void Vent_WithBothChecks_StopsAtWhicheverComesFirst_AndNeverPushesPast50Atmospheres()
        {
            Assert.AreEqual(0f, Vent(roomKpa: 120f, roomTarget: 101, lineKpa: 900f, lineMinimum: 0));
            Assert.AreEqual(0f, Vent(roomKpa: 20f, roomTarget: 101, lineKpa: 90f, lineMinimum: 100));
            Assert.AreEqual(20f, Vent(roomKpa: 900f, roomTarget: null, lineKpa: 1f), 0.001f, "with neither it just pumps");
            Assert.AreEqual(0f, Vent(roomKpa: AtmosPortConstants.VentMaxPressureKpa, roomTarget: null, lineKpa: 9000f));
        }

        [Test]
        public void Vent_Overclocked_PushesPast50Atmospheres_ButStillMindsItsChecks()
        {
            const float Limit = AtmosPortConstants.VentMaxPressureKpa;
            Assert.AreEqual(20f, VentController.ComputeVentMoles(Limit, null, 9000f, null, 293f, 10f, 0.2f, overclocked: true), 0.001f);
            Assert.AreEqual(0f, VentController.ComputeVentMoles(Limit, 101, 9000f, null, 293f, 10f, 0.2f, overclocked: true));
        }

        [TestCase(true, true, false, false, PortLightState.On)]
        [TestCase(true, true, false, true, PortLightState.Overclocked)]
        [TestCase(true, true, true, true, PortLightState.Broken)]
        [TestCase(false, true, true, false, PortLightState.Broken)]
        [TestCase(false, true, false, true, PortLightState.Off)]
        [TestCase(true, false, true, true, PortLightState.Off)]
        public void VentLights_NeedPower_AndABrokenFanShowsOverAnythingElse(bool on, bool powered, bool broken, bool overclocked, PortLightState expected) =>
            Assert.AreEqual(expected, VentController.LightOf(on, powered, broken, overclocked));

        [TestCase(false, true, true, PortLightState.Off)]
        [TestCase(true, false, false, PortLightState.On)]
        [TestCase(true, false, true, PortLightState.Wide)]
        [TestCase(true, true, false, PortLightState.Siphon)]
        [TestCase(true, true, true, PortLightState.SiphonWide)]
        public void ScrubberLights_FollowItsModeAndReach(bool running, bool siphons, bool wide, PortLightState expected) =>
            Assert.AreEqual(expected, ScrubberController.LightOf(running, siphons, wide));

        [TestCase(0, 0f)]
        [TestCase(40, 4f)]
        [TestCase(100, 10f)]
        [TestCase(250, 10f)]
        public void VentFan_TakesLongerToRepairTheMoreItIsWorn(int wear, float seconds) =>
            Assert.AreEqual(seconds, VentController.RepairSeconds(wear), 0.001f);

        [Test]
        public void VentFan_WearsWhileOverclocked_BreaksAt100_AndARepairResetsIt()
        {
            GameObject device = new("Vent");
            try
            {
                NetworkObject networkObject = device.AddComponent<NetworkObject>();
                VentController vent = device.AddComponent<VentController>();
                PrivateFields.Set(vent, "_networkObjectCache", networkObject);
                vent.ServerSetOverclocked(true);
                Wear(vent, 40f);
                Assert.AreEqual(40, vent.FanWearPercent);
                vent.ServerRepairFan();
                Assert.AreEqual(0, vent.FanWearPercent);
                Assert.IsTrue(vent.IsOverclocked, "only a break ends an overclock, as in /tg/");

                Wear(vent, 99.5f);
                Assert.IsFalse(vent.IsBroken);
                Wear(vent, 0.5f);
                Assert.IsTrue(vent.IsBroken);
                Assert.IsFalse(vent.IsOverclocked, "the break ends it");
                vent.ServerSetOverclocked(true);
                Assert.IsFalse(vent.IsOverclocked, "a broken fan can't be overclocked");

                vent.ServerRepairFan();
                Assert.IsFalse(vent.IsBroken || vent.IsOverclocked, "it comes back at normal speed");
            }
            finally
            {
                Object.DestroyImmediate(device);
            }

            static void Wear(VentController vent, float seconds) => typeof(VentController)
                .GetMethod("WearFan", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(vent, new object[] { seconds / AtmosPortConstants.VentOverclockWearPerSecond });
        }

        [TestCase(0, 1f, 10)]
        [TestCase(101, 1f, 110)]
        [TestCase(101, -1f, 100)]
        [TestCase(0, 10f, 100)]
        [TestCase(AtmosPortConstants.VentMaxPressureKpa, -1f, 5060)]
        [TestCase(10, -10f, 0)]
        [TestCase(5060, 1f, AtmosPortConstants.VentMaxPressureKpa)]
        public void VentSettings_StepByTens_OntoRoundNumbers(int from, float delta, int expected) =>
            Assert.AreEqual(expected, VentController.StepPressureKpa(from, delta));

        [TestCase(500f, 100f, 12f)]
        [TestCase(100f, 100f, 12f)]
        [TestCase(0f, AtmosPortConstants.PortMaxDifferentialKpa / 2f, 6f)]
        [TestCase(100f, 400f, 0f)]
        public void Scrubber_PumpsUntilItsLineStandsTooFarOverTheRoom(float roomKpa, float lineKpa, float expected) =>
            Assert.AreEqual(expected, ScrubberController.ComputeScrubMoles(roomKpa, lineKpa, 60f, 0.2f), 0.001f);

        private static float Vent(float roomKpa, int? roomTarget, float lineKpa, int? lineMinimum = null) =>
            VentController.ComputeVentMoles(roomKpa, roomTarget, lineKpa, lineMinimum, lineKelvin: 293f, lineVolume: 10f, deltaTime: 0.2f);

        [TestCase(0f, 0, false)]
        [TestCase(101.3f, 0, false)]
        [TestCase(4487f, 4500, true)]
        [TestCase(4500f, 4500, false)]
        [TestCase(6218f, 4500, false)]
        public void Pump_ShouldPumpToOutlet_RespectsTargetPressure(float outletPressureKpa, int targetKpa, bool expected)
        {
            Assert.AreEqual(expected, AtmosPumpController.ShouldPumpToOutlet(outletPressureKpa, targetKpa));
        }

        [Test]
        public void Pump_ComputePumpFlow_StallsAboveMaxDifferential()
        {
            float budget = AtmosPortFlow.ComputePumpFlowMoles(
                101.3f,
                10_000f,
                AtmosPortConstants.PumpRatedFlowMolesPerSecond,
                AtmosPortConstants.PumpMaxDifferentialKpa,
                1f,
                out _,
                out bool stalled);

            Assert.IsTrue(stalled);
            Assert.AreEqual(0f, budget);
        }

        [TestCase(500f, 101.3f, 1f)]
        [TestCase(101.3f, 101.3f, 1f)]
        [TestCase(0f, 0f, 1f)]
        [TestCase(101.3f, 326.3f, 0.5f)]
        [TestCase(101.3f, 461.3f, 0.2f)]
        public void Pump_ComputePumpFlow_RunsAtRatedFlowThenTapersWithBackpressure(float inletKpa, float outletKpa, float expectedFactor)
        {
            float budget = AtmosPortFlow.ComputePumpFlowMoles(
                inletKpa,
                outletKpa,
                100f,
                450f,
                0.5f,
                out float differentialKpa,
                out bool stalled);

            Assert.IsFalse(stalled);
            Assert.AreEqual(50f * expectedFactor, budget, 0.01f);
            Assert.AreEqual(inletKpa - outletKpa, differentialKpa, 0.001f);
        }

        [Test]
        public void Pump_ComputePumpFlow_StallsAtMaxDifferential()
        {
            float budget = AtmosPortFlow.ComputePumpFlowMoles(100f, 550f, 100f, 450f, 1f, out _, out bool stalled);

            Assert.IsTrue(stalled);
            Assert.AreEqual(0f, budget);
        }

        [Test]
        public void Pump_ComputePumpFlow_NeverStallsOnForwardPressure()
        {
            float budget = AtmosPortFlow.ComputePumpFlowMoles(5000f, 100f, 100f, 450f, 1f, out _, out bool stalled);

            Assert.IsFalse(stalled);
            Assert.AreEqual(100f, budget, 0.001f);
        }

        [Test]
        public void MolesForPressure_InvertsNetworkPressure()
        {
            var moles = new float[1];
            moles[0] = AtmosPipeThermo.GetMolesForPressure(250f, 293f, 5f);

            Assert.AreEqual(250f, AtmosPipeThermo.GetPressure(moles, 293f, 5f, 1), 0.01f);
        }

        [TestCase(1, 6f)]
        [TestCase(5, 30f)]
        [TestCase(10, 60f)]
        public void Scrubber_GetRatedFlowMolesPerSecond_ScalesWithFlowRate(int flowRate, float expected)
        {
            Assert.AreEqual(expected, ScrubberController.GetRatedFlowMolesPerSecond(flowRate), 0.001f);
        }

        [TestCase(0, 6f)]
        [TestCase(11, 60f)]
        public void Scrubber_GetRatedFlowMolesPerSecond_ClampsFlowRate(int flowRate, float expected)
        {
            Assert.AreEqual(expected, ScrubberController.GetRatedFlowMolesPerSecond(flowRate), 0.001f);
        }
    }
}
