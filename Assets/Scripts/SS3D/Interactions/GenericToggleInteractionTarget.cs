#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Interactions.Interfaces;
using System;
using System.Collections.Generic;

namespace SS3D.Interactions
{
    /// <summary>
    /// Small script to make a game object toggleable. All it does is send an OnToggle event when its state changes.
    /// </summary>
    public class GenericToggleInteractionTarget : InteractionTargetNetworkBehaviour, IToggleable, IUseTarget
    {
        private readonly SyncVar<bool> _on = new();
        public Action<bool> OnToggle;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            List<IInteraction> interactions = new(1)
            {
                new ToggleInteraction
                {
                    CanInteractCallback = _ => !(TryGetComponent(out IToggleLock toggleLock) && toggleLock.ToggleLocked)
                        && (GetState() || !TryGetComponent(out IToggleGate gate) || gate.MayTurnOn),
                },
            };

            return interactions.ToArray();
        }

        public bool GetState()
        {
            return _on.Value;
        }

        [Server]
        public void Toggle()
        {
            _on.Value = !_on.Value;

            OnToggle?.Invoke(_on.Value);
        }
    }
}
