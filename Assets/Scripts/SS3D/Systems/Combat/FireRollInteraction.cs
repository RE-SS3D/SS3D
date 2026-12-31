using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A burning player throws themself down and rolls the fire out (<see cref="FireRoll"/>): the resist key, or their own menu.
    /// </summary>
    public sealed class FireRollInteraction : IInteraction, IHandsFreeInteraction, IAnyIntentInteraction, IMenuOnlyInteraction
    {
        private readonly HumanHealthController _health;

        public FireRollInteraction(HumanHealthController health) => _health = health;

        public int Priority => 50;

        /// <summary><paramref name="others"/>, with this on a body that could roll now.</summary>
        public static IInteraction[] AddTo(IInteraction[] others, Component body)
        {
            if (!body.TryGetComponent(out HumanHealthController health) || !FireRoll.MayRoll(health))
            {
                return others;
            }

            IInteraction[] all = new IInteraction[others.Length + 1];
            others.CopyTo(all, 0);
            all[others.Length] = new FireRollInteraction(health);
            return all;
        }

        public string GetName(InteractionEvent interactionEvent) => "Stop, drop and roll";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Resist);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            FireRoll.MayRoll(_health) && InteractionNarration.ActorOf(interactionEvent) == _health.NetworkObject;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            FireRoll.ServerBegin(_health);
            return false;
        }
    }
}
