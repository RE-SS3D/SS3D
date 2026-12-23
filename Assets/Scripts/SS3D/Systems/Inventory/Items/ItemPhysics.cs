using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Server: an item's physics, derived in one place (contributor-scale debt D-20 and D-21). A loose item with no hold is
    /// physical; a stored or piped one, or one a hold keeps in place, is kinematic. Nothing re-asserts that each frame: the
    /// holds are named flags (<see cref="ItemHolds"/>), set and let go by their owners through <see cref="Item.ServerSetHold"/>.
    /// Loose items also keep to the station and follow floor support for gravity.
    /// </summary>
    internal sealed class ItemPhysics
    {
        /// <summary>
        /// How often a loose server-simulated item re-checks floor support to decide whether it should fall. Items rest for
        /// long stretches, so this does not need to run per frame.
        /// </summary>
        private const float SupportCheckInterval = 0.25f;

        private float _nextSupportCheckTime;

        /// <summary>The item's bodies, gathered anew at each launch; null until its first.</summary>
        private List<Rigidbody> _bodies;

        public ItemHolds Holds { get; private set; }

        /// <summary>Gravity only over floor support, as for ragdolls; unknown support (no map yet) leaves it alone.</summary>
        public static bool? UseGravityForSupport(HumanoidSupportState support) => support switch
        {
            HumanoidSupportState.Supported => true,
            HumanoidSupportState.Unsupported => false,
            _ => null,
        };

        /// <summary>Kinematic, its motion cleared while it was live (setting velocity on a kinematic body warns).</summary>
        public static void Stop(Rigidbody body)
        {
            if (body == null)
            {
                return;
            }

            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            body.isKinematic = true;
        }

        /// <summary>Sets or lets go of <paramref name="hold"/>; true when the holds changed.</summary>
        public bool SetHold(ItemHolds hold, bool held)
        {
            ItemHolds next = held ? Holds | hold : Holds & ~hold;
            if (next == Holds)
            {
                return false;
            }

            Holds = next;
            return true;
        }

        /// <summary>Physical when nothing holds the item, kinematic otherwise.</summary>
        public void Apply(Item item, Rigidbody body, bool stored)
        {
            if (body == null)
            {
                return;
            }

            if (stored || Holds != ItemHolds.None)
            {
                Stop(body);
                return;
            }

            body.isKinematic = false;
            // Take effect on the first physics step, before the item can start falling through deep space; the throttled
            // check keeps it current afterwards.
            ApplySupportGravity(item, body);
            _nextSupportCheckTime = Time.time + SupportCheckInterval;
        }

        /// <summary>Sends a loose item flying; false when a hold keeps it.</summary>
        public bool Launch(Item item, Rigidbody body, Vector3 velocity, Vector3 spin, bool continuous)
        {
            if (body == null || Holds != ItemHolds.None)
            {
                return false;
            }

            if (body.isKinematic)
            {
                // Authored kinematic (an organ) until it is loose and launched.
                Apply(item, body, false);
            }

            if (continuous)
            {
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }

            // An item can be several bodies jointed together (a gut's links, a limb's bones). Sent off alone, its own would be
            // held back by the weight of the rest, and a gut would hardly move: they all go, turning as one.
            Vector3 middle = body.worldCenterOfMass;
            item.GetComponentsInChildren(_bodies ??= new List<Rigidbody>());
            foreach (Rigidbody part in _bodies)
            {
                if (!part.isKinematic)
                {
                    part.linearVelocity = velocity + Vector3.Cross(spin, part.worldCenterOfMass - middle);
                    part.angularVelocity = spin;
                }
            }

            return true;
        }

        /// <summary>A few times a second for a physical item: keep it in the station and follow floor support.</summary>
        public void ServerTick(Item item, Rigidbody body)
        {
            // The timer first: it turns most of a station's items away each frame, and asking a rigidbody costs more.
            float now = Time.time;
            if (now < _nextSupportCheckTime || body == null || body.isKinematic)
            {
                return;
            }

            _nextSupportCheckTime = now + SupportCheckInterval;
            KeepInStation(item, body);
            ApplySupportGravity(item, body);
        }

        /// <summary>A loose item above the ceiling or below the deck goes back onto the nearest floor.</summary>
        private static void KeepInStation(Item item, Rigidbody body)
        {
            Vector3 position = item.transform.position;
            if (!StationBoundsRescue.IsOutOfBounds(position)
                || !StationBoundsRescue.TryGetRescuePosition(position, out Vector3 rescue))
            {
                return;
            }

            StationBoundsRescue.LogRescue(item, position, body.linearVelocity, rescue);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            ItemUtility.Place(item, rescue, item.transform.rotation);
        }

        private static void ApplySupportGravity(Item item, Rigidbody body)
        {
            bool? useGravity = UseGravityForSupport(HumanoidSpaceSupport.GetSupportAt(item.transform.position));
            if (!useGravity.HasValue || body.useGravity == useGravity.Value)
            {
                return;
            }

            if (!useGravity.Value)
            {
                // Do not carry deck-settling fall speed into zero-g drift.
                Vector3 velocity = body.linearVelocity;
                velocity.y = 0f;
                body.linearVelocity = velocity;
            }

            body.useGravity = useGravity.Value;
        }
    }
}
