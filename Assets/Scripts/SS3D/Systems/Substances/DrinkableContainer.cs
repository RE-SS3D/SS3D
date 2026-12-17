using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances.Interactions;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// A container that is drunk from by hand, a soda can, a mug, a bucket or a gas tank: sealed
    /// (<see cref="SubstanceContainer.Locked"/>), the one thing to do with it is open it, after that drink from it. Only the
    /// hand that holds it gets either.
    /// </summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class DrinkableContainer : MonoBehaviour, IInteractionTarget, IGameObjectProvider
    {
        private static readonly IInteraction[] Interactions = { new OpenContainerInteraction(), new DrinkInteraction() };

        [Tooltip("Millilitres one drink takes.")]
        [SerializeField] private float _sipMl = 50f;

        private SubstanceContainer _container;

        public GameObject GameObject => gameObject;

        public SubstanceContainer Container => _container != null ? _container : _container = GetComponent<SubstanceContainer>();

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => Interactions;

        /// <summary>The container that is this event's target, when the hand doing it is the one holding it.</summary>
        internal static bool TryGetHeld(InteractionEvent interactionEvent, out DrinkableContainer held, out Hand hand)
        {
            held = interactionEvent.Target as DrinkableContainer;
            hand = interactionEvent.Source?.GetRootSource() as Hand;
            return held != null && hand != null && hand.ItemInHand != null && hand.ItemInHand.gameObject == held.gameObject;
        }

        /// <summary>
        /// Server: one drink goes into <paramref name="drinker"/>'s stomach, no more than the stomach has room for, so none of
        /// it is lost.
        /// </summary>
        internal void ServerDrink(BodyReagents drinker)
        {
            float room = BodyChemistry.StomachCapacityMl - MixtureOperations.TotalVolumeMl(drinker.Stomach);
            float sip = Mathf.Min(_sipMl, room);
            if (sip <= SubstanceConstants.VolumeEpsilonMl)
            {
                return;
            }

            foreach (MixtureEntry entry in Container.Take(sip))
            {
                drinker.ServerIngest(entry.Reagent, entry.VolumeMl);
            }
        }
    }
}
