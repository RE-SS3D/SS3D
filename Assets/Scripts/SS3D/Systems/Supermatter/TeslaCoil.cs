using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// A tesla coil (electricity.md §2, /tg/ <c>tesla/coil.dm</c>): bolted and cabled into a grid, it keeps a
    /// quarter of every arc that lands on it and pays it out to the grid as steady power through
    /// <see cref="TeslaCoilAccumulator"/>, advanced on the server's electricity tick. /tg/ watts carry over as they
    /// are (plan decision 34), so a 1500 MeV engine with four coils puts out roughly a megawatt. Loose, it's just
    /// a machine to an arc. Coil discharge (a pulsed wire) is cut (plan decision 4).
    /// </summary>
    public sealed class TeslaCoil : BasicElectricDevice, IPowerProducer, IExamineContentProvider
    {
        /// <summary>Output is published to clients when it moves by more than this share.</summary>
        private const float PublishTolerance = 0.02f;

        private readonly TeslaCoilAccumulator _accumulator = new();

        /// <summary>What it's putting out (kW), for examine.</summary>
        private readonly SyncVar<float> _outputKw = new();

        private float _productionKw;
        private bool _subscribed;

        /// <summary>Server: what goes to the grid this tick (kW).</summary>
        public float PowerProduction => _productionKw;

        public float OutputKw => _outputKw.Value;

        public bool Anchored => !FloorAnchor.IsLoose(this);

        public TeslaCoilAccumulator Accumulator => _accumulator;

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<TeslaCoil>.Register(this);
        }

        protected override void OnDisabled()
        {
            SceneRegistry<TeslaCoil>.Unregister(this);
            base.OnDisabled();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
            {
                electricity.OnTick += HandleElectricityTick;
                _subscribed = true;
            }
        }

        public override void OnStopServer()
        {
            if (_subscribed && SubSystems.TryGet(out ElectricitySubSystem electricity))
                electricity.OnTick -= HandleElectricityTick;

            _subscribed = false;
            base.OnStopServer();
        }

        /// <summary>
        /// Server: an arc lands here (/tg/ <c>tesla_coil/zap_act</c>). Returns the joules that jump on. Loose or off
        /// a grid it keeps nothing.
        /// </summary>
        public float ServerTakeArc(float joules)
        {
            bool onGrid = Anchored && SubSystems.TryGet(out ElectricitySubSystem electricity)
                && electricity.IsServerInitialized && electricity.IsOnGrid(this);
            return _accumulator.Capture(joules, onGrid);
        }

        private void HandleElectricityTick()
        {
            if (!IsServerInitialized || !SubSystems.TryGet(out ElectricitySubSystem electricity))
                return;

            float seconds = electricity.TickSeconds;
            _productionKw = TeslaCoilAccumulator.ToKilowatts(_accumulator.Release(seconds), seconds);

            float published = _outputKw.Value;
            if (Mathf.Abs(_productionKw - published) > Mathf.Max(0.1f, published * PublishTolerance))
                _outputKw.Value = _productionKw;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (!Anchored)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineSupermatterKeys.CoilLoose, ExamineSupermatterKeys.CoilLooseFallback)));
                return;
            }

            // The store and its output go together: output = 0.04 × stored + 2 kW while it has any.
            float outputKw = _outputKw.Value;
            float storedMj = outputKw > 2f
                ? (outputKw * 1000f - TeslaCoilAccumulator.ConstantCoefficient) / TeslaCoilAccumulator.ProportionalCoefficient / 1e6f
                : 0f;
            sections.Add(new ExamineSection(ExamineText.Get(
                ExamineSupermatterKeys.CoilReadout,
                ExamineSupermatterKeys.CoilReadoutFallback,
                Mathf.RoundToInt(TeslaCoilAccumulator.CaptureShare * 100f),
                storedMj.ToString("0.0") + " MJ",
                outputKw.ToString("0.0") + " kW"), ExamineBand.Close));
        }
    }
}
