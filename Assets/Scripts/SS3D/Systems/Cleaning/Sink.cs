using SS3D.Interactions;
using SS3D.Interactions.Interfaces;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// A sink: as much water as anyone wants (cleaning.md §3, /tg/ <c>/obj/structure/sink</c>). Fills an open container in the
    /// hand, or takes what is in it; a mop is rinsed and wetted at it (<see cref="WetMopInteraction"/>).
    /// </summary>
    public sealed class Sink : InteractionTargetNetworkBehaviour
    {
        private static readonly IInteraction[] Interactions = { new FillAtSinkInteraction(), new EmptyIntoSinkInteraction() };

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => Interactions;

        /// <summary>Server: everyone near hears the tap.</summary>
        internal void ServerRun() => CleaningSounds.ServerPlay(CleaningSounds.Faucet, transform.position, NetworkObject, 0.5f);
    }
}
