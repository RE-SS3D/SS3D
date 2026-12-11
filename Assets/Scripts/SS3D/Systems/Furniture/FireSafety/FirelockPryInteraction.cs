using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Construction;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture.FireSafety
{
    /// <summary>A crowbar on a shut firelock: pries it open and holds it while you stand in the doorway (<see cref="Firelock.ServerPry"/>).</summary>
    public sealed class FirelockPryInteraction : IToolInteraction, INarratedInteraction
    {
        private readonly Firelock _firelock;

        // Server, main thread: what the last Start did (narration follows Start directly).
        private bool _pried;

        public FirelockPryInteraction(Firelock firelock)
        {
            _firelock = firelock;
        }

        public int Priority => 35;

        public string GetName(InteractionEvent interactionEvent) => "Pry open";

        public string GetGenericName() => "PryFirelock";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Open;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _firelock != null
            && !_firelock.IsOpen
            && ConstructionTool.Is(interactionEvent.Source as Item, ConstructionToolKind.Crowbar)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _pried = _firelock.ServerPry(interactionEvent.Source.GetComponentInParent<Entity>());
            return _pried;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (!_pried)
                return false;

            narration = new InteractionNarration(ActionMessageKeys.PryAirlockOpen, (byte)ActionVisibility.Public,
                InteractionNarration.ActorOf(interactionEvent), InteractionNarration.TargetOf(interactionEvent), null);
            return narration.Actor != null;
        }
    }
}
