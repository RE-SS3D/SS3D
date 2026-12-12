using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// A crowbar pries an APC's cover open (/tg/ <c>crowbar_act</c>). /tg/ opens it at once; here it takes two seconds and
    /// stops if the engineer moves, is hurt or is knocked down, so sabotaging an APC has a window to be caught in.
    /// </summary>
    /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
    public sealed class PryApcCoverInteraction : DelayedInteraction, IInteraction, IToolInteraction
    {
        public const float PrySeconds = 2f;

        private readonly ApcCover _cover;

        public PryApcCoverInteraction(ApcCover cover)
        {
            _cover = cover;
            Delay = PrySeconds;
            CheckInterval = 0.2f;
        }

        /// <summary>Above the panel (60): with a crowbar in hand a click on an APC means prying it.</summary>
        public int Priority => 65;

        public override string GetName(InteractionEvent interactionEvent) => "Pry open cover";

        public override string GetGenericName() => "PryApcCover";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Open;

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _cover != null
            && PowerCellRules.CanPryCover(
                _cover.IsOpen,
                ConstructionTool.Is(interactionEvent?.Source as Item, ConstructionToolKind.Crowbar),
                PowerCellInteractionContext.ActorCanAct(interactionEvent))
            && InteractionExtensions.RangeCheck(interactionEvent);

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference) =>
            _cover.ServerSetOpen(true);

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }
    }

    /// <summary>Shuts an open cover, with a crowbar in hand (it wins the click) or an empty one.</summary>
    public sealed class CloseApcCoverInteraction : IInteraction, IClientInteractionSource
    {
        private readonly ApcCover _cover;
        private readonly bool _withCrowbar;

        public CloseApcCoverInteraction(ApcCover cover, bool withCrowbar)
        {
            _cover = cover;
            _withCrowbar = withCrowbar;
        }

        public int Priority => _withCrowbar ? 65 : 55;

        public string GetName(InteractionEvent interactionEvent) => "Close cover";

        public string GetGenericName() => _withCrowbar ? "CloseApcCoverWithCrowbar" : "CloseApcCover";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Open;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (_cover == null || interactionEvent == null)
            {
                return false;
            }

            bool fits = _withCrowbar
                ? ConstructionTool.Is(interactionEvent.Source as Item, ConstructionToolKind.Crowbar)
                : interactionEvent.Source is Hand hand && hand.IsEmpty();
            return PowerCellRules.CanCloseCover(
                       _cover.IsOpen,
                       _cover.IsBroken,
                       fits,
                       PowerCellInteractionContext.ActorCanAct(interactionEvent))
                   && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _cover.ServerSetOpen(false);
            return false;
        }
    }
}
