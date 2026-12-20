#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using SS3D.Data.Persistence;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using System;
using SS3D.Systems.Audio;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Inline pump (design §7): moves gas from the network behind it to the one in front, towards a
    /// target outlet pressure or at a set volume. Not area-linked.
    /// </summary>
    public sealed class AtmosPumpController : AtmosInlineDeviceBase, IAmbientLoopState
    {
        protected override bool HasRunningGlow => true;

        private static readonly int PumpActiveId = Animator.StringToHash("pumpActive");

        [SerializeField]
        private PumpRegulation _pumpRegulation = PumpRegulation.OutletPressure;

        [SerializeField]
        private float _ratedMaxFlowMoles = AtmosPortConstants.PumpRatedFlowMolesPerSecond;

        [SerializeField]
        private float _maxDifferentialKpa = AtmosPortConstants.PumpMaxDifferentialKpa;

        private readonly SyncVar<int> _targetOutletPressureKpa = new(AtmosPortConstants.PumpDefaultTargetKpa);

        private readonly SyncVar<int> _targetLitresPerSecond = new(AtmosPortConstants.VolumePumpDefaultLitresPerSecond);

        public override PumpRegulation Regulation => _pumpRegulation;

        public float RatedMaxFlowMolesPerSecond =>
            _ratedMaxFlowMoles > 0f ? _ratedMaxFlowMoles : AtmosPortConstants.PumpRatedFlowMolesPerSecond;

        public float MaxDifferentialKpa =>
            _maxDifferentialKpa > 0f ? _maxDifferentialKpa : AtmosPortConstants.PumpMaxDifferentialKpa;

        public int TargetOutletPressureKpa => _targetOutletPressureKpa.Value;

        public int TargetLitresPerSecond => _targetLitresPerSecond.Value;

        public static bool ShouldPumpToOutlet(float outletPressureKpa, int targetOutletPressureKpa) =>
            targetOutletPressureKpa > 0 && outletPressureKpa < targetOutletPressureKpa;

        /// <summary>
        /// Moles a pressure pump moves this tick: the pump curve, stopping at the target.
        /// </summary>
        public static float ComputePressureMoles(
            float inletPressureKpa,
            GasPipeNetworkRecord outlet,
            int targetOutletPressureKpa,
            float ratedMaxFlowMoles,
            float maxDifferentialKpa,
            float deltaTime,
            out float differentialKpa,
            out bool stalled)
        {
            float outletPressure = outlet.GetPressure(AtmosConstants.DefaultGasCount);
            differentialKpa = 0f;
            stalled = false;

            if (!ShouldPumpToOutlet(outletPressure, targetOutletPressureKpa))
                return 0f;

            float curveMoles = AtmosPortFlow.ComputePumpFlowMoles(
                inletPressureKpa,
                outletPressure,
                ratedMaxFlowMoles,
                maxDifferentialKpa,
                deltaTime,
                out differentialKpa,
                out stalled);

            return Mathf.Min(curveMoles, AtmosPortFlow.ComputeMolesToTarget(
                outletPressure,
                targetOutletPressureKpa,
                outlet.Temperature,
                outlet.Volume));
        }

        /// <summary>
        /// Moles a volume pump moves this tick: its set volume of inlet gas, up to what the pump
        /// curve allows, so it stalls against backpressure like any other pump.
        /// </summary>
        public static float ComputeVolumeMoles(
            GasPipeNetworkRecord inlet,
            float outletPressureKpa,
            int litresPerSecond,
            float ratedMaxFlowMoles,
            float maxDifferentialKpa,
            float deltaTime,
            out float differentialKpa,
            out bool stalled)
        {
            float curveMoles = AtmosPortFlow.ComputePumpFlowMoles(
                inlet.GetPressure(AtmosConstants.DefaultGasCount),
                outletPressureKpa,
                ratedMaxFlowMoles,
                maxDifferentialKpa,
                deltaTime,
                out differentialKpa,
                out stalled);

            return Mathf.Min(curveMoles, AtmosPortFlow.ComputeVolumeMoles(
                inlet.GetTotalMoles(AtmosConstants.DefaultGasCount),
                inlet.Volume,
                litresPerSecond,
                deltaTime));
        }

        [Server]
        public void ServerSetTargetOutletPressureKpa(int targetKpa)
        {
            _targetOutletPressureKpa.Value = Mathf.Clamp(targetKpa, 0, AtmosPortConstants.MaxTargetPressureKpa);
        }

        [Serializable]
        private sealed class PumpSetup : PortSetup
        {
            [SetupField("Target pressure", Min = 0, Max = AtmosPortConstants.MaxTargetPressureKpa, Step = 100, Unit = "kPa")]
            public int targetOutletPressureKpa = AtmosPortConstants.PumpDefaultTargetKpa;

            [SetupField("Flow", Min = 0, Max = AtmosPortConstants.VolumePumpMaxLitresPerSecond, Step = 100, Unit = "L/s")]
            public int targetLitresPerSecond = AtmosPortConstants.VolumePumpDefaultLitresPerSecond;
        }

        protected override PortSetup DefaultSetup() => new PumpSetup();

        /// <summary>A pressure pump shows its target, a volume pump its flow, a digital valve only on and off.</summary>
        public override bool ShowsSetupField(string field) => field switch
        {
            nameof(PumpSetup.targetOutletPressureKpa) => Regulation == PumpRegulation.OutletPressure,
            nameof(PumpSetup.targetLitresPerSecond) => Regulation == PumpRegulation.Volume,
            _ => true,
        };

        protected override PortSetup CurrentSetup() => new PumpSetup
        {
            enabled = IsEnabled,
            targetOutletPressureKpa = _targetOutletPressureKpa.Value,
            targetLitresPerSecond = _targetLitresPerSecond.Value,
        };

        protected override void ApplySetup(PortSetup setup)
        {
            base.ApplySetup(setup);
            if (setup is not PumpSetup pump)
                return;

            ServerSetTargetOutletPressureKpa(pump.targetOutletPressureKpa);
            ServerSetTargetLitresPerSecond(pump.targetLitresPerSecond);
        }

        [Server]
        public void ServerSetTargetLitresPerSecond(int litresPerSecond)
        {
            _targetLitresPerSecond.Value = Mathf.Clamp(litresPerSecond, 0, AtmosPortConstants.VolumePumpMaxLitresPerSecond);
        }

        protected override bool ShouldAnimateWhileIdle() => false;

        protected override bool RunInlineTick(
            GasPipeNetworkRegistry registry,
            GasPipeNetworkRecord inlet,
            GasPipeNetworkRecord outlet,
            float deltaTime)
        {
            float inletPressure = inlet.GetPressure(AtmosConstants.DefaultGasCount);
            float outletPressure = outlet.GetPressure(AtmosConstants.DefaultGasCount);
            float differentialKpa;
            bool stalled;

            float moles = _pumpRegulation == PumpRegulation.Volume
                ? ComputeVolumeMoles(
                    inlet,
                    outletPressure,
                    _targetLitresPerSecond.Value,
                    RatedMaxFlowMolesPerSecond,
                    MaxDifferentialKpa,
                    deltaTime,
                    out differentialKpa,
                    out stalled)
                : ComputePressureMoles(
                    inletPressure,
                    outlet,
                    _targetOutletPressureKpa.Value,
                    RatedMaxFlowMolesPerSecond,
                    MaxDifferentialKpa,
                    deltaTime,
                    out differentialKpa,
                    out stalled);

            LastDifferentialKpa = differentialKpa;
            LastStalled = stalled;
            return RecordFlow(registry.MoveGas(inlet, outlet, moles), inletPressure, outletPressure, deltaTime);
        }

        protected override void ApplyDeviceSpecificAnimatorState(bool flowing)
        {
            if (_animator == null)
                return;

            _animator.SetBool(PumpActiveId, flowing);
        }
    }
}
