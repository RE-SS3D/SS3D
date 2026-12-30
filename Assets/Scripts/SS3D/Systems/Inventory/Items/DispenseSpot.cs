using System.Linq;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// How goods a machine hands out fit where they go: how much room one takes standing, how it stands on a spot, and where one
    /// starts to be flung out of the slot. Which spot is free is <c>AssemblyDropSpots</c>' to say.
    /// </summary>
    public static class DispenseSpot
    {
        private const float Gap = 0.04f;
        private const float MinHalfWidth = 0.03f;
        private const float MaxHalfWidth = 0.4f;

        /// <summary>How high a flung item starts at least, over the floor whichever way up it is, metres.</summary>
        public const float FlingHeight = 0.6f;

        /// <summary>The space <paramref name="prefab"/> takes about its pivot, at rest and turned <paramref name="yawDegrees"/>.</summary>
        public static Bounds AtRest(Item prefab, float yawDegrees) => SizeOf(prefab, ItemPlacement.WorldRotation(prefab, yawDegrees));

        /// <summary>Half the width of floor something of <paramref name="size"/> needs, whichever way it lies.</summary>
        public static float HalfWidth(Bounds size) => Mathf.Clamp(Mathf.Max(size.extents.x, size.extents.z), MinHalfWidth, MaxHalfWidth);

        /// <summary>Where the pivot goes for something of <paramref name="size"/> to stand on <paramref name="ground"/>, centred over it.</summary>
        public static Vector3 StandOn(Vector3 ground, Bounds size) =>
            ground + new Vector3(-size.center.x, 0.01f - size.min.y, -size.center.z);

        /// <summary>
        /// Where <paramref name="prefab"/> starts when it is flung <paramref name="outward"/> from <paramref name="from"/>, the slot
        /// or its place in the machine: touching neither machine nor floor, turned as <see cref="FlungTurn"/> has it, and at least
        /// <paramref name="height"/> over the floor.
        /// </summary>
        /// <param name="outward">The way the slot faces (<see cref="Outward"/>). Goods can stand behind the machine's middle.</param>
        public static Vector3 Flung(Item prefab, Transform machine, Vector3 from, Vector3 outward, float height = FlingHeight)
        {
            float reach = Reach(prefab);
            Vector3 start = BeforeFront(machine, from, outward, Mathf.Min(reach, FlingHeight) + Gap);
            start.y = Mathf.Max(from.y, machine.position.y + Mathf.Max(height, reach));
            return start;
        }

        /// <summary>
        /// How <paramref name="prefab"/> is turned as it is flung out: any way up, but one too long for that
        /// (<see cref="CanFling"/>) stands on its end, so that it fits between the machine and a wall across from it.
        /// </summary>
        public static Quaternion FlungTurn(Item prefab)
        {
            if (CanFling(prefab))
            {
                return Random.rotation;
            }

            Vector3 size = SizeOf(prefab, Quaternion.identity).size;
            Vector3 length = size.x > size.y && size.x > size.z ? Vector3.right : size.y > size.z ? Vector3.up : Vector3.forward;
            return Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Quaternion.FromToRotation(length, Vector3.up);
        }

        /// <summary>
        /// Whether <paramref name="prefab"/> can be flung out of a slot whichever way up it is. Something longer, such as a broom,
        /// would start in the machine or in a wall across from it.
        /// </summary>
        public static bool CanFling(Item prefab) => Reach(prefab) <= FlingHeight;

        /// <summary>The way the machine's slot faces.</summary>
        public static Vector3 Outward(Transform machine, Vector3 slot) =>
            machine.InverseTransformPoint(slot).z < 0f ? -machine.forward : machine.forward;

        /// <summary>
        /// How far the prefab reaches from its pivot, whichever way it is turned: its model, or its colliders, which can stick out of
        /// that (a flashlight's do, by 8 cm).
        /// </summary>
        private static float Reach(Item prefab)
        {
            Matrix4x4 toItem = ToItem(prefab, Quaternion.identity);
            Bounds? solid = null;
            foreach (Collider collider in prefab.GetComponentsInChildren<Collider>().Where(collider => !collider.isTrigger))
            {
                if (collider.TryGetLocalBounds(out Bounds local))
                {
                    Grow(ref solid, local, toItem * collider.transform.localToWorldMatrix);
                }
            }

            float model = Radius(SizeOf(prefab, Quaternion.identity));
            return solid.HasValue ? Mathf.Max(model, Radius(solid.Value)) : model;
        }

        private static float Radius(Bounds space) => space.center.magnitude + space.extents.magnitude;

        /// <summary><paramref name="from"/> moved out until <paramref name="distance"/> clear of the machine's front.</summary>
        private static Vector3 BeforeFront(Transform machine, Vector3 from, Vector3 outward, float distance)
        {
            float front = 0f;
            foreach (Collider solid in machine.GetComponentsInChildren<Collider>().Where(solid => !solid.isTrigger))
            {
                Bounds bounds = solid.bounds;
                float reach = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(outward.x), 0f, Mathf.Abs(outward.z)));
                front = Mathf.Max(front, Vector3.Dot(bounds.center - machine.position, outward) + reach);
            }

            float now = Vector3.Dot(from - machine.position, outward);
            return from + (outward * Mathf.Max(0f, front + distance - now));
        }

        /// <summary>The space the prefab's model takes about its pivot, turned <paramref name="rotation"/>.</summary>
        private static Bounds SizeOf(Item prefab, Quaternion rotation)
        {
            Matrix4x4 toItem = ToItem(prefab, rotation);
            Bounds? size = null;
            foreach (Renderer drawn in prefab.GetComponentsInChildren<Renderer>())
            {
                Grow(ref size, drawn.localBounds, toItem * drawn.transform.localToWorldMatrix);
            }

            return size ?? new Bounds(Vector3.zero, Vector3.one * 0.1f);
        }

        /// <summary>From where the prefab's parts are to about its pivot, at its size and turned <paramref name="rotation"/>.</summary>
        private static Matrix4x4 ToItem(Item prefab, Quaternion rotation) =>
            Matrix4x4.Rotate(rotation) * Matrix4x4.Scale(prefab.transform.localScale) * prefab.transform.worldToLocalMatrix;

        private static void Grow(ref Bounds? size, Bounds part, Matrix4x4 toItem)
        {
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                Vector3 point = toItem.MultiplyPoint3x4(part.center + Vector3.Scale(part.extents, corner));
                Bounds grown = size ?? new Bounds(point, Vector3.zero);
                grown.Encapsulate(point);
                size = grown;
            }
        }
    }
}
