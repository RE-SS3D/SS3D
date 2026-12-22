using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Construction;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A welder on a shut airlock welds it shut, or cuts the welds on a welded one (/tg/ <c>try_to_weld_secondary</c>:
    /// 4 seconds, and the door must stay shut throughout). Sparks and sound come from the construction work cue.
    /// </summary>
    public sealed class AirLockWeldInteraction : WelderInteraction
    {
        public const float WeldSeconds = 4f;

        private readonly AirLockOpener _airLock;

        public AirLockWeldInteraction(AirLockOpener airLock)
        {
            _airLock = airLock;
            Delay = WeldSeconds;
            CheckInterval = 0.2f;
        }

        protected override Vector3 WorkPoint => _airLock.transform.position + Vector3.up;

        public override string GetName(InteractionEvent interactionEvent) => _airLock.IsWelded ? "Unweld" : "Weld shut";

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            // /tg/: a welder on an electrified door shocks the hand that holds it first, lit or not; insulated gloves take it.
            Entity welder = interactionEvent.Source.GetRootSource() is IGameObjectProvider person && person.GameObject != null
                ? person.GameObject.GetComponentInParent<Entity>()
                : null;
            if (_airLock.IsServerInitialized && welder != null && _airLock.TryGetComponent(out MachineWiring wiring) && wiring.IsLive
                && Electrocution.ServerShock(welder, Electrocution.SelectedSide(welder), _airLock.NetworkObject) == ShockOutcome.Shocked)
            {
                return false;
            }

            return base.Start(interactionEvent, reference);
        }

        protected override bool HasWork(InteractionEvent interactionEvent) =>
            _airLock != null && !_airLock.IsOpen && !_airLock.PanelsInMotion;

        protected override void Finish(InteractionEvent interactionEvent) => _airLock.ServerSetWelded(!_airLock.IsWelded);
    }
}
