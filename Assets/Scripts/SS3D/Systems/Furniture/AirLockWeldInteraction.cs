using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Construction;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A welder on a shut airlock welds it shut, or cuts the welds on a welded one (/tg/ <c>try_to_weld_secondary</c>:
    /// 4 seconds, and the door must stay shut throughout). Sparks and sound come from the construction work cue.
    /// </summary>
    /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
    public sealed class AirLockWeldInteraction : DelayedInteraction, IInteraction, IToolInteraction
    {
        public const float WeldSeconds = 4f;

        private readonly AirLockOpener _airLock;
        private int _cueId;

        public AirLockWeldInteraction(AirLockOpener airLock)
        {
            _airLock = airLock;
            Delay = WeldSeconds;
            CheckInterval = 0.2f;
        }

        /// <summary>Above the construction steps (35) a welder also offers on the door's tile.</summary>
        public int Priority => 38;

        public override string GetName(InteractionEvent interactionEvent) => _airLock.IsWelded ? "Unweld" : "Weld shut";

        public override string GetGenericName() => "WeldAirlock";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _airLock != null
            && !_airLock.IsOpen
            && !_airLock.PanelsInMotion
            && ConstructionTool.Is(interactionEvent.Source as Item, ConstructionToolKind.Welder)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            // /tg/: a welder on an electrified door shocks the hand that holds it first; insulated gloves take it.
            Entity welder = interactionEvent.Source.GetRootSource() is IGameObjectProvider person && person.GameObject != null
                ? person.GameObject.GetComponentInParent<Entity>()
                : null;
            if (_airLock.IsServerInitialized && welder != null && _airLock.TryGetComponent(out MachineWiring wiring) && wiring.IsLive
                && Electrocution.ServerShock(welder, Electrocution.SelectedSide(welder), _airLock.NetworkObject) == ShockOutcome.Shocked)
            {
                return false;
            }

            bool started = base.Start(interactionEvent, reference);
            if (started && SubSystems.TryGet(out ConstructionPlacementSubSystem cues))
            {
                Vector3 point = interactionEvent.HasPoint ? interactionEvent.Point : _airLock.transform.position + Vector3.up;
                Vector3 worker = interactionEvent.Source.GetRootSource() is IGameObjectProvider root && root.GameObject != null
                    ? root.GameObject.transform.position
                    : point;
                _cueId = cues.ServerBeginWorkCue(point, worker, ConstructionInput.Welder, WeldSeconds);
            }

            return started;
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            EndCue();
            _airLock.ServerSetWelded(!_airLock.IsWelded);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) => EndCue();

        private void EndCue()
        {
            if (_cueId > 0 && SubSystems.TryGet(out ConstructionPlacementSubSystem cues))
            {
                cues.ServerEndWorkCue(_cueId);
            }

            _cueId = 0;
        }
    }
}
