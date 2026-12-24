using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// A sink: as much water as anyone wants (cleaning.md §3, /tg/ <c>/obj/structure/sink</c>). Fills an open container in the
    /// hand, or takes what is in it; a mop is rinsed and wetted at it (<see cref="WetMopInteraction"/>), and
    /// anything else, or the hands, washed (<see cref="WashAtSinkInteraction"/>).
    /// </summary>
    public sealed class Sink : InteractionTargetNetworkBehaviour
    {
        private static readonly IInteraction Fill = new FillAtSinkInteraction();
        private static readonly IInteraction Empty = new EmptyIntoSinkInteraction();

        // Washing takes time, and keeps it.
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new[] { Fill, Empty, new WashAtSinkInteraction() };

        /// <summary>Server: everyone near hears the tap.</summary>
        internal void ServerRun() => CleaningSounds.ServerPlay(CleaningSounds.Faucet, transform.position, NetworkObject, 0.5f);

        /// <summary>Server: washes <paramref name="held"/>, or without it the person's hands.</summary>
        internal void ServerWash(Entity person, Item held)
        {
            Wash(person, held, true);
            ObserversWash(person != null ? person.NetworkObject : null, held != null ? held.NetworkObject : null);
        }

        private static void Wash(Entity person, Item held, bool asServer)
        {
            if (held != null)
            {
                CleanerWash.WashItem(held, asServer);
            }
            else if (person != null)
            {
                CleanerWash.WashHands(person, asServer);
            }
        }

        [ObserversRpc]
        private void ObserversWash(NetworkObject person, NetworkObject held) =>
            Wash(person != null ? person.GetComponent<Entity>() : null, held != null ? held.GetComponent<Item>() : null, false);
    }
}
