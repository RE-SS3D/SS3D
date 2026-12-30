using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities;
using SS3D.Systems.Screens;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Finds open floor for an MPPM walk on the station (mppm:body-timeline, mppm:server-walking): the server has the whole
    /// map, so it picks a spot near a body with a clear straight line along the way the walker's W key goes.
    /// </summary>
    public static class WalkLineFinder
    {
        /// <summary>How far the walker's line keeps from any other body (metres).</summary>
        private const float BodyClearance = 1.5f;
        /// <summary>How far from where it stands the walker looks for that line (metres).</summary>
        public const float SearchRadius = 20f;

        /// <summary>
        /// A floor spot at least a metre from the body where a straight line of <paramref name="clearDistance"/> along the
        /// walker's W key (<paramref name="keyYaw"/>) has nothing in the way and floor all along it, searched in rings out to <see cref="SearchRadius"/>.
        /// </summary>
        public static bool TryFindWalk(Entity own, float keyYaw, float clearDistance, out Vector3 spot, out float yaw, out string rejected)
        {
            int noFloor = 0, standing = 0, line = 0, floorAlong = 0, bodies = 0;
            CharacterController controller = own.GetComponent<CharacterController>();
            Vector3 from = own.transform.position;
            for (float radius = 1f; radius <= SearchRadius; radius += 1f)
            {
                int steps = Mathf.CeilToInt(radius * 4f);
                for (int i = 0; i < steps; i++)
                {
                    float angle = i * Mathf.PI * 2f / steps;
                    Vector3 candidate = from + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                    if (!TryFloor(candidate, from.y, out spot))
                    {
                        noFloor++;
                        continue;
                    }

                    if (Blocked(own, controller, spot, Vector3.zero, 0f))
                    {
                        standing++;
                        continue;
                    }

                    yaw = keyYaw;
                    Vector3 direction = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                    if (Blocked(own, controller, spot, direction, clearDistance))
                    {
                        line++;
                    }
                    else if (!FloorAlong(spot, direction, clearDistance))
                    {
                        floorAlong++;
                    }
                    else if (!ClearOfOtherBodies(own, spot, direction, clearDistance))
                    {
                        bodies++;
                    }
                    else
                    {
                        rejected = null;
                        return true;
                    }
                }
            }

            spot = default;
            yaw = 0f;
            rejected = $"no floor {noFloor}, no room to stand {standing}, line blocked {line}, floor gap {floorAlong}, near a body {bodies}";
            return false;
        }

        /// <summary>
        /// Whether a body can stand at <paramref name="feet"/> and walk <paramref name="distance"/> along
        /// <paramref name="direction"/> with nothing in the way and level floor all along (mppm:airlock-approach).
        /// </summary>
        public static bool LineOpen(Entity own, Vector3 feet, Vector3 direction, float distance)
        {
            if (!TryFloor(feet, feet.y, out Vector3 floor))
            {
                return false;
            }

            CharacterController controller = own.GetComponent<CharacterController>();
            return !Blocked(own, controller, floor, direction, distance) && FloorAlong(floor, direction, distance);
        }

        /// <summary>The world yaw the W key walks along: the camera's forward, flat (degrees, 0 to 360).</summary>
        public static float KeyYaw()
        {
            Actor camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            Vector3 forward = camera != null ? Vector3.Cross(camera.Right, Vector3.up).normalized : Vector3.forward;
            return Quaternion.LookRotation(forward).eulerAngles.y;
        }

        /// <summary>The one or two movement keys whose way is nearest <paramref name="to"/>, as the camera stands now.</summary>
        public static Key[] KeysFor(Vector3 to)
        {
            float angle = Mathf.DeltaAngle(KeyYaw(), Quaternion.LookRotation(to).eulerAngles.y);
            return ((Mathf.RoundToInt(angle / 45f) + 8) % 8) switch
            {
                0 => new[] { Key.W },
                1 => new[] { Key.W, Key.D },
                2 => new[] { Key.D },
                3 => new[] { Key.S, Key.D },
                4 => new[] { Key.S },
                5 => new[] { Key.S, Key.A },
                6 => new[] { Key.A },
                _ => new[] { Key.W, Key.A },
            };
        }

        /// <summary>
        /// The floor under <paramref name="point"/> within a metre of <paramref name="height"/>: the body's own height can sit
        /// a little off the deck (a server copy mid-step), so the ray starts well above it.
        /// </summary>
        private static bool TryFloor(Vector3 point, float height, out Vector3 floor)
        {
            floor = default;
            // Not a body's head: the walker may stand on the line it is asked about.
            int mask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Characters", "BodyParts");
            if (!Physics.Raycast(new Vector3(point.x, height + 1.5f, point.z), Vector3.down, out RaycastHit hit, 2.5f,
                    mask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            floor = hit.point;
            return Mathf.Abs(floor.y - height) < 1f;
        }

        private static bool FloorAlong(Vector3 spot, Vector3 direction, float clearDistance)
        {
            for (float d = 0.5f; d <= clearDistance; d += 0.5f)
            {
                if (!TryFloor(spot + direction * d, spot.y, out Vector3 floor) || Mathf.Abs(floor.y - spot.y) > 0.05f)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Whether the body's capsule, standing at <paramref name="feet"/> and raised clear of the floor, touches anything but
        /// itself there or on the way <paramref name="distance"/> along <paramref name="direction"/>.
        /// </summary>
        private static bool Blocked(Entity own, CharacterController controller, Vector3 feet, Vector3 direction, float distance)
        {
            float radius = controller.radius + 0.1f;
            Vector3 bottom = feet + Vector3.up * (radius + 0.25f);
            Vector3 top = feet + Vector3.up * Mathf.Max(radius + 0.25f, controller.height - radius);
            int mask = CollidesWith(own.gameObject.layer);
            Collider[] overlaps = Physics.OverlapCapsule(bottom, top, radius, mask, QueryTriggerInteraction.Ignore);
            if (overlaps.Any(c => !c.transform.IsChildOf(own.transform)))
            {
                return true;
            }

            return distance > 0f && Physics.CapsuleCastAll(bottom, top, radius, direction, distance, mask, QueryTriggerInteraction.Ignore)
                .Any(hit => !hit.collider.transform.IsChildOf(own.transform));
        }

        /// <summary>
        /// Whether the line keeps <see cref="BodyClearance"/> from every other body: a remote body's colliders on a client
        /// don't always answer a physics query, but its bones still stop a walk.
        /// </summary>
        private static bool ClearOfOtherBodies(Entity own, Vector3 spot, Vector3 direction, float clearDistance)
        {
            foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (player == null || player == own)
                {
                    continue;
                }

                Vector3 offset = Flat(player.transform.position - spot);
                float along = Mathf.Clamp(Vector3.Dot(offset, direction), 0f, clearDistance);
                if ((offset - direction * along).magnitude < BodyClearance)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The layers a body on <paramref name="layer"/> collides with: what can stop its CharacterController.</summary>
        private static int CollidesWith(int layer)
        {
            int mask = 0;
            for (int other = 0; other < 32; other++)
            {
                if (!Physics.GetIgnoreLayerCollision(layer, other))
                {
                    mask |= 1 << other;
                }
            }

            return mask;
        }

        /// <summary>What lies just ahead of a walker that has stopped: for the log of a red run.</summary>
        public static string Ahead(Entity own, Vector3 direction)
        {
            CharacterController controller = own.GetComponent<CharacterController>();
            Vector3 feet = own.transform.position;
            Vector3 bottom = feet + Vector3.up * (controller.radius + 0.05f);
            Vector3 top = feet + Vector3.up * (controller.height - controller.radius);
            return string.Join(", ", Physics.CapsuleCastAll(bottom, top, controller.radius, direction, 1f, CollidesWith(own.gameObject.layer), QueryTriggerInteraction.Ignore)
                .Where(hit => !hit.collider.transform.IsChildOf(own.transform))
                .Select(hit => $"{hit.collider.name} (layer {LayerMask.LayerToName(hit.collider.gameObject.layer)}) at {hit.distance:F2} m"));
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
