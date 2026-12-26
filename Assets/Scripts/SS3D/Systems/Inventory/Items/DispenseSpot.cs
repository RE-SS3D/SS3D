using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Where a machine puts goods nobody took in hand. They stand on the floor before its slot, clear of its front (a slot may be
    /// a hole in it, half a metre up) and of what stands there already; or they start in the open before it, to be flung.
    /// </summary>
    public static class DispenseSpot
    {
        // Metres to each side of the machine's middle that goods may reach, so they stay on its own tile.
        private const float SideReach = 0.48f;
        private const float Gap = 0.04f;
        private const int Rows = 4;
        private const float MaxHalfWidth = 0.4f;

        // The height above the floor that has to be clear: over the floor itself, up to a tall bottle's neck.
        private const float ClearFrom = 0.04f;
        private const float ClearTo = 0.35f;

        // How high a flung item starts at least: over the floor whichever way up it is.
        private const float FlingHeight = 0.6f;

        /// <summary>
        /// Where <paramref name="prefab"/> stands at rest, turned <paramref name="yawDegrees"/>, before <paramref name="machine"/>'s
        /// slot: the nearest clear spot, or right before the slot when there is none.
        /// </summary>
        public static Vector3 Standing(Item prefab, Transform machine, Vector3 slot, float yawDegrees)
        {
            Bounds size = SizeOf(prefab, ItemPlacement.WorldRotation(prefab, yawDegrees));
            float half = Mathf.Clamp(Mathf.Max(size.extents.x, size.extents.z), 0.03f, MaxHalfWidth);
            float step = (2f * half) + Gap;
            Vector3 outward = Outward(machine, slot);
            Vector3 side = Vector3.Cross(Vector3.up, outward);
            Vector3 first = BeforeFront(machine, slot, outward, half + Gap);
            first.y = machine.position.y + 0.01f - size.min.y;
            float slotSide = Vector3.Dot(first - machine.position, side);
            int columns = Mathf.CeilToInt(2f * SideReach / step);
            for (int row = 0; row < Rows; row++)
            {
                for (int i = 0; i <= 2 * columns; i++)
                {
                    // Before the slot, then one step to each side, then two.
                    int column = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1);
                    Vector3 spot = first + (((outward * row) + (side * column)) * step);
                    bool onTile = column == 0 || Mathf.Abs(slotSide + (column * step)) + half <= SideReach;
                    if (onTile && IsClear(spot, half, machine))
                    {
                        return spot;
                    }
                }
            }

            return first;
        }

        /// <summary>Where <paramref name="prefab"/> starts when it is flung out of the slot: touching neither machine nor floor, whichever way up it is.</summary>
        public static Vector3 Flung(Item prefab, Transform machine, Vector3 slot)
        {
            Bounds size = SizeOf(prefab, Quaternion.identity);
            float reach = Mathf.Min(size.center.magnitude + size.extents.magnitude, FlingHeight);
            Vector3 start = BeforeFront(machine, slot, Outward(machine, slot), reach + Gap);
            start.y = Mathf.Max(slot.y, machine.position.y + FlingHeight);
            return start;
        }

        private static Vector3 Outward(Transform machine, Vector3 slot) =>
            machine.InverseTransformPoint(slot).z < 0f ? -machine.forward : machine.forward;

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

        private static bool IsClear(Vector3 spot, float half, Transform machine)
        {
            Vector3 centre = new(spot.x, machine.position.y + ((ClearFrom + ClearTo) * 0.5f), spot.z);
            Vector3 extents = new(half, (ClearTo - ClearFrom) * 0.5f, half);
            return !Physics.CheckBox(centre, extents, Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore);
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
