using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// A timed job done with a welder outside the assembly graph: a door's weld, a pipe's, a disposal piece's, a bot's repair.
    /// It is offered with the welder out too, so choosing it can say why not; it starts only with the flame lit and stops when
    /// that goes out, whether switched off or out of fuel (/tg/ <c>tool_use_check</c>). Shows the welding cue while it runs.
    /// </summary>
    public abstract class WelderInteraction : DelayedInteraction, IInteraction, IToolInteraction
    {
        private int _cueId;

        /// <summary>38 is above the construction steps (35) a welder also offers on the same tile.</summary>
        public virtual int Priority => 38;

        /// <summary>Where the sparks fly when the click has no point.</summary>
        protected abstract Vector3 WorkPoint { get; }

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public sealed override bool CanInteract(InteractionEvent interactionEvent) =>
            ConstructionTool.Is(HeldItems.GetHeldItem(interactionEvent), ConstructionToolKind.Welder)
            && HasWork(interactionEvent)
            && InteractionExtensions.RangeCheck(interactionEvent);

        protected sealed override bool CanContinue(InteractionEvent interactionEvent) =>
            CanInteract(interactionEvent) && !WeldingTool.IsUnlit(interactionEvent);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (WeldingTool.ServerRefuseUnlit(interactionEvent) || !MayStart(interactionEvent))
            {
                return false;
            }

            bool started = base.Start(interactionEvent, reference);
            if (started && SubSystems.TryGet(out ConstructionPlacementSubSystem cues))
            {
                Vector3 point = interactionEvent.HasPoint ? interactionEvent.Point : WorkPoint;
                Vector3 worker = interactionEvent.Source.GetRootSource() is IGameObjectProvider root && root.GameObject != null
                    ? root.GameObject.transform.position
                    : point;
                _cueId = cues.ServerBeginWorkCue(point, worker, ConstructionInput.Welder, Delay);
            }

            return started;
        }

        public sealed override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) => EndCue();

        /// <summary>Whether the target is there and needs this weld; asked again throughout the job.</summary>
        protected abstract bool HasWork(InteractionEvent interactionEvent);

        /// <summary>Server: whether the job may begin with a lit welder; it says why not itself.</summary>
        protected virtual bool MayStart(InteractionEvent interactionEvent) => true;

        /// <summary>Server: the weld is done.</summary>
        protected abstract void Finish(InteractionEvent interactionEvent);

        protected sealed override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            EndCue();
            Finish(interactionEvent);
        }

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
