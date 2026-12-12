using System;
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Examine;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The supermatter crystal (electricity.md §2, /tg/ <c>supermatter_crystal/engine</c>). The server steps
    /// <see cref="SupermatterModel"/> against its tile's gas every half second of atmos time. Clients get the
    /// status, integrity, a power band and the countdown deadline, enough to light it, hum and examine it;
    /// the factors and the gas mix stay on the server for the monitor. It sits on the furniture layer with
    /// <see cref="TileObjectSo.blocksWalls"/> set and has no drag or pickup, so nothing moves it.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    public sealed class SupermatterCrystal : NetworkActor, IAtmosTurfDevice, IExamineContentProvider
    {
        private readonly SyncVar<SupermatterStatus> _status = new();

        /// <summary>Integrity in tenths of a percent.</summary>
        private readonly SyncVar<ushort> _integrityPermille = new(1000);

        private readonly SyncVar<byte> _powerBand = new();

        private readonly SyncVar<bool> _glowing = new();

        /// <summary>Network time the countdown ends; 0 when none runs.</summary>
        private readonly SyncVar<double> _countdownDeadline = new();

        private readonly SupermatterTurfExchange _exchange = new();
        private readonly SupermatterCountdown _countdown = new();

        private SupermatterModel _model;
        private PlacedTileObject _tileObject;
        private bool _registered;

        /// <summary>Server: the countdown ran out. The delamination itself comes with the failure phase.</summary>
        public event Action<SupermatterCrystal> Delaminated;

        public SupermatterStatus Status => _status.Value;

        public float IntegrityPercent => _integrityPermille.Value / 10f;

        /// <summary>Power rounded down to <see cref="SupermatterVisuals.MeVPerBand"/>, as clients see it.</summary>
        public float ApproximatePower => SupermatterVisuals.PowerFromBand(_powerBand.Value);

        public bool IsGlowing => _glowing.Value;

        public double CountdownDeadline => _countdownDeadline.Value;

        /// <summary>Server only: the full state, for the monitor and the console.</summary>
        public SupermatterModel Model => _model ??= new SupermatterModel(GetInstanceID());

        public TileCoord Coord
        {
            get
            {
                if (_tileObject == null)
                    TryGetComponent(out _tileObject);

                return _tileObject != null ? TileCoord.At(transform.position, _tileObject.MapId) : default;
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SceneRegistry<SupermatterCrystal>.Register(this);
            if (SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.RegisterTurfDevice(this);
                _registered = true;
            }
        }

        public override void OnStopServer()
        {
            // FishNet clears IsServer before OnDestroy: unregister here.
            if (_registered && SubSystems.TryGet(out AtmosSubSystem atmos))
                atmos.UnregisterTurfDevice(this);

            _registered = false;
            SceneRegistry<SupermatterCrystal>.Unregister(this);
            base.OnStopServer();
        }

        public void ServerTick(AtmosSimulation turfSimulation, float deltaTime)
        {
            if (_countdown.Expired)
                return;

            SupermatterModel model = Model;
            TileCoord coord = Coord;
            int steps = _exchange.Advance(turfSimulation, coord, model, deltaTime);
            for (int i = 0; i < steps && !_countdown.Expired; i++)
            {
                if (_countdown.AfterStep(model))
                    _countdownDeadline.Value = _countdown.Running ? Now + _countdown.RemainingSeconds : 0d;
            }

            if (steps == 0)
                return;

            Publish(model);
            if (_countdown.Expired)
            {
                Log.Warning(this, "Supermatter at {Coord} delaminated", Logs.Generic, coord.Grid);
                Delaminated?.Invoke(this);
            }
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection(StatusLine()));
            if (_status.Value >= SupermatterStatus.Notify && _status.Value < SupermatterStatus.Delaminating)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineSupermatterKeys.Hot, ExamineSupermatterKeys.HotFallback)));

            sections.Add(new ExamineSection(
                ExamineText.Get(ExamineSupermatterKeys.Headache, ExamineSupermatterKeys.HeadacheFallback), ExamineBand.Close));
        }

        private string StatusLine()
        {
            switch (_status.Value)
            {
                case SupermatterStatus.Delaminating:
                    return ExamineText.Get(ExamineSupermatterKeys.Delaminating, ExamineSupermatterKeys.DelaminatingFallback);
                case SupermatterStatus.Danger:
                case SupermatterStatus.Emergency:
                    return ExamineText.Get(ExamineSupermatterKeys.Fracturing, ExamineSupermatterKeys.FracturingFallback);
                case SupermatterStatus.Warning:
                    return ExamineText.Get(ExamineSupermatterKeys.Cracked, ExamineSupermatterKeys.CrackedFallback);
                case SupermatterStatus.Inactive:
                    return ExamineText.Get(ExamineSupermatterKeys.Inactive, ExamineSupermatterKeys.InactiveFallback);
                default:
                    return ApproximatePower >= SupermatterConstants.HighPowerThreshold
                        ? ExamineText.Get(ExamineSupermatterKeys.Bright, ExamineSupermatterKeys.BrightFallback)
                        : ExamineText.Get(ExamineSupermatterKeys.Calm, ExamineSupermatterKeys.CalmFallback);
            }
        }

        private void Publish(SupermatterModel model)
        {
            if (!CanWrite())
                return;

            SupermatterStatus status = model.Status;
            if (_status.Value != status)
                _status.Value = status;

            ushort integrity = (ushort)Mathf.RoundToInt(model.IntegrityPercent * 10f);
            if (_integrityPermille.Value != integrity)
                _integrityPermille.Value = integrity;

            byte band = SupermatterVisuals.PowerBand(model.InternalEnergy);
            if (_powerBand.Value != band)
                _powerBand.Value = band;

            bool glowing = model.Gas.HeatPowerGeneration > SupermatterVisuals.GlowHeatPower;
            if (_glowing.Value != glowing)
                _glowing.Value = glowing;
        }

        private double Now
        {
            get
            {
                FishNet.Managing.Timing.TimeManager clock = NetworkObject != null ? NetworkObject.TimeManager : null;
                return clock != null ? clock.TicksToTime(clock.Tick) : 0d;
            }
        }

        // Never write SyncVars on a pure client, but allow EditMode / unspawned.
        private bool CanWrite() => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;
    }
}
