using SS3D.Data.Persistence;
using FishNet.Object.Synchronizing;
using System;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Pumps its line's gas into the room (/tg/ <c>vent_pump.dm</c>). It can check the room's pressure, its line's, both or
    /// neither: on the room it fills up to a target, as rooms want; on its line it empties that down to a minimum whatever the
    /// room holds, as an engine's chamber wants.
    /// Overclocked, it has no pressure limit but wears its fan out; a broken fan stops it until a screwdriver repairs it.
    /// </summary>
    public sealed class VentController : AtmosPortControllerBase, IAmbientLoopState, IExamineContentProvider
    {
        private static readonly int VentActiveId = Animator.StringToHash("ventActive");

        private const int DefaultTargetPressureKpa = 101;

        private const int FanBrokenPercent = 100;

        /// <summary>How much faster the fan turns while overclocked, as its light laps faster.</summary>
        private const float OverclockedFanSpeed = 2f;

        private readonly SyncVar<int> _targetPressureKpa = new(DefaultTargetPressureKpa);

        private readonly SyncVar<bool> _overclocked = new();

        /// <summary>0 is a new fan, <see cref="FanBrokenPercent"/> a broken one.</summary>
        private readonly SyncVar<int> _fanWearPercent = new();

        [SerializeField]
        private AtmosPortLights _lights;

        // Wear below a whole percent, which isn't synced.
        private float _wearRemainder;

        private bool _checksRoom = true;
        private bool _checksLine;
        private int _lineMinimumKpa;

        public int TargetPressureKpa => _targetPressureKpa.Value;

        /// <summary>/tg/'s external check: stops at <see cref="TargetPressureKpa"/> in the room.</summary>
        public bool ChecksRoom => _checksRoom;

        /// <summary>/tg/'s internal check: leaves <see cref="LineMinimumKpa"/> in its line.</summary>
        public bool ChecksLine => _checksLine;

        public int LineMinimumKpa => _lineMinimumKpa;

        /// <summary>/tg/'s <c>fan_overclocked</c>: pushes against any pressure, and wears its fan while it runs.</summary>
        public bool IsOverclocked => _overclocked.Value;

        public int FanWearPercent => _fanWearPercent.Value;

        public override bool IsBroken => _fanWearPercent.Value >= FanBrokenPercent;

        /// <summary>What its lights show. A vent without power shows nothing, broken or not, as in /tg/.</summary>
        public static PortLightState LightOf(bool on, bool powered, bool broken, bool overclocked)
        {
            if (!powered)
                return PortLightState.Off;

            if (broken)
                return PortLightState.Broken;

            if (!on)
                return PortLightState.Off;

            return overclocked ? PortLightState.Overclocked : PortLightState.On;
        }

        /// <summary>Seconds a screwdriver takes to put a fan right: a share of the whole repair, by its wear.</summary>
        public static float RepairSeconds(int wearPercent) =>
            AtmosPortConstants.VentFanRepairSeconds * Mathf.Clamp(wearPercent, 0, FanBrokenPercent) / FanBrokenPercent;

        public static bool ShouldVentToTurf(float turfPressureKpa, int targetPressureKpa) =>
            targetPressureKpa > 0 && turfPressureKpa < targetPressureKpa;

        /// <summary>
        /// Moles to push out this tick, up to the rated flow. It pumps, so a line under the room's pressure still empties.
        /// </summary>
        /// <param name="roomTargetKpa">Null when it doesn't check the room.</param>
        /// <param name="lineMinimumKpa">Null when it doesn't check its line.</param>
        /// <param name="overclocked">Pushes into a room past <see cref="AtmosPortConstants.VentMaxPressureKpa"/>.</param>
        public static float ComputeVentMoles(
            float roomKpa,
            int? roomTargetKpa,
            float lineKpa,
            int? lineMinimumKpa,
            float lineKelvin,
            float lineVolume,
            float deltaTime,
            bool overclocked = false)
        {
            if ((roomKpa >= AtmosPortConstants.VentMaxPressureKpa && !overclocked) || deltaTime <= 0f || lineKelvin <= 0f)
                return 0f;

            float moles = AtmosPortConstants.VentRatedFlowMolesPerSecond * deltaTime;
            if (roomTargetKpa is int target)
            {
                moles = ShouldVentToTurf(roomKpa, target)
                    ? Mathf.Min(moles, AtmosPipeThermo.GetMolesForPressure(target - roomKpa, lineKelvin, AtmosConstants.CellVolume))
                    : 0f;
            }

            if (lineMinimumKpa is int minimum)
            {
                moles = lineKpa > minimum
                    ? Mathf.Min(moles, AtmosPipeThermo.GetMolesForPressure(lineKpa - minimum, lineKelvin, lineVolume))
                    : 0f;
            }

            return moles;
        }

        /// <summary>
        /// A pressure setting after <paramref name="delta"/> steps of <see cref="AtmosPortConstants.VentStepKpa"/>, landing on
        /// round numbers: one step up from 101 is 110, and one down is 100.
        /// </summary>
        public static int StepPressureKpa(int currentKpa, float delta)
        {
            int steps = Mathf.RoundToInt(delta);
            if (steps == 0)
                return ClampPressureKpa(currentKpa);

            float from = currentKpa / (float)AtmosPortConstants.VentStepKpa;
            return ClampPressureKpa(((steps > 0 ? Mathf.FloorToInt(from) : Mathf.CeilToInt(from)) + steps) * AtmosPortConstants.VentStepKpa);
        }

        public void ServerSetTargetPressureKpa(int targetKpa)
        {
            if (this.RefuseOnClient()) return;
            _targetPressureKpa.Value = ClampPressureKpa(targetKpa);
        }

        public void ServerSetLineMinimumKpa(int minimumKpa)
        {
            if (this.RefuseOnClient()) return;
            _lineMinimumKpa = ClampPressureKpa(minimumKpa);
        }

        /// <summary>Everything an air alarm's mode sets but the switch.</summary>
        public void ServerApplyOrder(VentOrder order)
        {
            if (this.RefuseOnClient()) return;
            ServerSetTargetPressureKpa(order.TargetKpa);
            ServerSetChecks(room: true, line: false);
        }

        public void ServerSetChecks(bool room, bool line)
        {
            if (this.RefuseOnClient()) return;
            _checksRoom = room;
            _checksLine = line;
        }

        /// <summary>Server: overclocks the fan or slows it down again. A broken fan can't be overclocked.</summary>
        public void ServerSetOverclocked(bool overclocked)
        {
            if (this.RefuseOnClient()) return;
            _overclocked.Value = overclocked && !IsBroken;
        }

        /// <summary>Server: the fan is as good as new. It stays at its normal speed until someone overclocks it again.</summary>
        public void ServerRepairFan()
        {
            if (this.RefuseOnClient()) return;
            ServerSetFanWear(0);
        }

        /// <summary>Server: wears the fan to <paramref name="percent"/>; at 100 it breaks and the vent stops.</summary>
        public void ServerSetFanWear(int percent)
        {
            if (this.RefuseOnClient()) return;
            _wearRemainder = 0f;
            _fanWearPercent.Value = Mathf.Clamp(percent, 0, FanBrokenPercent);
            if (IsBroken)
                _overclocked.Value = false;

            RefreshAnimatorAuthorityState();
        }

        private void WearFan(float deltaTime)
        {
            _wearRemainder += AtmosPortConstants.VentOverclockWearPerSecond * deltaTime;
            int whole = Mathf.FloorToInt(_wearRemainder);
            if (whole <= 0)
                return;

            float left = _wearRemainder - whole;
            ServerSetFanWear(_fanWearPercent.Value + whole);
            _wearRemainder = left;
            if (IsBroken)
                PlayBreak();
        }

        private void PlayBreak()
        {
            if (!SubSystems.TryGet(out AudioSubSystem audio))
                return;

            string[] clips = StructuralAudioTrackIds.MetalBreak;
            audio.PlayAudioSource(Audio.AudioType.Sfx, clips[UnityEngine.Random.Range(0, clips.Length)], transform.position, null,
                false, 1f, SoundPitch.Vary(), 2f, 20f);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _fanWearPercent.Value > 0
                ? new IInteraction[] { new VentFanRepairInteraction(this) }
                : base.CreateTargetInteractions(interactionEvent);

        /// <summary>Examine: overclocked, and the fan's wear once it shows (/tg/ <c>vent_pump/examine</c>).</summary>
        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (IsBroken)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineDeviceKeys.VentFanBroken, ExamineDeviceKeys.VentFanBrokenFallback)));
            else if (_fanWearPercent.Value > 0)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineDeviceKeys.VentFanWorn, ExamineDeviceKeys.VentFanWornFallback, _fanWearPercent.Value)));

            if (_overclocked.Value)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineDeviceKeys.VentOverclocked, ExamineDeviceKeys.VentOverclockedFallback)));
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _overclocked.OnChange += HandleOverclockedChanged;
            _fanWearPercent.OnChange += HandleFanWearChanged;
        }

        private void HandleOverclockedChanged(bool _, bool __, bool asServer)
        {
            if (!asServer)
                ApplyClientVisualState();
        }

        private void HandleFanWearChanged(int previous, int next, bool asServer)
        {
            if (!asServer && previous >= FanBrokenPercent != next >= FanBrokenPercent)
                ApplyClientVisualState();
        }

        protected override void ApplyRunningVisual(bool running)
        {
            if (_lights != null)
                _lights.Show(LightOf(IsEnabled, IsPowered(), IsBroken, _overclocked.Value));

            if (_animator != null)
                _animator.speed = _overclocked.Value ? OverclockedFanSpeed : 1f;
        }

        [Serializable]
        private sealed class VentSetup : PortSetup
        {
            [SetupField("Room target", Min = 0, Max = AtmosPortConstants.VentMaxPressureKpa, Step = 5, Unit = "kPa")]
            public int targetPressureKpa = DefaultTargetPressureKpa;

            [SetupField("Checks the room")]
            public bool checksRoom = true;

            [SetupField("Checks its pipe")]
            public bool checksLine;

            [SetupField("Pipe minimum", Min = 0, Max = AtmosPortConstants.VentMaxPressureKpa, Step = 5, Unit = "kPa")]
            public int lineMinimumKpa;

            [SetupField("Overclocked")]
            public bool overclocked;

            [SetupField("Fan wear, 100 is broken", Min = 0, Max = FanBrokenPercent, Step = 5, Unit = "%")]
            public int fanWearPercent;
        }

        protected override PortSetup DefaultSetup() => new VentSetup();

        protected override PortSetup CurrentSetup() => new VentSetup
        {
            enabled = IsEnabled,
            targetPressureKpa = _targetPressureKpa.Value,
            checksRoom = _checksRoom,
            checksLine = _checksLine,
            lineMinimumKpa = _lineMinimumKpa,
            overclocked = _overclocked.Value,
            fanWearPercent = _fanWearPercent.Value,
        };

        protected override void ApplySetup(PortSetup setup)
        {
            base.ApplySetup(setup);
            if (setup is not VentSetup vent)
                return;

            ServerSetTargetPressureKpa(vent.targetPressureKpa);
            ServerSetLineMinimumKpa(vent.lineMinimumKpa);
            ServerSetChecks(vent.checksRoom, vent.checksLine);
            ServerSetFanWear(vent.fanWearPercent);
            ServerSetOverclocked(vent.overclocked);
        }

        public override TileLayer[] PipeLayers => AtmosDevicePipeResolver.VentLayers;

        protected override bool RunPortTick(
            AtmosPipeSimulation pipeSimulation,
            AtmosSimulation turfSimulation,
            float deltaTime)
        {
            if (!TryGetConnectedNetwork(out GasPipeNetworkId networkId)
                || !pipeSimulation.Registry.TryGetNetwork(networkId, out GasPipeNetworkRecord network))
            {
                return false;
            }

            if (_overclocked.Value)
                WearFan(deltaTime);

            if (IsBroken)
                return false;

            float budgetMoles = ComputeVentMoles(
                turfSimulation.GetCellPressure(OriginTile),
                _checksRoom ? _targetPressureKpa.Value : null,
                network.GetPressure(AtmosConstants.DefaultGasCount),
                _checksLine ? _lineMinimumKpa : null,
                network.Temperature,
                network.Volume,
                deltaTime,
                _overclocked.Value);

            return ReleaseToTurf(pipeSimulation, networkId, network, budgetMoles);
        }

        protected override void ApplyDeviceSpecificAnimatorState(bool flowing)
        {
            if (_animator == null)
                return;

            _animator.SetBool(VentActiveId, flowing);
        }

        public static int ClampPressureKpa(int kpa) => Mathf.Clamp(kpa, 0, AtmosPortConstants.VentMaxPressureKpa);
    }
}
