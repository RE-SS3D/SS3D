using System.Linq;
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
        /// Where <paramref name="prefab"/> starts when it is flung out of the slot: touching neither machine nor floor, whichever way
        /// up it is, and at least <paramref name="height"/> over the floor.
        /// </summary>
        public static Vector3 Flung(Item prefab, Transform machine, Vector3 slot, float height = FlingHeight)
        {
            float reach = Mathf.Min(Reach(prefab), FlingHeight);
            Vector3 start = BeforeFront(machine, slot, Outward(machine, slot), reach + Gap);
            start.y = Mathf.Max(slot.y, machine.position.y + Mathf.Max(height, reach));
            return start;
        }

        /// <summary>
        /// Whether <paramref name="prefab"/> can be flung out of a slot whichever way up it is. Something longer, such as a broom,
        /// would start in the machine or in a wall across from it.
        /// </summary>
        public static bool CanFling(Item prefab) => Reach(prefab) <= FlingHeight;

        /// <summary>The way the machine's slot faces.</summary>
        public static Vector3 Outward(Transform machine, Vector3 slot) =>
            machine.InverseTransformPoint(slot).z < 0f ? -machine.forward : machine.forward;

        /// <summary>How far the prefab's model reaches from its pivot, whichever way it is turned.</summary>
        private static float Reach(Item prefab)
        {
            Bounds size = SizeOf(prefab, Quaternion.identity);
            return size.center.magnitude + size.extents.magnitude;
        }

        /// <summary>The slot moved out until <paramref name="distance"/> clear of the machine's front.</summary>
        private static Vector3 BeforeFront(Transform machine, Vector3 slot, Vector3 outward, float distance)
        {
            float front = 0f;
            foreach (Collider solid in machine.GetComponentsInChildren<Collider>().Where(solid => !solid.isTrigger))
            {
                Bounds bounds = solid.bounds;
                float reach = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(outward.x), 0f, Mathf.Abs(outward.z)));
                front = Mathf.Max(front, Vector3.Dot(bounds.center - machine.position, outward) + reach);
            }

            float now = Vector3.Dot(slot - machine.position, outward);
            return slot + (outward * Mathf.Max(0f, front + distance - now));
        }

        /// <summary>The space the prefab's model takes about its pivot, turned <paramref name="rotation"/>.</summary>
        private static Bounds SizeOf(Item prefab, Quaternion rotation)
        {
            Matrix4x4 turned = Matrix4x4.Rotate(rotation) * Matrix4x4.Scale(prefab.transform.localScale) * prefab.transform.worldToLocalMatrix;
            Bounds? size = null;
            foreach (Renderer drawn in prefab.GetComponentsInChildren<Renderer>())
            {
                Matrix4x4 toItem = turned * drawn.transform.localToWorldMatrix;
                Bounds local = drawn.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                    Vector3 point = toItem.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, corner));
                    Bounds grown = size ?? new Bounds(point, Vector3.zero);
                    grown.Encapsulate(point);
                    size = grown;
                }
            }

            return size ?? new Bounds(Vector3.zero, Vector3.one * 0.1f);
        }
    }
}
