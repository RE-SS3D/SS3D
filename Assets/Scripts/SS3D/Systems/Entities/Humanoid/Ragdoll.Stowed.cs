using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    public partial class Ragdoll
    {
        /// <summary>A stowed body's bones hold still; out again, a ragdolled one falls where this peer moves it.</summary>
        internal void RefreshStowed()
        {
            CacheRagdollParts();
            ToggleKinematic(!(IsKnockedDown && IsRagdollPhysicsAuthority()));
        }

        /// <summary>Moves a ragdolled body so its hips are just over <paramref name="deck"/>.</summary>
        internal void PlaceHips(Vector3 deck) => MoveBonesTo(deck);

        private bool IsStowed => StowRegistry.IsStowed(gameObject);
    }
}
