using System;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// The owning client's intent (Help or Harm), ahead of the replicated one on <see cref="InteractionController"/>: the
    /// toggle, the right button's aim hold with a wielded gun (<see cref="AimHold"/>), and the combat stance that follows
    /// intent. The controller sends each change to the server, takes the replicated intent back through
    /// <see cref="Sync"/> and ticks the hold every owner frame.
    /// </summary>
    public sealed class OwnerIntent
    {
        /// <summary>How long one frame's aim of a carried tool keeps the body turned (s), as a throw being readied does.</summary>
        private const float CarriedAimFacingSeconds = 0.1f;

        private readonly InteractionController _controller;
        private readonly Action<IntentType> _sendToServer;
        private readonly Action _openInteractionMenu;
        private readonly Func<CombatInteractionNetwork> _combatNetwork;

        /// <summary>Right button with a gun in hand: a hold aims (Harm while held; only then is the gun raised and fired), a click opens the menu.</summary>
        private AimHold _aimHold;

        /// <summary>The aim hold took the owner from Help to Harm, so letting go gives Help back.</summary>
        private bool _aimRaisedIntent;

        private IAimedTool _tool;

        /// <summary>The stance last asked of the server, which the synced one lags by a round trip.</summary>
        private HumanoidCombatMode _askedStance = HumanoidCombatMode.Peaceful;

        /// <param name="controller">The owner's controller, whose body takes the stance.</param>
        /// <param name="sendToServer">Sends a new intent to the server (the controller's intent ServerRpc).</param>
        /// <param name="openInteractionMenu">Opens the interaction menu, for a click of the right button.</param>
        /// <param name="combatNetwork">The body's combat network, for throw mode; it may return null.</param>
        public OwnerIntent(
            InteractionController controller,
            Action<IntentType> sendToServer,
            Action openInteractionMenu,
            Func<CombatInteractionNetwork> combatNetwork)
        {
            _controller = controller;
            _sendToServer = sendToServer;
            _openInteractionMenu = openInteractionMenu;
            _combatNetwork = combatNetwork;

            // The head look (HeadLookAim) asks whether the aim holds the press, on whichever side of the aim's own tick it
            // runs. The aim is private to this class, so the body's hands are given the question.
            if (controller.TryGetComponent(out Hands hands))
            {
                hands.AimHoldsRightButton = () => _aimHold.HoldsButton;
            }
        }

        public IntentType Value { get; private set; } = IntentType.Help;

        /// <summary>The right button holds a gun aimed (Harm fires it; without the aim Harm swings).</summary>
        /// <summary>A gun is aimed. A tool held aimed is <see cref="IsAimingTool"/>.</summary>
        public bool IsAiming => _aimHold.IsAiming && _tool == null;

        public bool IsAimingTool => _tool != null;

        /// <summary>Takes the replicated intent (on spawn, or when the server changes it) and the stance that goes with it.</summary>
        public void Sync(IntentType intent)
        {
            Value = intent;
            ApplyCombatMode(intent);
        }

        public void Toggle()
        {
            // The player's own choice outlives an aim hold: letting go of the button no longer gives Help back.
            _aimRaisedIntent = false;
            Set(Value == IntentType.Harm ? IntentType.Help : IntentType.Harm);
        }

        /// <summary>
        /// The right button went down. With a wielded gun it starts the hold, which decides between a click (the menu, on
        /// release) and a hold (aim) in <see cref="TickAimHold"/>, and returns true; otherwise the caller opens the menu.
        /// </summary>
        public bool TryPressAim()
        {
            if (!MayAim())
            {
                return false;
            }

            _aimHold.Press(Time.unscaledTime);
            return true;
        }

        /// <summary>Forgets a pending or raised aim without lowering intent (the owner is leaving the game).</summary>
        public void ResetAim()
        {
            LowerTool();
            _aimHold.Reset();
            _aimRaisedIntent = false;
        }

        /// <summary>
        /// Right button with a wielded gun: held, it aims, taking Harm intent for as long as it stays down if it was not on, and
        /// asks for the Ranged stance (the raised gun, the aim reticle and the server's fire gate follow it); let go, the gun is
        /// lowered and Harm swings. Clicked, it opens the menu as without a gun.
        /// </summary>
        /// <param name="viewInteractions">The right button's action.</param>
        public void TickAimHold(InputAction viewInteractions)
        {
            if (!_aimHold.IsPending && !_aimHold.IsAiming)
            {
                return;
            }

            bool enabled = viewInteractions.enabled;
            bool down = enabled && viewInteractions.IsPressed();
            bool mayAim = MayAim();
            switch (_aimHold.Tick(down, mayAim, Time.unscaledTime))
            {
                case AimHoldEvent.Begin:
                    if (AimHold.TryGetTool(_controller.GetComponent<Hands>(), out _tool))
                    {
                        _tool.SetAimed(true);
                        ApplyCombatMode(Value);
                        break;
                    }

                    _aimRaisedIntent = Value != IntentType.Harm;
                    Set(IntentType.Harm);
                    break;
                case AimHoldEvent.End:
                    if (_tool != null)
                    {
                        LowerTool();
                        ApplyCombatMode(Value);
                        break;
                    }

                    // Harm the aim took gives Help back; Harm that was on stays, with the gun lowered.
                    Set(_aimRaisedIntent && Value == IntentType.Harm ? IntentType.Help : Value);
                    _aimRaisedIntent = false;
                    break;
                case AimHoldEvent.Tap:
                    if (enabled && !InputInterface.IsPointerOverInterface())
                    {
                        _openInteractionMenu();
                    }

                    break;
            }

            if (_tool is ICarriedAimTool && _controller.TryGetComponent(out HumanoidController body)
                && body.TryGetCombatAim(out float yaw, out _, out _))
            {
                body.FaceThrow(yaw, CarriedAimFacingSeconds);
            }
        }

        private bool MayAim()
        {
            Hands hands = _controller.GetComponent<Hands>();
            bool holdsTool = AimHold.TryGetTool(hands, out IAimedTool tool);

            // Swapping what is held ends a tool's aim, and a tool isn't aimed in Harm, where a click is a swing.
            return AimHold.MayAim(hands, _combatNetwork())
                && (_tool == null || tool == _tool)
                && (!holdsTool || Value != IntentType.Harm);
        }

        private void LowerTool()
        {
            // The item may be gone already.
            if (_tool is UnityEngine.Object alive && alive != null)
            {
                _tool.SetAimed(false);
            }

            _tool = null;
        }

        private void Set(IntentType intent)
        {
            // The same intent still refreshes the stance: the aim hold raises and lowers the gun within Harm.
            if (Value != intent)
            {
                Value = intent;
                _sendToServer(intent);
            }

            ApplyCombatMode(intent);
        }

        /// <summary>
        /// Harm always enters combat stance, Ranged only while a gun is aimed (<see cref="AimHold"/>); Help returns to peaceful. Owner-driven Cmd.
        /// </summary>
        private void ApplyCombatMode(IntentType intent)
        {
            if (!_controller.IsOwner)
            {
                return;
            }

            if (!_controller.TryGetComponent(out HumanoidBodyStateMachine body))
            {
                return;
            }

            // An aimed tool takes the gun's stance whatever the intent, unless it stays carried.
            if (intent == IntentType.Harm || (_tool != null && _tool is not ICarriedAimTool))
            {
                HumanoidCombatMode stance = HumanoidCombatMode.Melee;
                if (_controller.TryGetComponent(out HumanoidBodyStateBridge bridge))
                {
                    stance = bridge.ResolveCombatStance().HarmStance(_aimHold.IsAiming);
                }

                // The asked stance too, not only the synced one: a gun aimed and lowered within a round trip finds the synced
                // stance not yet raised, and without this the server would keep the gun up (and the swing refused).
                if (body.CombatMode != stance || _askedStance != stance)
                {
                    Ask(body, stance);
                }
            }
            else if (body.CombatMode.IsCombat() || _askedStance.IsCombat())
            {
                Ask(body, HumanoidCombatMode.Peaceful);
            }
        }

        private void Ask(HumanoidBodyStateMachine body, HumanoidCombatMode stance)
        {
            _askedStance = stance;
            body.CmdSetCombatMode(stance);
        }
    }
}
