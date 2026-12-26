using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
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
    /// <c>2</c> toggles Help/Harm intent (combat mode follows Harm via <see cref="InteractionController"/>); <c>F</c> shoves
    /// what is under the cursor in either intent (<see cref="ShoveInteraction"/>); <c>X</c> swaps hands, and <c>X</c> twice puts the
    /// other hand on a gun or aims a second one (<see cref="OtherHandRules"/>).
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
        private InputAction _shoveAction;
        private InputAction _swapHandsAction;
        private bool _keysSubscribed;
        private Hands _hands;

        /// <summary>
        /// Swap Hands' presses (X; owner, 2026-12-12; the intent key had it before). With a gun to put the other hand on (or a
        /// second one to aim), a first press waits <see cref="DoubleTapDetector.WindowSeconds"/> for a second: two presses then
        /// do that and leave the hands as they are, instead of swapping twice.
        /// </summary>
        private DoubleTapDetector _swapHandsTap;

        /// <summary>The selected hand when the held swap was pressed: the swap it stands for is away from this one.</summary>
        private Hand _handAtHeldPress;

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

            _hands = GetComponent<Hands>();
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);

            // Not while switched off (a dead body its player is put into): no OnDisabled would follow to let the keys go, and
            // they outlive the body. OnEnabled takes them when it comes back.
            if (IsOwner && isActiveAndEnabled)
            {
                SubscribeKeys();
            }
            else
            {
                UnsubscribeKeys();
            }
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            if (IsOwner)
            {
                SubscribeKeys();
            }
        }

        protected override void OnDisabled()
        {
            UnsubscribeKeys();
            base.OnDisabled();
        }

        private void SubscribeKeys()
        {
            if (_keysSubscribed)
            {
                return;
            }

            if (!SubSystems.TryGet(out InputSubSystem input) || input == null)
            {
                return;
            }

            _toggleIntentAction = input.ToggleIntent;
            _toggleIntentAction.performed += HandleToggleIntent;
            _shoveAction = input.Shove;
            _shoveAction.performed += HandleShove;
            _swapHandsAction = input.Inputs.Hotkeys.SwapHands;
            _swapHandsAction.performed += HandleSwapHands;
            _keysSubscribed = true;
        }

        private void UnsubscribeKeys()
        {
            if (!_keysSubscribed || _toggleIntentAction == null)
            {
                _keysSubscribed = false;
                _toggleIntentAction = null;
                return;
            }

            _toggleIntentAction.performed -= HandleToggleIntent;
            _toggleIntentAction = null;
            if (_shoveAction != null)
            {
                _shoveAction.performed -= HandleShove;
                _shoveAction = null;
            }

            if (_swapHandsAction != null)
            {
                _swapHandsAction.performed -= HandleSwapHands;
                _swapHandsAction = null;
            }

            _keysSubscribed = false;
            _swapHandsTap.Clear();
        }

        /// <summary>
        /// F: runs the shove entry on what is under the cursor, through the same Discover/RPC path as a click, so the server
        /// checks it again (range, the hand, the target's own rules). Help or Harm alike.
        /// </summary>
        private void HandleShove(InputAction.CallbackContext context)
        {
            if (!IsOwner || InputInterface.IsCapturingText || _interactionController == null)
            {
                return;
            }

            _interactionController.TryRunViableEntryOf(typeof(ShoveInteraction));
        }

        /// <summary>2: flips Help/Harm at once.</summary>
        private void HandleToggleIntent(InputAction.CallbackContext context)
        {
            if (!IsOwner || InputInterface.IsCapturingText)
            {
                return;
            }

            _interactionController?.RequestToggleIntent();
        }

        private void HandleSwapHands(InputAction.CallbackContext context)
        {
            if (!IsOwner || InputInterface.IsCapturingText || _hands == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            SwapIfHeldPressExpired(now);

            // X twice quickly puts the other hand on the gun (or aims the second one), or takes it off: the hands are not
            // swapped at all. With nothing for the other hand to do, a press swaps at once, as it always did; with something,
            // the first press waits for the second (and swaps when none comes).
            bool canDouble = OtherHandRules.Next(_hands) != OtherHandAction.None;
            switch (_swapHandsTap.Press(now, canDouble))
            {
                case TapKind.Single:
                    _hands.RequestSwapHands();
                    break;
                case TapKind.Held:
                    _handAtHeldPress = _hands.SelectedHand;
                    break;
                case TapKind.Double:
                    _hands.RequestToggleOtherHand();
                    break;
            }
        }

        private void Update()
        {
            if (_swapHandsTap.IsHeld)
            {
                SwapIfHeldPressExpired(Time.unscaledTime);
            }
        }

        /// <summary>
        /// A first X press that waited out the window with no second was a plain swap: do it now, away from the hand selected
        /// at the press. When the selection already moved meanwhile (a click on the other hand's well), it is where the press
        /// asked: swapping again would take it back.
        /// </summary>
        private void SwapIfHeldPressExpired(float now)
        {
            if (_swapHandsTap.TakeExpired(now) && _hands != null && _hands.SelectedHand == _handAtHeldPress)
            {
                _hands.RequestSwapHands();
            }
        }

        /// <summary>
        /// Called by combat system when a hit lands on this humanoid.
        /// </summary>
        public void OnHitReceived(float staggerDuration, Vector3? hitFrom = null, bool struck = false)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _bodyStateMachine.ApplyStagger(staggerDuration, hitFrom, struck);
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
