using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// An opening airlock's leaves as a remote owner saw them (<see cref="BodyStepHolds"/>): a box over the doorway, solid for
    /// a body's step while the input's seen tick is before the door opened or less than <see cref="AirlockApproachLead.LeavesClearSeconds"/>
    /// after it. Built on every peer from the door's Lintel, so no prefab carries it. Registered from the open until the close.
    /// </summary>
    public sealed class AirlockLeafHold : IBodyStepHold
    {
        /// <summary>How far from the door's centre a body's step looks at it (metres): a double door's half width and a run's tick.</summary>
        private const float Reach = 2.5f;

        private static readonly Dictionary<AirLockOpener, AirlockLeafHold> ByDoor = new();

        private readonly AirLockOpener _door;
        private readonly BoxCollider _box;

        private AirlockLeafHold(AirLockOpener door, BoxCollider box)
        {
            _door = door;
            _box = box;
        }

        /// <summary>Every peer, as the door's open state changes: it holds from the open until the close.</summary>
        public static void Note(AirLockOpener door, bool open)
        {
            if (!ByDoor.TryGetValue(door, out AirlockLeafHold hold))
            {
                if (!open)
                {
                    return;
                }

                hold = new AirlockLeafHold(door, BuildBox(door));
                ByDoor[door] = hold;
            }

            if (open && hold._box != null)
            {
                BodyStepHolds.Register(hold);
            }
            else
            {
                BodyStepHolds.Unregister(hold);
            }
        }

        public bool Begin(Vector3 position, uint seenTick)
        {
            if (_door == null || _box == null)
            {
                BodyStepHolds.Unregister(this);
                ByDoor.Remove(_door);
                return false;
            }

            Vector3 offset = _door.transform.position - position;
            if (new Vector2(offset.x, offset.z).sqrMagnitude > Reach * Reach || !Blocked(_door.OpenedTick, seenTick, (float)_door.TimeManager.TickDelta))
            {
                return false;
            }

            // A body whose centre is already in the doorway is left alone: pushed out of a box around it, it would jump. One
            // pressed against the leaves stands a radius off the box, outside it.
            Vector3 local = _box.transform.InverseTransformPoint(position) - _box.center;
            Vector3 half = _box.size * 0.5f;
            if (Mathf.Abs(local.x) < half.x && Mathf.Abs(local.z) < half.z)
            {
                return false;
            }

            _box.enabled = true;
            return true;
        }

        public void End()
        {
            if (_box != null)
            {
                _box.enabled = false;
            }
        }

        /// <summary>Whether the leaves still blocked a body for an owner that had seen up to <paramref name="seenTick"/>. Pure, for tests.</summary>
        public static bool Blocked(uint openedTick, uint seenTick, float tickDelta)
        {
            if (seenTick < openedTick)
            {
                return true;
            }

            return (seenTick - openedTick) * tickDelta < AirlockApproachLead.LeavesClearSeconds;
        }

        /// <summary>A disabled box filling the doorway under the Lintel, on the leaves' layer; null on a door without a Lintel.</summary>
        private static BoxCollider BuildBox(AirLockOpener door)
        {
            BoxCollider lintel = null;
            Collider leaf = null;
            foreach (Collider c in door.GetComponentsInChildren<Collider>(true))
            {
                if (c.name == "Lintel" && c is BoxCollider box)
                {
                    lintel = box;
                }
                else if (c.name == "LeftDoor")
                {
                    leaf = c;
                }
            }

            if (lintel == null)
            {
                return null;
            }

            GameObject holder = new("LeafHold") { layer = leaf != null ? leaf.gameObject.layer : lintel.gameObject.layer };
            holder.transform.SetParent(lintel.transform, false);
            BoxCollider hold = holder.AddComponent<BoxCollider>();
            float bottom = lintel.center.y - lintel.size.y * 0.5f;
            hold.center = new Vector3(lintel.center.x, bottom * 0.5f, lintel.center.z);
            hold.size = new Vector3(lintel.size.x, bottom, lintel.size.z);
            hold.enabled = false;
            return hold;
        }
    }
}
