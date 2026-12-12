using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using UnityEngine.InputSystem;
using NetworkConnection = FishNet.Connection.NetworkConnection;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Drives combat stance presentation and attack telegraphs (#1246).
    /// <c>F</c> toggles Help/Harm intent (combat mode follows Harm via <see cref="InteractionController"/>).
    /// Combat subtype (Melee vs Ranged) comes from inventory via <see cref="HumanoidBodyStateBridge"/>.
    /// Melee swing / ranged fire / reload telegraphs are requested via <see cref="RequestAttack"/>.
    /// </summary>
    [RequireComponent(typeof(HumanoidBodyStateMachine))]
    public class HumanoidCombatController : NetworkActor
    {
        [SerializeField] private HumanoidBodyStateMachine _bodyStateMachine;
        [SerializeField] private AnimationOrchestrator _orchestrator;
        [SerializeField] private HumanoidBodyStateBridge _bodyStateBridge;
        [SerializeField] private InteractionController _interactionController;

        private InputAction _toggleIntentAction;
        private bool _intentSubscribed;

        /// <summary>
        /// The F presses. With a gun to put the other hand on (or a second one to aim), a first press waits <see cref="DoubleTapDetector.WindowSeconds"/>
        /// for a second: two presses then do that and leave the intent alone, instead of toggling it twice.
        /// </summary>
        private DoubleTapDetector _toggleIntentTap;

        /// <summary>The intent when the held F was pressed: the toggle it stands for is away from this one.</summary>
        private IntentType _intentAtHeldPress;

        protected override void OnAwake()
        {
            base.OnAwake();
            if (_bodyStateMachine == null)
            {
                _bodyStateMachine = GetComponent<HumanoidBodyStateMachine>();
            }

            if (_orchestrator == null)
            {
                _orchestrator = GetComponent<AnimationOrchestrator>();
            }

            if (_bodyStateBridge == null)
            {
                _bodyStateBridge = GetComponent<HumanoidBodyStateBridge>();
            }

            if (_interactionController == null)
            {
                _interactionController = GetComponent<InteractionController>();
            }
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            if (IsOwner)
            {
                SubscribeToggleIntent();
            }
            else
            {
                UnsubscribeToggleIntent();
            }
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            if (IsOwner)
            {
                SubscribeToggleIntent();
            }
        }

        protected override void OnDisabled()
        {
            UnsubscribeToggleIntent();
            base.OnDisabled();
        }

        private void SubscribeToggleIntent()
        {
            if (_intentSubscribed)
            {
                return;
            }

            if (!SubSystems.TryGet(out InputSubSystem input) || input == null)
            {
                return;
            }

            _toggleIntentAction = input.ToggleIntent;
            _toggleIntentAction.performed += HandleToggleIntent;
            _intentSubscribed = true;
        }

        private void UnsubscribeToggleIntent()
        {
            if (!_intentSubscribed || _toggleIntentAction == null)
            {
                _intentSubscribed = false;
                _toggleIntentAction = null;
                return;
            }

            _toggleIntentAction.performed -= HandleToggleIntent;
            _toggleIntentAction = null;
            _intentSubscribed = false;
            _toggleIntentTap.Clear();
        }

        private void HandleToggleIntent(InputAction.CallbackContext context)
        {
            if (!IsOwner || InputInterface.IsCapturingText)
            {
                return;
            }

            float now = Time.unscaledTime;
            ToggleIntentIfHeldPressExpired(now);

            // F twice quickly puts the other hand on the gun (or aims the second one), or takes it off: the intent does not change at
            // all. With nothing for the other hand to do, a press toggles the intent at once, as it always did; with something, the
            // first press waits for the second (and toggles the intent when none comes).
            bool canDouble = TryGetComponent(out Hands hands) && OtherHandRules.Next(hands) != OtherHandAction.None;
            switch (_toggleIntentTap.Press(now, canDouble))
            {
                case TapKind.Single:
                    _interactionController?.RequestToggleIntent();
                    break;
                case TapKind.Held:
                    _intentAtHeldPress = _interactionController != null ? _interactionController.CurrentIntent : IntentType.Help;
                    break;
                case TapKind.Double:
                    if (hands != null)
                    {
                        hands.RequestToggleOtherHand();
                    }

                    break;
            }
        }

        private void Update()
        {
            if (_toggleIntentTap.IsHeld)
            {
                ToggleIntentIfHeldPressExpired(Time.unscaledTime);
            }
        }

        /// <summary>
        /// A first F that waited out the window with no second was a plain toggle: do it now, away from the intent at the press. When
        /// the intent already moved meanwhile (the right button raised Harm to aim), it is where the press asked: toggling again
        /// would drop to Help while the gun is aimed.
        /// </summary>
        private void ToggleIntentIfHeldPressExpired(float now)
        {
            if (_toggleIntentTap.TakeExpired(now) && _interactionController != null && _interactionController.CurrentIntent == _intentAtHeldPress)
            {
                _interactionController.RequestToggleIntent();
            }
        }

        /// <summary>
        /// Called by combat system when a hit lands on this humanoid.
        /// </summary>
        public void OnHitReceived(float staggerDuration, Vector3? hitFrom = null)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _bodyStateMachine.ApplyStagger(staggerDuration, hitFrom);
        }

        /// <param name="windupSeconds">
        /// Effective melee windup (exertion-scaled) so the swing's strike frame lands at connect; 0 plays at natural speed.
        /// </param>
        public void RequestAttack(AnimationTriggerId attackType, float windupSeconds = 0f, byte throwVariant = 0)
        {
            if (!_bodyStateMachine.CanPerformAction())
            {
                return;
            }

            byte windup = MeleeSwingAnimation.QuantizeWindup(windupSeconds);

            // Play immediately on the owning client — don't wait for ServerRpc + SyncVar.
            byte variant = _orchestrator != null
                ? _orchestrator.PlayAttackTrigger(attackType, windup, throwVariant)
                : (attackType == AnimationTriggerId.Throw ? throwVariant : (byte)0);
            _bodyStateMachine.CmdFireTrigger(attackType, variant, windup);
        }
    }
}
