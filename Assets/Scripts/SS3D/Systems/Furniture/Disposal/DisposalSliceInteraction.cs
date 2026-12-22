using System;
using SS3D.Interactions;
using SS3D.Systems.Construction;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A welder works a disposal piece: it cuts a pipe, unit or outlet off its floorweld, slices a stub away, or welds a
    /// loose piece down (/tg/ <c>welder_act</c>).
    /// </summary>
    internal sealed class DisposalSliceInteraction : WelderInteraction
    {
        private readonly Component _target;
        private readonly Func<InteractionEvent, bool> _offered;
        private readonly Action<InteractionEvent> _slice;
        private readonly Func<InteractionEvent, bool> _starts;
        private readonly string _name;

        /// <param name="target">What is cut.</param>
        /// <param name="seconds">How long the cut takes.</param>
        /// <param name="offered">Whether a welder is offered the cut.</param>
        /// <param name="slice">Server: the cut is through.</param>
        /// <param name="starts">Server: whether the cut may begin; it says why not itself.</param>
        /// <param name="name">What the menu calls it.</param>
        public DisposalSliceInteraction(Component target, float seconds, Func<InteractionEvent, bool> offered,
            Action<InteractionEvent> slice, Func<InteractionEvent, bool> starts = null, string name = "Slice off floorweld")
        {
            _name = name;
            _target = target;
            _offered = offered;
            _slice = slice;
            _starts = starts;
            Delay = seconds;
            CheckInterval = 0.1f;
        }

        public override int Priority => 45;

        protected override Vector3 WorkPoint => _target.transform.position;

        public override string GetName(InteractionEvent interactionEvent) => _name;

        protected override bool HasWork(InteractionEvent interactionEvent) => _target != null && _offered(interactionEvent);

        protected override bool MayStart(InteractionEvent interactionEvent) => _starts == null || _starts(interactionEvent);

        protected override void Finish(InteractionEvent interactionEvent) => _slice(interactionEvent);
    }
}
