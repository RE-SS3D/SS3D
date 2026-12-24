using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Comms;
using SS3D.Systems.Examine;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The supermatter crystal (electricity.md §2, /tg/ <c>supermatter_crystal/engine</c>). The server steps
    /// <see cref="SupermatterModel"/> against its tile's gas every half second of atmos time. Clients get the
    /// status, integrity, a power band and the countdown deadline, enough to light it, hum and examine it;
    /// the factors and the gas mix stay on the server for the monitor. It sits on the furniture layer with
    /// <see cref="TileObjectSo.blocksWalls"/> set and has no drag or pickup, so nothing moves it. After each step
    /// its arcs go out through <see cref="SupermatterArcResolver"/>, and the step's bolts reach observers in one
    /// RPC. Shots that reach it feed it (<see cref="IHitscanAbsorber"/>, /tg/ <c>eat_bullets</c>).
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    public sealed class SupermatterCrystal : NetworkActor, IAtmosTurfDevice, IExamineContentProvider, IHitscanAbsorber,
        IInteractionTarget
    {
        /// <summary>How often the server looks for bodies and items touching the crystal (s).</summary>
        public const float ContactCheckSeconds = 0.1f;

        /// <summary>/tg/: the normal arc reaches 3 tiles from the crystal.</summary>
        public const int NormalArcRange = 3;

        /// <summary>Bolts sent per step at most; a worst-case step draws ~20 (plan decision 37).</summary>
        public const int MaxSegmentsPerRpc = 20;

        /// <summary>Height of the crystal's arc point above its tile (m).</summary>
        private const float ArcHeight = 1f;

        private readonly SyncVar<SupermatterStatus> _status = new();

        /// <summary>Integrity in tenths of a percent.</summary>
        private readonly SyncVar<ushort> _integrityPermille = new(1000);

        private readonly SyncVar<byte> _powerBand = new();

        private readonly SyncVar<bool> _glowing = new();

        /// <summary>Network time the countdown ends; 0 when none runs.</summary>
        private readonly SyncVar<double> _countdownDeadline = new();

        private readonly SupermatterTurfExchange _exchange = new();
        private readonly SupermatterCountdown _countdown = new();
        private readonly SupermatterArcResolver _arcs = new();
        private readonly SupermatterArcWorld _arcWorld = new();
        private readonly SupermatterWarnings _warnings = new();
        private readonly List<SupermatterRadioLine> _radioLines = new();
        private readonly RadiationPulseWorld _radiation = new();
        private readonly SupermatterContact _contact = new();
        private float _nextContactCheck;
        private readonly HashSet<HumanHealthController> _refusedDust = new();

        private SupermatterModel _model;
        private PlacedTileObject _tileObject;
        private bool _registered;

        /// <summary>
        /// Server: the countdown ran out. Raised before the blast, while the crystal still stands; after it the
        /// crystal is gone (/tg/ <c>delaminate</c>).
        /// </summary>
        public event Action<SupermatterCrystal> Delaminated;

        /// <summary>Every peer: the crystal sounded an alarm with a warning (/tg/ <c>delam_progress</c>).</summary>
        public event Action<SupermatterAlarm> AlarmSounded;

        /// <summary>Every peer: a step's arcs were drawn (/tg/ plays <c>emitter2.ogg</c> with each normal arc).</summary>
        public event Action ArcsDrawn;

        public SupermatterStatus Status => _status.Value;

        public float IntegrityPercent => _integrityPermille.Value / 10f;

        /// <summary>Power rounded down to <see cref="SupermatterVisuals.MeVPerBand"/>, as clients see it.</summary>
        public float ApproximatePower => SupermatterVisuals.PowerFromBand(_powerBand.Value);

        public bool IsGlowing => _glowing.Value;

        public double CountdownDeadline => _countdownDeadline.Value;

        /// <summary>Server: seconds left on the countdown, for the monitor; 0 when none runs.</summary>
        public float CountdownRemainingSeconds => _countdown.Running ? _countdown.RemainingSeconds : 0f;

        /// <summary>Server only: the full state, for the monitor and the console.</summary>
        public SupermatterModel Model => _model ??= new SupermatterModel(GetInstanceID());

        public TileCoord Coord
        {
            get
            {
                if (_tileObject == null)
                    TryGetComponent(out _tileObject);

                return _tileObject != null ? TileSubSystem.TileUnder(transform.position) : default;
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SceneRegistry<SupermatterCrystal>.Register(this);
            SceneRegistry<IHitscanAbsorber>.Register(this);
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
            SceneRegistry<IHitscanAbsorber>.Unregister(this);
            base.OnStopServer();
        }

        public void ServerTick(AtmosLedgerSite cells, float deltaTime)
        {
            if (_countdown.Expired)
                return;

            SupermatterModel model = Model;
            TileCoord coord = Coord;
            _exchange.AddTime(deltaTime);
            int steps = 0;
            SupermatterAlarm alarm = SupermatterAlarm.None;
            while (!_countdown.Expired && _exchange.TryTakeStep())
            {
                float damageBefore = model.Damage;
                _exchange.Step(cells, coord, model);
                steps++;
                FireArcs(cells.Simulation, coord, model);
                EmitRadiation(coord, model);
                alarm = (SupermatterAlarm)Mathf.Max((int)alarm, (int)Warn(model, damageBefore));
            }

            if (steps == 0)
                return;

            SendArcs();
            Publish(model);
            Speak();
            if (alarm != SupermatterAlarm.None && NetworkObject != null && NetworkObject.IsSpawned)
                RpcAlarm(alarm);

            if (_countdown.Expired)
                Delaminate(coord, model);
        }

        /// <summary>/tg/ <c>emit_radiation</c>, every step.</summary>
        private void EmitRadiation(TileCoord coord, SupermatterModel model)
        {
            float threshold = SupermatterRadiation.Threshold(model.InternalEnergy, model.Damage);
            if (threshold >= 1f)
                return;

            _radiation.Pulse(coord, SupermatterRadiation.Range, threshold, SupermatterRadiation.ChancePercent(model.Damage),
                RadiationSimulation.PulseDose, model.Random);
        }

        /// <summary>The countdown and the radio after one step; returns the alarm that step sounds.</summary>
        private SupermatterAlarm Warn(SupermatterModel model, float damageBefore)
        {
            bool wasRunning = _countdown.Running;
            if (_countdown.AfterStep(model))
                _countdownDeadline.Value = _countdown.Running ? Now + _countdown.RemainingSeconds : 0d;

            bool started = !wasRunning && _countdown.Running;
            bool aborted = wasRunning && !_countdown.Running && !_countdown.Expired;
            _warnings.AfterCountdown(started, aborted, _countdown, _radioLines);
            return _warnings.AfterStep(model.Clock, damageBefore, model.Damage, model.Status, _radioLines);
        }

        private void Speak()
        {
            if (_radioLines.Count == 0)
                return;

            if (SubSystems.TryGet(out CommsSubSystem comms))
            {
                foreach (SupermatterRadioLine line in _radioLines)
                    comms.SendDeviceRadio(line.ChannelId, SupermatterWarnings.Sender, line.Text);
            }

            _radioLines.Clear();
        }

        /// <summary>
        /// /tg/ explosive <c>delaminate</c>: the blast, sized by how hot the gas ran the crystal, then no crystal is left.
        /// </summary>
        private void Delaminate(TileCoord coord, SupermatterModel model)
        {
            float yield = SupermatterDelamination.BlastYield(model.Gas.HeatPowerGeneration);
            Log.Warning(this, "Supermatter at {Coord} delaminated, blast yield {Yield}", Logs.Generic, coord.Grid, yield);
            Delaminated?.Invoke(this);
            _radiation.IrradiateAround(coord, SupermatterDelamination.RadiationRange, RadiationSimulation.FullDose);

            // The crystal goes before its blast: while it stands it would hold the plating at the centre of its own crater.
            TileMap map = this != null && _tileObject != null ? TileSubSystem.MapOf(_tileObject) : null;
            if (map != null)
                map.ClearTileObject(TileFootprint.Position(map, _tileObject), _tileObject.Layer, _tileObject.Direction);

            if (SubSystems.TryGet(out StructuralDamageSubSystem structural))
                structural.ResolveBlast(coord, yield, SupermatterDelamination.BlastFalloff);
        }

        [ObserversRpc]
        private void RpcAlarm(SupermatterAlarm alarm) => AlarmSounded?.Invoke(alarm);

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new SupermatterTouchInteraction(this) };

        /// <summary>
        /// Server: an item touches the crystal and is consumed for <see cref="SupermatterConsumption.ItemMatter"/>, with
        /// everything inside it. A <see cref="StationBound"/> item moves away instead and feeds nothing.
        /// </summary>
        public void ServerConsume(Item item)
        {
            if (!IsServerInitialized || item == null || _countdown.Expired)
                return;

            if (StationBound.TryRescue(item))
                return;

            Model.AddMatter(SupermatterConsumption.ItemMatter(item.SizeClass));
            PlayConsume();
            Log.Information(this, "Supermatter consumed {Item}", Logs.ServerOnly, item.name);
            HumanDusting.DestroyItem(item);
        }

        /// <summary>Server: a body (or the hand of one) touches the crystal and is turned to ash.</summary>
        public void ServerTouchedBy(GameObject toucher)
        {
            HumanHealthController body = toucher != null ? toucher.GetComponentInParent<HumanHealthController>() : null;
            if (!IsServerInitialized || body == null || _countdown.Expired)
                return;

            if (HumanDusting.TryServerDust(body, out string refusal))
            {
                Model.AddMatter(SupermatterConsumption.BodyMatter);
                PlayConsume();
            }
            else if (_refusedDust.Add(body))
                Log.Warning(this, "Supermatter couldn't dust {Body}: {Refusal}", Logs.ServerOnly, body.name, refusal);
        }

        // /tg/ plays effects/supermatter.ogg on every consume.
        private void PlayConsume()
        {
            if (NetworkObject != null && NetworkObject.IsSpawned && SubSystems.TryGet(out AudioSubSystem audio))
                audio.PlayAudioSource(AudioType.Sfx, SupermatterAudioTrackIds.Consume, transform.position, null, false, 0.5f, 1f, 2f, 15f);
        }

        private void Update()
        {
            if (!IsServerInitialized || _countdown.Expired || Time.time < _nextContactCheck)
                return;

            _nextContactCheck = Time.time + ContactCheckSeconds;
            _contact.Sweep(SupermatterContact.Shell(gameObject), gameObject);
            foreach (HumanHealthController body in _contact.Bodies)
                ServerTouchedBy(body.gameObject);

            foreach (Item item in _contact.Items)
                ServerConsume(item);
        }

        /// <summary>Server: a beam or bullet lands on the crystal (/tg/ <c>eat_bullets</c>).</summary>
        public void ServerAbsorbHitscan(float damage, bool ballistic)
        {
            if (!CanWrite())
                return;

            Model.AbsorbProjectile(damage, ballistic);
        }

        /// <summary>
        /// The step's arcs (/tg/ process_atmos part 3 and <c>handle_high_power</c>): the normal arc reaches 3 tiles and
        /// never hurts; the high-energy arcs reach the model's range and hurt above 7000 MeV.
        /// </summary>
        private void FireArcs(AtmosSimulation turfSimulation, TileCoord coord, SupermatterModel model)
        {
            SupermatterZapAccumulator zaps = model.Zaps;
            if (zaps.NormalZapEnergy <= 0f && zaps.HighZapCount == 0)
                return;

            _arcWorld.Begin(turfSimulation, coord.MapId, NetworkObject);
            var source = new SupermatterArcTarget(SupermatterArcTargetKind.Machine, this, coord.Grid,
                transform.position + Vector3.up * ArcHeight);
            float power = model.InternalEnergy;
            if (zaps.NormalZapEnergy > 0f)
            {
                _arcs.Fire(_arcWorld, source, NormalArcRange, zaps.NormalZapEnergy, SupermatterConstants.NormalZapCutoff,
                    power, false, model.Clock, model.Random);
            }

            bool hurts = power > SupermatterArcResolver.SeverePower;
            for (int i = 0; i < zaps.HighZapCount; i++)
            {
                _arcs.Fire(_arcWorld, source, zaps.HighZapRange, zaps.HighZapEnergy(i), zaps.HighZapCutoff, power, hurts,
                    model.Clock, model.Random);
            }
        }

        private void SendArcs()
        {
            IReadOnlyList<SupermatterArcSegment> segments = _arcs.Segments;
            if (segments.Count == 0)
                return;

            int count = Mathf.Min(segments.Count, MaxSegmentsPerRpc);
            var from = new Vector3[count];
            var to = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                from[i] = segments[i].From;
                to[i] = segments[i].To;
            }

            _arcs.ClearSegments();
            if (NetworkObject != null && NetworkObject.IsSpawned)
                RpcArcs(from, to);
        }

        /// <summary>One step's bolts, drawn for /tg/'s half second. Late joiners don't see past arcs (plan decision 25).</summary>
        [ObserversRpc]
        private void RpcArcs(Vector3[] from, Vector3[] to)
        {
            int count = Mathf.Min(from.Length, to.Length);
            for (int i = 0; i < count; i++)
                EnergyWeaponVfx.Play(RangedVisualStyle.SupermatterArc, null, from[i], to[i], true, Vector3.up);

            ArcsDrawn?.Invoke();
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
