using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Driving;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Soft contact between walking bodies (Decision 21): their controllers ignore each other, and overlapping bodies drift
    /// apart at up to <see cref="Speed"/>, scaled by the overlap. Each peer pushes with the others where it sees them, so a
    /// stale copy costs a small correction, not a pop through. Pure, so EditMode tests it (<c>BodySoftContactTests</c>).
    /// </summary>
    public static class BodySoftContact
    {
        /// <summary>The drift apart at full overlap, m/s: above the run speed, so running into someone stops short of them.</summary>
        public const float Speed = 4.5f;

        /// <summary>A creature's half of the distance it's kept at (m), and how much harder than a person it pushes: it's solid (npcs.md §4).</summary>
        public const float CreatureRadius = 0.4f;
        public const float CreatureStiffness = 3f;

        /// <summary>Every spawned living body.</summary>
        public static readonly List<HumanoidLivingController> Bodies = new();

        /// <summary>The layers a walking controller never collides with: other bodies' capsules and bones (Characters, BodyParts).</summary>
        public static int ExcludedLayers => LayerMask.GetMask("Characters", "BodyParts");

        /// <summary>
        /// The push on a body at <paramref name="self"/> away from one at <paramref name="other"/>, m/s, for capsules that touch
        /// at <paramref name="contact"/> metres apart. Two on one spot split by <paramref name="selfFirst"/>.
        /// </summary>
        public static Vector3 Push(Vector3 self, Vector3 other, float contact, bool selfFirst)
        {
            Vector3 away = self - other;
            away.y = 0f;
            float distance = away.magnitude;
            if (distance >= contact || contact <= 0f)
            {
                return Vector3.zero;
            }

            Vector3 direction = distance > 0.001f ? away / distance : (selfFirst ? Vector3.right : Vector3.left);
            return direction * (Speed * (contact - distance) / contact);
        }

        /// <summary>The push on <paramref name="self"/> at <paramref name="position"/>, m/s, away from every other standing body
        /// and living solid creature it overlaps (not a rat).</summary>
        public static Vector3 PushOn(HumanoidLivingController self, Vector3 position, float contact)
        {
            Vector3 push = Vector3.zero;
            GameObject held = BodyGrab.PartnerOf(self);
            foreach (HumanoidLivingController other in Bodies)
            {
                if (other != self && other != null && other.StandsForContact)
                {
                    bool selfFirst = self.ObjectId < other.ObjectId;
                    Vector3 at = other.transform.position;
                    if (SeatRegistry.TryGetVehicle(other.gameObject, out IVehicle vehicle))
                    {
                        // Its root is the vehicle's centre; the rider stands behind that.
                        push += Push(position, at, (contact * 0.5f) + vehicle.Profile.Radius, selfFirst);
                        at += other.transform.rotation * vehicle.RiderOffset;
                    }

                    // Two in a hold stand chest to back.
                    push += Push(position, at, other.gameObject == held ? GrabRules.HoldContact : contact, selfFirst);
                }
            }

            float creatureContact = (contact * 0.5f) + CreatureRadius;
            IReadOnlyList<ICreatureHealth> creatures = SceneRegistry<ICreatureHealth>.All;
            for (int i = 0; i < creatures.Count; i++)
            {
                if (IsSolid(creatures[i]))
                {
                    push += CreatureStiffness * Push(position, creatures[i].Root.position, creatureContact, true);
                }
            }

            return Vector3.ClampMagnitude(push, Speed);
        }

        /// <summary>A living creature is solid unless its traits say otherwise (a rat).</summary>
        internal static bool IsSolid(ICreatureHealth creature) =>
            !creature.IsDead && (creature is not ICreatureTraits traits || traits.IsSolid);
    }
}
