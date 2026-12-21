#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using Unity.Collections;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// Server: what the physics engine may not do to something on a rope (Documents/architecture/systems/dragging.md,
    /// Pitfalls). It edits the contacts of dragged things only, just before the solver reads them:
    /// <list type="bullet">
    /// <item>An <b>item</b> lying flat meets the side face of every floor tile it slides onto, although the tiles are level.
    /// Those contacts are dropped for floors no higher than its underside (<see cref="SlideOver"/>).</item>
    /// <item>A <b>ragdoll</b>'s bones rub along walls and door frames without friction (<see cref="SlideAlong"/>), so one
    /// pulled at an angle slides round into the doorway instead of sticking to the wall beside it.</item>
    /// </list>
    /// Walls still stop both: only friction and level floors are taken away.
    /// </summary>
    internal static class DragContacts
    {
        /// <summary>A contact whose normal rises less than this pushes sideways: a wall or the side of a tile, not a floor.</summary>
        private const float SidewaysBelow = 0.5f;

        /// <summary>The floors each dragged item's collider may slide onto, by collider instance id.</summary>
        private static readonly Dictionary<int, HashSet<int>> LevelFloors = new();

        /// <summary>The dragged ragdolls' bones, by collider instance id.</summary>
        private static readonly HashSet<int> Bones = new();

        private static bool Listening;

        /// <summary>
        /// From now until <see cref="Release"/>, <paramref name="collider"/> isn't stopped sideways by anything in
        /// <paramref name="floors"/>. The caller keeps that set up to date, from <c>FixedUpdate</c> only.
        /// </summary>
        public static void SlideOver(Collider collider, HashSet<int> floors)
        {
            LevelFloors[collider.GetInstanceID()] = floors;
            Listen(collider);
        }

        /// <summary>From now until <see cref="Release"/>, <paramref name="bone"/> slides along what it touches sideways.</summary>
        public static void SlideAlong(Collider bone)
        {
            Bones.Add(bone.GetInstanceID());
            Listen(bone);
        }

        /// <summary>Gives <paramref name="collider"/> its ordinary contacts back.</summary>
        public static void Release(Collider collider)
        {
            if (ReferenceEquals(collider, null))
            {
                return;
            }

            LevelFloors.Remove(collider.GetInstanceID());
            Bones.Remove(collider.GetInstanceID());
            if (collider != null)
            {
                collider.hasModifiableContacts = false;
            }

            if (Listening && LevelFloors.Count == 0 && Bones.Count == 0)
            {
                Physics.ContactModifyEvent -= Modify;
                Listening = false;
            }
        }

        /// <summary>Whether a contact with this normal pushes sideways rather than carries weight.</summary>
        public static bool IsSideways(Vector3 normal) => Mathf.Abs(normal.y) < SidewaysBelow;

        private static void Listen(Collider collider)
        {
            collider.hasModifiableContacts = true;
            if (!Listening)
            {
                Physics.ContactModifyEvent += Modify;
                Listening = true;
            }
        }

        /// <summary>
        /// Runs on physics worker threads while the main thread waits in the simulation step, so it only reads the sets and
        /// touches no Unity object.
        /// </summary>
        private static void Modify(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs)
        {
            for (int i = 0; i < pairs.Length; i++)
            {
                ModifiableContactPair pair = pairs[i];
                int first = pair.colliderInstanceID;
                int second = pair.otherColliderInstanceID;
                bool levelFloor = (LevelFloors.TryGetValue(first, out HashSet<int> floors) && floors.Contains(second))
                    || (LevelFloors.TryGetValue(second, out floors) && floors.Contains(first));
                // Bone on bone is the body's own joints and limbs: left alone.
                bool rubbingBone = Bones.Contains(first) != Bones.Contains(second);
                if (!levelFloor && !rubbingBone)
                {
                    continue;
                }

                for (int contact = 0; contact < pair.contactCount; contact++)
                {
                    if (!IsSideways(pair.GetNormal(contact)))
                    {
                        continue;
                    }

                    if (levelFloor)
                    {
                        pair.IgnoreContact(contact);
                    }
                    else
                    {
                        pair.SetStaticFriction(contact, 0f);
                        pair.SetDynamicFriction(contact, 0f);
                    }
                }
            }
        }

        [SessionReset(StateScope.Domain)]
        private static int Reset()
        {
            Physics.ContactModifyEvent -= Modify;
            Listening = false;
            LevelFloors.Clear();
            Bones.Clear();
            return 0;
        }
    }
}
