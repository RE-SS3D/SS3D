using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Server: the bodies with nobody in them, those players left behind, dead or for another body, and combat dummies. They
    /// aren't among the spawned players, so round end despawns them from here, or each would leak into the next round. So would
    /// a body that isn't an <see cref="Entity"/>, a skeleton: nobody lists those but <see cref="SceneRegistry{T}"/>.
    /// </summary>
    internal sealed class EmptyBodies
    {
        private readonly List<Entity> _bodies = new();

        public void Add(Entity body) => _bodies.Add(body);

        public void Remove(Entity body) => _bodies.Remove(body);

        /// <summary>Adds a body just spawned with nobody in it, and hands it back; null when the spawn failed.</summary>
        public Entity Track(Entity spawned)
        {
            if (spawned != null)
            {
                _bodies.Add(spawned);
            }

            return spawned;
        }

        /// <summary>Round end: <paramref name="despawn"/> for each one still in the world, and the list is empty. Skeletons go too.</summary>
        public void DespawnAll(Action<Entity> despawn)
        {
            foreach (Entity body in _bodies)
            {
                if (body != null && body.IsSpawned)
                {
                    despawn(body);
                }
            }

            _bodies.Clear();
            List<BodyDraggable> lying = new();
            SceneRegistry<BodyDraggable>.CopyTo(lying);
            foreach (BodyDraggable body in lying)
            {
                if (body != null && body.IsSpawned && !body.TryGetComponent(out Entity _))
                {
                    body.NetworkObject.Despawn();
                }
            }
        }
    }
}
