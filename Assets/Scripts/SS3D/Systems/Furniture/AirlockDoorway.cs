using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Humanoid.Driving;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>What a closing airlock does about what lies in its doorway.</summary>
    public enum DoorwayClose : byte
    {
        /// <summary>Nothing in the way, or safeties off and only furniture there: it shuts.</summary>
        Close = 0,

        /// <summary>Safeties on and something in the way: it waits for the doorway to clear (/tg/ <c>safe</c>).</summary>
        Wait = 1,

        /// <summary>Safeties off and a body in the way: it shuts and crushes them (/tg/ <c>crush</c>).</summary>
        Crush = 2,
    }

    /// <summary>
    /// The airlock's closing rules, after /tg/'s <c>door/close</c>: with safeties on, any body (alive or dead) or piece of
    /// furniture in the doorway holds it open; with the safety wire cut it shuts anyway and crushes whoever is there.
    /// Plain C#, so tests can drive it without a scene.
    /// </summary>
    public static class AirlockCloseRules
    {
        /// <summary>/tg/ DOOR_CRUSH_DAMAGE: brute to the chest of each body a door closes on.</summary>
        public const float CrushBrute = 20f;

        /// <summary>
        /// How long a crushed body stays down: SS14's crush stun (2 s door stun + 0.4 s reopening). /tg/ paralyses for
        /// 10 s, which played too long on a ragdoll (owner, 2026-12-08).
        /// </summary>
        public const float CrushKnockdownSeconds = 2.4f;

        /// <summary>
        /// Seconds an opened door waits to shut with the timer wire pulsed fast. /tg/ is 1.5 s against 8; this keeps its
        /// ratio against the 4 s a proximity door waits once its doorway is empty.
        /// </summary>
        public const float FastCloseSeconds = 1f;

        public static DoorwayClose Decide(bool safetiesOn, bool bodyInDoorway, bool objectInDoorway)
        {
            if (!bodyInDoorway && !objectInDoorway)
            {
                return DoorwayClose.Close;
            }

            if (safetiesOn)
            {
                return DoorwayClose.Wait;
            }

            return bodyInDoorway ? DoorwayClose.Crush : DoorwayClose.Close;
        }

        /// <summary>How long an opened door waits before it shuts: its own delay, or the fast one if that is shorter.</summary>
        public static float CloseDelay(float normalSeconds, bool fast) => fast ? Mathf.Min(normalSeconds, FastCloseSeconds) : normalSeconds;
    }

    /// <summary>
    /// What lies where an airlock's closed panels would be: bodies (players standing there, and any body lying there,
    /// dead or alive, dragged or not) and draggable furniture (lockers, crates), and any <see cref="AirlockDoorwayBlocker"/> (a carp). Ghosts have no footprint (observer.md §3).
    /// Server-side; the door asks before every close.
    /// </summary>
    public sealed class AirlockDoorway
    {
        /// <summary>Reach past the door volume: the volume spans the panels' depth, so this covers a body's own width.</summary>
        private const float BodyMargin = 0.1f;

        /// <summary>How far inside that reach the leaves themselves are.</summary>
        private const float LeafInset = 0.2f;

        /// <summary>Sample slightly above the feet so the point sits near the door volume centreline.</summary>
        private const float SampleHeight = 0.5f;

        private readonly List<Entity> _bodies = new();
        private readonly List<BodyDraggable> _remains = new();

        /// <summary>The bodies found by the last <see cref="Scan"/>.</summary>
        public IReadOnlyList<Entity> Bodies => _bodies;

        /// <summary>The skeletons found by the last <see cref="Scan"/>: bodies that are nobody, so never crushed.</summary>
        public IReadOnlyList<BodyDraggable> Remains => _remains;

        /// <summary>Furniture or a skeleton lay in the doorway at the last <see cref="Scan"/>.</summary>
        public bool HasObject { get; private set; }

        /// <summary>Finds what lies in <paramref name="volume"/>'s doorway and decides what a close does about it.</summary>
        public DoorwayClose Scan(Collider volume, bool safetiesOn)
        {
            _bodies.Clear();
            _remains.Clear();
            HasObject = false;
            if (volume == null)
            {
                return DoorwayClose.Close;
            }

            if (SubSystems.TryGet(out EntitySubSystem entities))
            {
                IReadOnlyList<Entity> players = entities.SpawnedPlayers;
                for (int i = 0; i < players.Count; i++)
                {
                    Entity entity = players[i];
                    if (entity is Human && IsIn(volume, entity.transform))
                    {
                        AddBody(entity);
                    }
                }
            }

            IReadOnlyList<BodyDraggable> bodies = SceneRegistry<BodyDraggable>.All;
            for (int i = 0; i < bodies.Count; i++)
            {
                BodyDraggable body = bodies[i];
                if (body == null || !Contains(volume, body.FootprintPosition))
                {
                    continue;
                }

                // A skeleton is nobody to crush: it lies in the way as an object does.
                if (body.TryGetComponent(out Entity entity))
                {
                    AddBody(entity);
                }
                else if (!StowRegistry.IsHidden(body.gameObject))
                {
                    _remains.Add(body);
                    HasObject = true;
                }
            }

            IReadOnlyList<Draggable> furniture = SceneRegistry<Draggable>.All;
            for (int i = 0; i < furniture.Count && !HasObject; i++)
            {
                HasObject = furniture[i] != null && Contains(volume, furniture[i].FootprintPosition)
                    && !(furniture[i].TryGetComponent(out FurnitureParcel piece) && piece.Stowed);
            }

            IReadOnlyList<AirlockDoorwayBlocker> blockers = SceneRegistry<AirlockDoorwayBlocker>.All;
            for (int i = 0; i < blockers.Count && !HasObject; i++)
            {
                // A blocker may hover (a carp at chest height): test its footprint on the door's floor.
                Vector3 position = blockers[i] != null ? blockers[i].transform.position : default;
                HasObject = blockers[i] != null && Contains(volume, new Vector3(position.x, volume.bounds.min.y, position.z));
            }

            return AirlockCloseRules.Decide(safetiesOn, _bodies.Count > 0, HasObject);
        }

        /// <summary>
        /// /tg/ <c>crush</c>: each body in the doorway takes <see cref="AirlockCloseRules.CrushBrute"/> to the chest (a
        /// conscious one screams from the hit) and a living one goes down for <see cref="AirlockCloseRules.CrushKnockdownSeconds"/>.
        /// Adds each crushed body's inventory to <paramref name="held"/>, so its presence doesn't open the door again.
        /// </summary>
        public void ServerCrush(NetworkObject door, Vector3 doorPosition, HashSet<HumanInventory> held)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            SubSystems.TryGet(out ActionMessageSubSystem messages);
            for (int i = 0; i < _bodies.Count; i++)
            {
                Entity victim = _bodies[i];
                if (victim == null)
                {
                    continue;
                }

                HumanHealthController health = victim.GetComponentInChildren<HumanHealthController>();
                if (health != null)
                {
                    health.ApplyDamage(BodyZone.Chest, AirlockCloseRules.CrushBrute, 0f, HitSide.Center, BruteType.Blunt);
                }

                Ragdoll ragdoll = victim.GetComponentInChildren<Ragdoll>();
                if (ragdoll != null && ragdoll.Presentation != BodyPresentationState.Dead)
                {
                    ragdoll.ServerKnockdownAtLeast(AirlockCloseRules.CrushKnockdownSeconds, doorPosition);
                }

                if (victim.TryGetHumanInventory(out HumanInventory inventory))
                {
                    held.Add(inventory);
                }

                if (messages != null && victim.NetworkObject != null)
                {
                    messages.Narrate(ActionMessageKeys.CrushedBy, victim.NetworkObject, door, null, ActionVisibility.Public);
                    messages.Narrate(ActionMessageKeys.CrushFelt, null, victim.NetworkObject, null, ActionVisibility.TargetOnly);
                }
            }
        }

        /// <summary>A body stands in the doorway, or what it rides does: its root is then the vehicle's centre, and it stands behind that.</summary>
        private static bool IsIn(Collider volume, Transform body) =>
            Contains(volume, body.position, VehicleStep.ExtraRadius(body.gameObject))
            || (SeatRegistry.TryGetVehicle(body.gameObject, out IVehicle vehicle)
                && (Contains(volume, body.position + (body.rotation * vehicle.RiderOffset)) || HasNoseIn(volume, body.position, body.rotation, vehicle.Profile.Corners)));

        /// <summary>Whether one of a vehicle's front <paramref name="corners"/> is where the leaves shut: it reaches in further than its circle.</summary>
        public static bool HasNoseIn(Collider volume, Vector3 position, Quaternion rotation, Vector2 corners) =>
            Contains(volume, position + (rotation * new Vector3(-corners.x, 0f, corners.y)), -LeafInset)
            || Contains(volume, position + (rotation * new Vector3(corners.x, 0f, corners.y)), -LeafInset);

        private void AddBody(Entity entity)
        {
            // Somebody in a disposal pipe is under the floor; one in a locker is as wide as the locker.
            if (entity != null && !_bodies.Contains(entity) && !StowRegistry.IsHidden(entity.gameObject))
            {
                _bodies.Add(entity);
            }
        }

        /// <summary>Whether a footprint point, <paramref name="extra"/> metres wider than a body, lies where the closed panels would be.</summary>
        public static bool Contains(Collider volume, Vector3 footprint, float extra = 0f)
        {
            float margin = BodyMargin + extra;
            Vector3 point = footprint + (Vector3.up * SampleHeight);
            if (volume is BoxCollider box)
            {
                Vector3 local = box.transform.InverseTransformPoint(point) - box.center;
                Vector3 half = box.size * 0.5f;
                return Mathf.Abs(local.x) <= half.x + margin
                    && Mathf.Abs(local.y) <= half.y + margin
                    && Mathf.Abs(local.z) <= half.z + margin;
            }

            Vector3 closest = volume.ClosestPoint(point);
            return (closest - point).sqrMagnitude <= margin * margin;
        }
    }
}
