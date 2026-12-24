using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Hunger
{
    /// <summary>
    /// Takes a bite of the food in your hand (hunger.md §3; /tg/'s <c>edible.dm</c>): yourself only, bite after bite while the
    /// use key is held, as drinking goes. A full body is told so and the food keeps its bite.
    /// </summary>
    public sealed class EatInteraction : IInteraction, INarratedInteraction, IHoldRepeatInteraction
    {
        private string _line;
        private EdibleItemExtension _food;

        public int Priority => 20;

        /// <summary>The same pace as drinking.</summary>
        public float RepeatSeconds => 1.25f;

        /// <summary>The same hand-to-mouth gesture as drinking.</summary>
        public InteractionClip Clip => InteractionClip.Drink;

        public string GetName(InteractionEvent interactionEvent) => "Eat";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Eat);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            TryGetHeldFood(interactionEvent, out EdibleItemExtension food) && food.BitesLeft > 0
            && interactionEvent.Source.GetActorComponent<HungerController>() != null;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            HungerController body = interactionEvent.Source.GetActorComponent<HungerController>();
            if (body == null || !TryGetHeldFood(interactionEvent, out _food) || _food.BitesLeft == 0)
            {
                return false;
            }

            if (!body.ServerTryEat(_food.NutritionPerBite))
            {
                _line = ActionMessageKeys.TooFull;
                return false;
            }

            Hand hand = interactionEvent.Source.GetRootSource() as Hand;
            _line = _food.ServerTakeBite(hand != null ? hand.Container : null) ? ActionMessageKeys.EatLastBite : ActionMessageKeys.EatBite;
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_line == null)
            {
                return false;
            }

            // The food is gone after its last bite, so only the other bites name it.
            bool refused = _line == ActionMessageKeys.TooFull;
            narration = new InteractionNarration(_line, (byte)(refused ? ActionVisibility.TargetOnly : ActionVisibility.Public),
                refused ? null : InteractionNarration.ActorOf(interactionEvent),
                refused ? InteractionNarration.ActorOf(interactionEvent) : null,
                _line == ActionMessageKeys.EatBite ? _food.NetworkObject : null);
            return true;
        }

        // The event's target is food in the acting body's active hand.
        private static bool TryGetHeldFood(InteractionEvent interactionEvent, out EdibleItemExtension food)
        {
            food = null;
            return interactionEvent?.Target is IGameObjectProvider target && target.GameObject != null
                && target.GameObject.TryGetComponent(out food)
                && interactionEvent.Source?.GetActorComponent<IHandsController>()?.GetActiveInteractionSource()?.GameObject == food.gameObject;
        }
    }
}
