using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Help, empty hand, on a living creature: pets it (npcs.md §8, /tg/ <c>pet_bonus.dm</c>). Onlookers read "X pets Ian";
    /// a pet answers with a heart and often a happy bark (<see cref="NpcActor.ServerPetted"/>). Someone lying Downed can
    /// pet one in reach too.
    /// </summary>
    public sealed class NpcPetInteraction : IInteraction, IIntentRestrictedInteraction, INarratedInteraction
    {
        private readonly NpcActor _creature;

        public NpcPetInteraction(NpcActor creature)
        {
            _creature = creature;
        }

        /// <summary>Above the hand's other help verbs: a click on a pet pets it.</summary>
        public int Priority => 15;

        public IntentType AllowedIntent => IntentType.Help;

        public string GetName(InteractionEvent interactionEvent) => "Pet";

        public string GetGenericName() => "Pet";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _creature != null && !_creature.IsDead && interactionEvent.Source is Hand hand && hand.IsEmpty()
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _creature.ServerPetted();
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = new InteractionNarration(ActionMessageKeys.PetKey(_creature.Profile.ProperName),
                (byte)ActionVisibility.Public, InteractionNarration.ActorOf(interactionEvent), _creature.NetworkObject, null);
            return narration.Actor != null;
        }
    }
}
