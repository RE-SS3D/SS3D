using System;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Health;

namespace SS3D.Systems.Hunger
{
    /// <summary>
    /// A body's hunger (hunger.md). The server keeps the number (<see cref="HungerState"/>) and steps it on the health tick,
    /// which already stops for the dead and for a body in stasis. Every peer learns the stage and whether it is full: the walk and its clips slow by
    /// <see cref="SpeedFactor"/>, and the owner's HUD shows the alert. On <c>Human.prefab</c> (<c>HungerPrefabSetup</c>).
    /// </summary>
    // No RequireComponent on the health controller, for the reason BodyRadiation gives. Nothing here may use
    // SS3D.Systems.Entities: Entities reads this, and a using back would add a folder cycle.
    public sealed class HungerController : NetworkActor, IHealthEffectModifier
    {
        private readonly SyncVar<HungerStage> _stage = new();
        private readonly SyncVar<bool> _isFull = new();

        private HumanHealthController _health;
        private HungerState _state;

        /// <summary>This peer learned of a new stage, or that the body became full or can eat again.</summary>
        public event Action Changed;

        public HungerStage Stage => _stage.Value;

        /// <summary>Ate to <see cref="HungerState.Full"/>, and can't eat until back at <see cref="HungerState.Neutral"/>.</summary>
        public bool IsFull => _isFull.Value;

        /// <summary>World speed scale: hunger slows a body on its feet, not one that crawls (hunger.md §2).</summary>
        public float SpeedFactor => _health != null && _health.Snapshot.IsDowned ? 1f : HungerState.SpeedFactor(_stage.Value);

        /// <summary>Server: the hunger itself, <see cref="HungerState.Full"/> to <see cref="HungerState.Max"/>.</summary>
        public int ServerValue => _state.Value;

        protected override void OnAwake()
        {
            base.OnAwake();
            _health = GetComponent<HumanHealthController>();
            _stage.OnChange += HandleStageChanged;
            _isFull.OnChange += HandleFullChanged;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _health?.RegisterModifier(this);
        }

        public override void OnStopServer()
        {
            _health?.UnregisterModifier(this);
            base.OnStopServer();
        }

        /// <inheritdoc/>
        public void ApplyTick(ref SystemicPools pools, OrganState[] organs)
        {
            HungerStage before = _state.Stage;
            _state.Tick(HealthConstants.TickIntervalSeconds);
            Publish();
            HungerStage now = _state.Stage;
            if (now == before)
            {
                return;
            }

            Tell(now switch
            {
                HungerStage.Slightly => ActionMessageKeys.HungerSlight,
                HungerStage.Moderately => ActionMessageKeys.HungerModerate,
                _ => ActionMessageKeys.HungerVery,
            });
        }

        /// <summary>Server: eats a bite worth <paramref name="nutrition"/>. False, changing nothing, when too full.</summary>
        public bool ServerTryEat(int nutrition)
        {
            if (this.RefuseOnClient()) return false;
            HungerStage before = _state.Stage;
            if (!_state.TryEat(nutrition))
            {
                return false;
            }

            Publish();
            MouthAudio.PlayEat(this);
            if (_state.IsFull)
            {
                MouthAudio.PlayBurp(this);
                Tell(ActionMessageKeys.HungerFull);
            }
            else if (before != HungerStage.NotHungry && _state.Stage == HungerStage.NotHungry)
            {
                Tell(ActionMessageKeys.HungerGone);
            }

            return true;
        }

        /// <summary>Server: sets the hunger, without a line (admin tools and tests).</summary>
        public void ServerSet(int value)
        {
            if (this.RefuseOnClient()) return;
            _state = HungerState.At(value);
            Publish();
        }

        private void Publish()
        {
            if (_stage.Value == _state.Stage && _isFull.Value == _state.IsFull)
            {
                return;
            }

            _stage.Value = _state.Stage;
            _isFull.Value = _state.IsFull;

            // FishNet may not call OnChange on the server's own write (HumanHealthController.PublishSnapshot).
            Changed?.Invoke();
        }

        private void HandleStageChanged(HungerStage previous, HungerStage next, bool asServer) => RaiseOnClient();

        private void HandleFullChanged(bool previous, bool next, bool asServer) => RaiseOnClient();

        private void RaiseOnClient()
        {
            if (!IsServerInitialized)
            {
                Changed?.Invoke();
            }
        }

        private void Tell(string key)
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, null, NetworkObject, null, ActionVisibility.TargetOnly);
            }
        }
    }
}
