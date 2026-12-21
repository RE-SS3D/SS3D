#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// An opening doorway as a remote owner saw it (<see cref="BodyStepHolds"/>): a box over the doorway, solid for a body's
    /// step while the input's seen tick is before the door opened or less than its clear time after it. An airlock clears
    /// once its leaves have slid apart (<see cref="AirlockApproachLead.LeavesClearSeconds"/>); a firelock at once, as its
    /// blocker drops. Built on every peer from the door's own colliders, so no prefab carries it. Registered from the open
    /// until the close.
    /// </summary>
    public sealed class DoorwayHold : IBodyStepHold
    {
        /// <summary>How far from the door's centre a body's step looks at it (metres): a double door's half width and a run's tick.</summary>
        private const float Reach = 2.5f;

        private static readonly Dictionary<NetworkBehaviour, DoorwayHold> ByDoor = new();

        private readonly NetworkBehaviour _door;
        private readonly BoxCollider _box;
        private readonly Func<uint> _openedTick;
        private readonly float _clearSeconds;

        private DoorwayHold(NetworkBehaviour door, BoxCollider box, Func<uint> openedTick, float clearSeconds)
        {
            _door = door;
            _box = box;
            _openedTick = openedTick;
            _clearSeconds = clearSeconds;
        }

        /// <summary>Every peer, as an airlock's open state changes: it holds from the open until the close.</summary>
        public static void Note(AirLockOpener door, bool open) =>
            Note(door, open, () => door.OpenedTick, AirlockApproachLead.LeavesClearSeconds, () => BuildUnderLintel(door));

        /// <summary>
        /// Every peer, as a door's open state changes. <paramref name="build"/> makes its disabled box on the first open, or
        /// null for a door that has none to hold.
        /// </summary>
        public static void Note(NetworkBehaviour door, bool open, Func<uint> openedTick, float clearSeconds, Func<BoxCollider> build)
        {
            if (!ByDoor.TryGetValue(door, out DoorwayHold hold))
            {
                if (!open)
                {
                    return;
                }

                hold = new DoorwayHold(door, build(), openedTick, clearSeconds);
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
            if (new Vector2(offset.x, offset.z).sqrMagnitude > Reach * Reach
                || !Blocked(_openedTick(), seenTick, (float)_door.TimeManager.TickDelta, _clearSeconds))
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

        /// <summary>Whether the doorway still blocked a body for an owner that had seen up to <paramref name="seenTick"/>. Pure, for tests.</summary>
        public static bool Blocked(uint openedTick, uint seenTick, float tickDelta, float clearSeconds)
        {
            if (seenTick < openedTick)
            {
                return true;
            }

            return (seenTick - openedTick) * tickDelta < clearSeconds;
        }

        /// <summary>A disabled box under <paramref name="parent"/>, posed like <paramref name="pose"/> if given, on <paramref name="layer"/>.</summary>
        public static BoxCollider BuildBox(Transform parent, Vector3 center, Vector3 size, int layer, Transform pose = null)
        {
            GameObject holder = new("DoorwayHold") { layer = layer };
            holder.transform.SetParent(parent, false);
            if (pose != null)
            {
                holder.transform.SetLocalPositionAndRotation(pose.localPosition, pose.localRotation);
                holder.transform.localScale = pose.localScale;
            }

            BoxCollider hold = holder.AddComponent<BoxCollider>();
            hold.center = center;
            hold.size = size;
            hold.enabled = false;
            return hold;
        }

        /// <summary>An airlock's doorway under its Lintel, on the leaves' layer; null on a door without a Lintel.</summary>
        private static BoxCollider BuildUnderLintel(AirLockOpener door)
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

            float bottom = lintel.center.y - lintel.size.y * 0.5f;
            return BuildBox(lintel.transform, new Vector3(lintel.center.x, bottom * 0.5f, lintel.center.z),
                new Vector3(lintel.size.x, bottom, lintel.size.z), leaf != null ? leaf.gameObject.layer : lintel.gameObject.layer);
        }
    }
}
