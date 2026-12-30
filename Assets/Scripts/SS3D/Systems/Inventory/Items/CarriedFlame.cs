using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Server: the small fire on an item somebody can carry: a lit welder, a Zippo, the end of a cigar. Where it burns, and when
    /// it next heats the air there.
    /// </summary>
    public sealed class CarriedFlame
    {
        /// <summary>Seconds between its heat on its tile.</summary>
        private const float Seconds = 0.5f;

        private float _since;

        /// <summary>It has only just been lit.</summary>
        public void Restart() => _since = 0f;

        /// <summary>Counts the time; true when it is due to heat its tile again.</summary>
        public bool IsDue(float deltaTime)
        {
            _since += deltaTime;
            if (_since < Seconds)
            {
                return false;
            }

            _since = 0f;
            return true;
        }

        /// <summary>
        /// Whether <paramref name="item"/> is out in the open: lying loose, in a hand or between the lips. Put away in a bag, a
        /// pocket or on a belt it lights nothing, as /tg/'s <c>open_flame</c>, nor does it in a disposal pipe.
        /// </summary>
        /// <param name="position">Where its fire is: on its holder's tile, at its own height, never through a wall it pokes into.</param>
        public static bool IsInTheOpen(Item item, out Vector3 position)
        {
            position = item.transform.position;
            if (IsInPipe(item))
            {
                return false;
            }

            AttachedContainer container = item.Container;
            if (container == null)
            {
                return true;
            }

            if (container.Type is not (ContainerType.Hand or ContainerType.Mask))
            {
                return false;
            }

            Entity holder = container.GetComponentInParent<Entity>();
            if (holder != null)
            {
                Vector3 feet = holder.transform.position;
                position = new Vector3(feet.x, position.y, feet.z);
            }

            return true;
        }

        /// <summary>
        /// Whether <paramref name="item"/> is going down a disposal pipe: by itself, in a bag, or carried by a rider. The air and
        /// fire of the tiles passed don't reach what is in there (disposal.md §8), so its own doesn't reach those tiles.
        /// </summary>
        public static bool IsInPipe(Item item)
        {
            // A worn bag isn't the body's child, so what the item is in is followed out to the body.
            for (Item at = item; at != null;)
            {
                if (at.Holder.Kind == HolderKind.Transit)
                {
                    return true;
                }

                AttachedContainer container = at.Container;
                Entity holder = container != null ? container.GetComponentInParent<Entity>() : null;
                if (holder != null)
                {
                    return StowRegistry.IsInPipe(holder.gameObject);
                }

                at = container != null ? container.GetComponentInParent<Item>() : null;
            }

            return false;
        }

        /// <summary>Heats the air there as an open flame does: plasma catches, and spilled fuel if the flame is down at it.</summary>
        public static void HeatAt(Vector3 position)
        {
            if (SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.ServerExposeHeat(position, AtmosIgnition.OpenFlameTemperature, openFlame: true);
            }
        }
    }
}
