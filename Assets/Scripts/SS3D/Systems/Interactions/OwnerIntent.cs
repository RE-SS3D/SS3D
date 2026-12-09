using System;
using SS3D.Interactions;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// The owning client's intent (Help or Harm), ahead of the replicated one on <see cref="InteractionController"/>: the
    /// toggle and the combat stance that follows intent. The controller sends each change to the server and takes the
    /// replicated intent back through <see cref="Sync"/>.
    /// </summary>
    public sealed class OwnerIntent
    {
        private readonly InteractionController _controller;
        private readonly Action<IntentType> _sendToServer;

        /// <param name="controller">The owner's controller, whose body takes the stance.</param>
        /// <param name="sendToServer">Sends a new intent to the server (the controller's intent ServerRpc).</param>
        public OwnerIntent(InteractionController controller, Action<IntentType> sendToServer)
        {
            _controller = controller;
            _sendToServer = sendToServer;
        }

        public IntentType Value { get; private set; } = IntentType.Help;

        /// <summary>Takes the replicated intent (on spawn, or when the server changes it) and the stance that goes with it.</summary>
        public void Sync(IntentType intent)
        {
            Value = intent;
            ApplyCombatMode(intent);
        }

        public void Toggle()
        {
            Set(Value == IntentType.Harm ? IntentType.Help : IntentType.Harm);
        }

        private void Set(IntentType intent)
        {
            if (Value == intent)
            {
                return;
            }

            Value = intent;
            _sendToServer(intent);
            ApplyCombatMode(intent);
        }

        /// <summary>
        /// Harm always enters combat stance; Help returns to peaceful. Owner-driven Cmd.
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

            if (intent == IntentType.Harm)
            {
                HumanoidCombatMode stance = HumanoidCombatMode.Melee;
                if (_controller.TryGetComponent(out HumanoidBodyStateBridge bridge))
                {
                    stance = bridge.ResolveCombatStance();
                }

                if (body.CombatMode != stance)
                {
                    body.CmdSetCombatMode(stance);
                }
            }
            else if (body.CombatMode.IsCombat())
            {
                body.CmdSetCombatMode(HumanoidCombatMode.Peaceful);
            }
        }
    }
}
