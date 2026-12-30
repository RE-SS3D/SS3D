using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Stamina
{
    /// <summary>
    /// Phase 7a-core stamina: health- and posture-modulated regen, carried-weight encumbrance, sprint drain,
    /// push-past-empty → oxy debt. No permanent bar (Documents/design/stamina.md).
    /// <para>
    /// The sprint drains in the movement step (body network state P4.3): the server's step drains the pool from the run bit
    /// (<see cref="StepSprint"/>), and the owner predicts it with <see cref="PredictedExertion"/>, which each reconcile resets to
    /// the server's.
    /// </para>
    /// </summary>
    public class StaminaController : NetworkActor, IHealthEffectModifier
    {
        /// <summary>Carried weight at which max/regen are halved (placeholder balancing).</summary>
        private const float ReferenceEncumbranceWeight = 40f;

        /// <summary>Oxy debt added per unit of stamina overdraw while pushing past empty.</summary>
        private const float OverdrawOxyDebtScale = 0.02f;

        /// <summary>Seconds between two weighings of what the body carries: that goes through every bag, and was most of this component's cost.</summary>
        private const float WeighInterval = 0.5f;

        [SerializeField] private Entity _entity;

        private readonly SyncVar<float> _currentStamina = new();
        private readonly SyncVar<float> _exertionPenalty = new();

        private IStamina _stamina;
        private HumanHealthController _health;
        private HumanInventory _inventory;
        private Ragdoll _ragdoll;
        private readonly StillnessTracker _stillness = new();
        private float _carriedWeight;
        private float _weighIn;
        private float _pendingOxyDebt;

        /// <summary>Server: seconds since the last sprint or strain; regen waits <see cref="SprintExertion.RegenDelayAfterSprint"/>.</summary>
        private float _secondsSinceSprintDrain = float.MaxValue;

        /// <summary>Owner on a client: its exertion stepped since the server's last reconcile.</summary>
        private PredictedExertion _predicted;

        protected override void OnAwake()
        {
            base.OnAwake();
            _currentStamina.OnChange += SyncCurrentStamina;
        }

        public float CurrentStamina => _currentStamina.Value;

        /// <summary>Server: stamina left in the units <see cref="ServerDepleteStamina"/> takes (CurrentStamina is 0..1).</summary>
        public float ServerCurrentStaminaAbsolute => _stamina?.CurrentAbsolute ?? 0f;

        /// <summary>0 rested .. 1 exhausted. Synced for client movement.</summary>
        public float ExertionPenalty => IsServerOnlyInitialized && _stamina != null ? _stamina.ExertionPenalty : _exertionPenalty.Value;

        /// <summary>
        /// The exertion the movement step reads: the pool on the server, the predicted one on a client owner once the server has
        /// reconciled it, the synced one otherwise.
        /// </summary>
        public float StepExertionPenalty => IsServerInitialized && _stamina != null ? _stamina.ExertionPenalty
            : _predicted.Known ? _predicted.Penalty : _exertionPenalty.Value;

        public bool CanCommenceInteraction => _stamina?.CanCommenceInteraction ?? true;

        public bool CanContinueInteraction => _stamina?.CanContinueInteraction ?? true;

        protected override void OnStart()
        {
            base.OnStart();
            _health = GetComponent<HumanHealthController>();
            if (_health == null)
            {
                _health = GetComponentInParent<HumanHealthController>();
            }

            _inventory = GetComponent<HumanInventory>();
            if (_inventory == null)
            {
                _inventory = GetComponentInParent<HumanInventory>();
            }
            _ragdoll = GetComponent<Ragdoll>();
            if (_ragdoll == null)
            {
                _ragdoll = GetComponentInParent<Ragdoll>();
            }

            AddHandle(UpdateEvent.AddListener(HandleUpdate));
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _stamina = StaminaFactory.Create();
            RefreshModifiers();
            _currentStamina.Value = _stamina.Current;
            _exertionPenalty.Value = _stamina.ExertionPenalty;
            _health?.RegisterModifier(this);
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            if (!IsServerInitialized || _stamina == null)
            {
                return;
            }

            _stillness.Sample(transform.position, updateEvent.DeltaTime);
            _weighIn -= updateEvent.DeltaTime;
            RefreshModifiers();
            _secondsSinceSprintDrain += updateEvent.DeltaTime;
            if (SprintExertion.ShouldRegenerate(_secondsSinceSprintDrain))
            {
                _stamina.RechargeStamina(updateEvent.DeltaTime);
            }

            PublishState();
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            _health?.UnregisterModifier(this);
        }

        public void ServerDepleteStamina(float amountToDeplete)
        {
            if (this.RefuseOnClient()) return;
            if (_stamina == null)
            {
                return;
            }

            _stamina.ConsumeStamina(amountToDeplete);
            ApplyOverdrawOxyDebt();
            PublishState();
        }

        /// <summary>
        /// Server: a moment of straining, as in struggling out of a hold. No breath comes back meanwhile, as in a sprint, and it
        /// goes no further than empty: past that a body goes short of oxygen.
        /// </summary>
        public void ServerStrain(float amount)
        {
            if (this.RefuseOnClient()) return;
            _secondsSinceSprintDrain = 0f;
            ServerDepleteStamina(Mathf.Min(amount, ServerCurrentStaminaAbsolute));
        }

        /// <summary>
        /// One movement step's sprint (<paramref name="drainFraction"/> from <see cref="SprintExertion.DrainFraction"/>): the
        /// server drains the pool, and a client owner steps its prediction, replays included. Other peers don't step.
        /// </summary>
        public void StepSprint(float drainFraction, float deltaTime)
        {
            if (IsServerInitialized)
            {
                if (_stamina == null || drainFraction <= 0f)
                {
                    return;
                }

                _secondsSinceSprintDrain = 0f;
                _stamina.ConsumeStamina(drainFraction * SprintExertion.SprintDrainPerSecond * deltaTime);
                ApplyOverdrawOxyDebt();
                PublishState();
            }
            else if (IsOwner && _predicted.Known)
            {
                _predicted.Step(drainFraction, deltaTime);
            }
        }

        /// <summary>
        /// The exertion a body's movement reconcile carries: on the server the pool, as the owner's replay from this tick needs
        /// it; on a client owner its own prediction, for the state it keeps of its own steps.
        /// </summary>
        public PredictedExertion ExertionForReconcile() => IsServerInitialized
            ? _stamina != null ? PredictedExertion.From(_stamina, _secondsSinceSprintDrain) : default
            : _predicted;

        /// <summary>Client owner: the server's exertion at the reconciled tick; the replay steps on from it.</summary>
        public void ReconcileExertion(PredictedExertion exertion) => _predicted = exertion;

        /// <summary>
        /// Accumulates overdraw as a pending health-effect delta instead of calling
        /// HumanHealthController directly, so it flows through the IHealthEffectModifier
        /// seam the health plan designates for stamina overdraw (health_implementation_plan.md).
        /// </summary>
        private void ApplyOverdrawOxyDebt()
        {
            if (this.RefuseOnClient()) return;
            float overdraw = _stamina.LastOverdraw;
            if (overdraw <= 0f || _health == null)
            {
                return;
            }

            _pendingOxyDebt += overdraw * OverdrawOxyDebtScale;
        }

        /// <inheritdoc/>
        public void ApplyTick(ref SystemicPools pools, OrganState[] organs)
        {
            if (this.RefuseOnClient()) return;
            if (_pendingOxyDebt <= 0f)
            {
                return;
            }

            pools = HealthSimulation.ApplyOxyDebt(pools, _pendingOxyDebt);
            _pendingOxyDebt = 0f;
        }

        private void RefreshModifiers()
        {
            if (_stamina == null)
            {
                return;
            }

            float heart = 1f;
            float lungs = 1f;
            float blood = 1f;
            float shockCap = 1f;
            float nerves = 1f;
            bool downed = false;
            if (_health != null)
            {
                HealthSnapshot snapshot = _health.Snapshot;
                shockCap = ShockSimulation.StaminaCapScale(snapshot.Shock);
                heart = Mathf.Clamp01(snapshot.HeartFunctionPercent / 100f);
                lungs = Mathf.Clamp01(snapshot.LungFunction01);
                blood = Mathf.Clamp01(snapshot.Pools.BloodVolumeRatio);
                downed = snapshot.IsDowned;
                nerves = Addiction.StaminaRecovery(snapshot.Withdrawal);
            }

            float healthRegen = Mathf.Clamp01((heart + lungs) * 0.5f * blood);
            float postureRegen = StaminaPosture.RegenScale(
                downed,
                _ragdoll != null && _ragdoll.IsKnockdownTimed,
                _stillness.IsStill);

            if (_weighIn <= 0f)
            {
                _weighIn = WeighInterval;
                _carriedWeight = _inventory != null ? _inventory.CarriedWeight : 0f;
            }

            float encumbrance = Mathf.Clamp01(_carriedWeight / ReferenceEncumbranceWeight);
            float weightMaxScale = Mathf.Lerp(1f, 0.5f, encumbrance);
            float weightRegenScale = Mathf.Lerp(1f, 0.4f, encumbrance);

            _stamina.ApplyModifiers(weightMaxScale * shockCap, healthRegen * weightRegenScale * postureRegen * nerves);
        }

        private void PublishState()
        {
            if (this.RefuseOnClient()) return;
            _currentStamina.Value = _stamina.Current;
            _exertionPenalty.Value = _stamina.ExertionPenalty;
        }

        private void SyncCurrentStamina(float old, float value, bool asServer)
        {
            if (!IsOwner)
            {
                return;
            }

            StaminaPersonalAudioMapper.Apply(value, SubSystems.Get<PersonalAudioSubSystem>());
        }
    }
}
