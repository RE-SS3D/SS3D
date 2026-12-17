using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Construction;
using SS3D.Systems.Inventory.Containers;
using System;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>A welder cuts a disposal pipe, unit or outlet off its floorweld (/tg/ <c>welder_act</c>).</summary>
    /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
    internal sealed class DisposalSliceInteraction : DelayedInteraction, IInteraction, IToolInteraction
    {
        private readonly Component _target;
        private readonly Func<InteractionEvent, bool> _offered;
        private readonly Action<InteractionEvent> _slice;
        private readonly Func<InteractionEvent, bool> _starts;
        private int _cueId;

        /// <param name="target">What is cut.</param>
        /// <param name="seconds">How long the cut takes.</param>
        /// <param name="offered">Whether a welder is offered the cut.</param>
        /// <param name="slice">Server: the cut is through.</param>
        /// <param name="starts">Server: whether the cut may begin; it says why not itself.</param>
        public DisposalSliceInteraction(Component target, float seconds, Func<InteractionEvent, bool> offered,
            Action<InteractionEvent> slice, Func<InteractionEvent, bool> starts = null)
        {
            _target = target;
            _offered = offered;
            _slice = slice;
            _starts = starts;
            Delay = seconds;
            CheckInterval = 0.1f;
        }

        public int Priority => 45;

        public override string GetName(InteractionEvent interactionEvent) => "Slice off floorweld";

        public override string GetGenericName() => "WeldDisposal";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _target != null
            && AssemblyToolCheck.MatchesTool(HeldItems.GetHeldItem(interactionEvent), AssemblyToolKind.Welder)
            && InteractionExtensions.RangeCheck(interactionEvent)
            && _offered(interactionEvent);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (_starts != null && !_starts(interactionEvent))
            {
                return false;
            }

            bool started = base.Start(interactionEvent, reference);
            if (started && SubSystems.TryGet(out ConstructionPlacementSubSystem cues))
            {
                Vector3 point = interactionEvent.HasPoint ? interactionEvent.Point : _target.transform.position;
                _cueId = cues.ServerBeginWorkCue(point, DisposalActor.PositionOf(interactionEvent, point),
                    ConstructionInput.Welder, Delay);
            }

            return started;
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            EndCue();
            _slice(interactionEvent);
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
