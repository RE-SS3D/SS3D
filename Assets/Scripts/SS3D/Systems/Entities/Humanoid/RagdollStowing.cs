using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>What a ragdoll does while its body is stowed in a disposal unit or pipe.</summary>
    internal static class RagdollStowing
    {
        internal static bool IsStowed(this Ragdoll ragdoll) => StowRegistry.IsStowed(ragdoll.gameObject);

        /// <summary>Moves a ragdolled body so its hips are just over <paramref name="deck"/>.</summary>
        internal static void PlaceHips(this Ragdoll ragdoll, Vector3 deck) => ragdoll.MoveBonesTo(deck);
    }
}
