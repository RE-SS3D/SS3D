using System;
using System.Collections.Generic;
using SS3D.Core.Behaviours;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Evacuation
{
    /// <summary>
    /// Server: the people, bodies, creatures and loose items in some place, to be put somewhere else unharmed. Ghosts, whoever is
    /// inside something, and what lies in a container aren't among them.
    /// </summary>
    internal sealed class LooseThings
    {
        private const float SpreadRadius = 0.25f;

        private readonly List<GameObject> _found = new();
        private readonly HashSet<GameObject> _seen = new();

        public int Count => _found.Count;

        /// <summary>Finds everything whose place on the floor <paramref name="isThere"/>.</summary>
        public void Collect(Func<Vector3, bool> isThere)
        {
            _found.Clear();
            _seen.Clear();
            foreach (BodyDraggable body in SceneRegistry<BodyDraggable>.All)
            {
                if (body != null)
                    Add(body.gameObject, body.FootprintPosition, isThere);
            }

            if (SubSystems.TryGet(out EntitySubSystem entities))
            {
                foreach (Entity entity in entities.SpawnedPlayers)
                {
                    if (entity is Human)
                        Add(entity.gameObject, entity.transform.position, isThere);
                }
            }

            foreach (AirlockDoorwayBlocker creature in SceneRegistry<AirlockDoorwayBlocker>.All)
            {
                if (creature != null)
                    Add(creature.gameObject, creature.transform.position, isThere);
            }

            foreach (Item item in SceneRegistry<Item>.All)
            {
                if (item != null && item.Container == null)
                    Add(item.gameObject, item.transform.position, isThere);
            }
        }

        public void Put(int index, Vector3 position)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            GameObject thing = _found[index];
            if (thing.TryGetComponent(out Item item))
            {
                ItemLifecycle.ServerReleaseToWorld(item, position + (Vector3.up * 0.1f), item.transform.rotation);
                return;
            }

            if (SeatRegistry.TryGetSeatOf(thing, out ISeat seat) && !SeatRegistry.TryGetVehicle(thing, out _))
                seat.ServerRelease();
            StowRegistry.Place(thing, position);
        }

        /// <summary>The <paramref name="n"/>th place around <paramref name="centre"/>, all of them on its tile.</summary>
        public static Vector3 Spread(Vector3 centre, int n) =>
            n == 0 ? centre : centre + (Quaternion.Euler(0f, 137.5f * n, 0f) * (Vector3.forward * SpreadRadius));

        private void Add(GameObject thing, Vector3 at, Func<Vector3, bool> isThere)
        {
            if (!StowRegistry.IsStowed(thing) && isThere(at) && _seen.Add(thing))
                _found.Add(thing);
        }
    }
}
