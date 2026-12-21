using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Electricity;
using SS3D.Systems.Health;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Gravity
{
    /// <summary>
    /// The gravity generator (/tg/ <c>/obj/machinery/gravity_generator/main</c>, design gravity.md): a 3 × 3 machine that
    /// gives the whole station gravity while it is on. The server runs its machine step every
    /// <see cref="GravityGeneratorRules.ProcessSeconds"/>: powered with the breaker up it charges, otherwise it runs down,
    /// and gravity changes only at full or empty, through <see cref="GravitySubSystem"/>. While on it draws 3 kW from its
    /// room's environment channel and its heavy field crushes bodies that stand next to it. Unbreakable for now: /tg/'s
    /// breaking and four-step repair wait on art (gravity.md §6).
    /// </summary>
    [RequireComponent(typeof(BasicPowerConsumer))]
    public sealed class GravityGenerator : NetworkActor
    {
        [SerializeField]
        [Tooltip("The middle of the 3 × 3 machine: the core glows here and the heavy field is centred on it.")]
        private Transform _core;

        private readonly SyncVar<bool> _on = new(true);
        private readonly SyncVar<bool> _breaker = new(true);
        private readonly SyncVar<GravityChargeState> _charging = new(GravityChargeState.Idle);
        private readonly SyncVar<int> _charge = new(GravityGeneratorRules.FullCharge);

        private readonly List<HumanHealthController> _bodies = new();
        private BasicPowerConsumer _power;
        private bool _wasPowered = true;
        private bool _ticking;

        private static SimulationChannel Channel =>
            SimulationClock.GetOrCreate("gravity-generator", GravityGeneratorRules.ProcessSeconds, true);

        /// <summary>Every peer: any of its synced state changed.</summary>
        public event Action StateChanged;

        /// <summary>Every client: the charging pulse sounded (/tg/ <c>empulse.ogg</c>).</summary>
        public event Action Pulsed;

        /// <summary>/tg/ <c>on</c>: it gives the station gravity.</summary>
        public bool ProducesGravity => _on.Value;

        /// <summary>/tg/ <c>breaker</c>: the panel's power switch.</summary>
        public bool Breaker => _breaker.Value;

        public GravityChargeState Charging => _charging.Value;

        /// <summary>/tg/ <c>charge_count</c>, 0 to 100.</summary>
        public int Charge => _charge.Value;

        /// <summary>/tg/ <c>is_operational</c>. Always true until breaking is built (gravity.md §6).</summary>
        public bool Operational => true;

        /// <summary>World centre of the machine and its heavy field.</summary>
        public Vector3 FieldCentre => _core != null ? _core.position : transform.position;

        public GravityGeneratorState State => new()
        {
            On = _on.Value, Breaker = _breaker.Value, Charging = _charging.Value, Charge = _charge.Value,
        };

        protected override void OnAwake()
        {
            base.OnAwake();
            _on.OnChange += (_, _, _) => StateChanged?.Invoke();
            _breaker.OnChange += (_, _, _) => StateChanged?.Invoke();
            _charging.OnChange += (_, _, _) => StateChanged?.Invoke();
            _charge.OnChange += (_, _, _) => StateChanged?.Invoke();
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            SceneRegistry<GravityGenerator>.Register(this);
        }

        public override void OnStopNetwork()
        {
            SceneRegistry<GravityGenerator>.Unregister(this);
            base.OnStopNetwork();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _power = GetComponent<BasicPowerConsumer>();
            _power.SetPowerNeeded(_on.Value ? GravityGeneratorRules.ActiveDrawKw : 0f);
            Channel.Subscribe(ServerTick);
            _ticking = true;
            if (SubSystems.TryGet(out GravitySubSystem gravity))
                gravity.ServerRefresh(false);
        }

        public override void OnStopServer()
        {
            if (_ticking)
                Channel.Unsubscribe(ServerTick);

            _ticking = false;
            if (SubSystems.TryGet(out GravitySubSystem gravity))
                gravity.ServerRefresh(false, this);

            base.OnStopServer();
        }

        /// <summary>Server: the panel's power switch (/tg/ <c>gentoggle</c>).</summary>
        public void ServerSetBreaker(bool breaker)
        {
            if (!IsServerInitialized || breaker == _breaker.Value)
                return;

            GravityGeneratorState state = State;
            GravityGeneratorRules.SetBreaker(ref state, breaker, Powered);
            Write(state);
        }

        /// <summary>
        /// Server, the <c>gravity</c> command: on or off at once (<see cref="GravityGeneratorRules.Forced"/>), and the station's
        /// gravity follows with the shake and alert.
        /// </summary>
        public void ServerForce(bool on)
        {
            if (!IsServerInitialized)
                return;

            _wasPowered = Powered;
            GravityGeneratorState state = GravityGeneratorRules.Forced(on, _wasPowered);
            Write(state);
            _power.SetPowerNeeded(state.On ? GravityGeneratorRules.ActiveDrawKw : 0f);
            if (SubSystems.TryGet(out GravitySubSystem gravity))
                gravity.ServerRefresh(true);
        }

        /// <summary>Server: whether its room's APC feeds it on the environment channel.</summary>
        public bool Powered => _power != null && _power.PowerStatus == PowerStatus.Powered;

        private void ServerTick()
        {
            GravityGeneratorState state = State;
            bool powered = Powered;
            if (powered != _wasPowered)
            {
                // /tg/ power_change(): only a change of power sets the direction, so a full, idle generator stays idle.
                _wasPowered = powered;
                GravityGeneratorRules.SetPower(ref state, powered);
            }

            GravityStep step = GravityGeneratorRules.Step(ref state);
            Write(state);
            _power.SetPowerNeeded(state.On ? GravityGeneratorRules.ActiveDrawKw : 0f);

            if (step == GravityStep.Moved && GravityGeneratorRules.PulseDue(state.Charge, Random.value))
                RpcPulse();

            if ((step == GravityStep.Enabled || step == GravityStep.Disabled) && SubSystems.TryGet(out GravitySubSystem gravity))
                gravity.ServerRefresh(true);

            if (state.On)
                CrushBodies();
        }

        private void Write(in GravityGeneratorState state)
        {
            _on.Value = state.On;
            _breaker.Value = state.Breaker;
            _charging.Value = state.Charging;
            _charge.Value = state.Charge;
        }

        /// <summary>
        /// /tg/ <c>handle_high_gravity()</c> inside the generator's own field (gravity 6 within 2 tiles): brute to a random
        /// part of each body there, for the seconds since the last step.
        /// </summary>
        private void CrushBodies()
        {
            float brute = GravityGeneratorRules.BrutePerSecond(GravityGeneratorRules.FieldGravity) * GravityGeneratorRules.ProcessSeconds;
            if (brute <= 0f)
                return;

            Vector3 centre = FieldCentre;
            SceneRegistry<HumanHealthController>.CopyTo(_bodies);
            foreach (HumanHealthController body in _bodies)
            {
                if (body != null && GravityGeneratorRules.InField(centre, body.transform.position))
                    body.ApplyDamage((BodyZone)Random.Range(0, (int)BodyZone.Groin + 1), brute, 0f);
            }

            _bodies.Clear();
        }

        [ObserversRpc]
        private void RpcPulse() => Pulsed?.Invoke();
    }
}
