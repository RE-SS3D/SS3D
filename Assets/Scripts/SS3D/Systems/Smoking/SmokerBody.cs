using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>Where a body keeps its smokes and lights: its two hands and, between the lips, its mask slot (smoking.md §2).</summary>
    public static class SmokerBody
    {
        /// <summary>How far a breath of smoke reaches a face, how squarely the two must face, and how high the faces are.</summary>
        private const float FaceMetres = 1.6f;
        private const float FaceCosine = 0.8f;
        private const float FaceHeight = 1.5f;

        /// <summary>The mask slot of the body <paramref name="part"/> is on, or null.</summary>
        public static AttachedContainer MouthOf(Component part)
        {
            HumanInventory inventory = part != null ? part.GetComponentInParent<HumanInventory>() : null;
            return inventory != null && inventory.TryGetTypeContainer(ContainerType.Mask, 0, out AttachedContainer mouth) ? mouth : null;
        }

        /// <summary>The smoke between that body's lips, or null.</summary>
        public static Smokable SmokeInMouth(Component part)
        {
            AttachedContainer mouth = MouthOf(part);
            if (mouth == null)
            {
                return null;
            }

            foreach (Item item in mouth.Items)
            {
                if (item != null && item.TryGetComponent(out Smokable smoke))
                {
                    return smoke;
                }
            }

            return null;
        }

        /// <summary>The body holding or wearing <paramref name="item"/>, or null when it lies loose or in something.</summary>
        public static Entity Carrier(Item item)
        {
            AttachedContainer container = item != null ? item.Container : null;
            return container != null && container.Type is ContainerType.Hand or ContainerType.Mask
                ? container.GetComponentInParent<Entity>()
                : null;
        }

        /// <summary>
        /// Whether <paramref name="smoke"/> is between the lips of the body acting with <paramref name="source"/>: its hand, or
        /// what the hand holds, which is the source of a click in the world.
        /// </summary>
        public static bool IsInOwnMouth(IInteractionSource source, Smokable smoke) =>
            smoke != null && SmokeInMouth(source.GetActorComponent<Hands>()) == smoke;

        /// <summary>
        /// Whether the body acting can get at <paramref name="thing"/>'s <paramref name="item"/> where it is: lying in reach, also
        /// in an open locker, or carried by that body in a hand, a slot or a bag. Never on another body, nor in something shut.
        /// </summary>
        public static bool CanGetAt(InteractionEvent interactionEvent, IInteractionTarget thing, Item item)
        {
            InteractionEvent at = interactionEvent.WithTarget(thing);
            Hand hand = HeldItems.GetActingHand(at);
            return hand != null
                && (HeldBy.CanReach(at, item)
                    || (OpenStorage.TryGet(item, out _) && OpenStorage.IsFreeToTake(item, hand) && InteractionExtensions.RangeCheck(at)));
        }

        /// <summary>The unlit smoke a body acting with <paramref name="hand"/> has: that hand's, the other's, then the mouth's, or null.</summary>
        public static Smokable UnlitSmokeFor(Hand hand)
        {
            if (hand == null)
            {
                return null;
            }

            if (IsUnlitSmoke(hand.ItemInHand, out Smokable smoke))
            {
                return smoke;
            }

            Hand other = TwoHandedWeaponRules.FindOtherHand(hand.GetComponentInParent<Hands>(), hand);
            if (other != null && IsUnlitSmoke(other.ItemInHand, out smoke))
            {
                return smoke;
            }

            smoke = SmokeInMouth(hand);
            return smoke != null && !smoke.IsLit ? smoke : null;
        }

        /// <summary>
        /// Whether a big breath from <paramref name="smoker"/> goes in <paramref name="other"/>'s face (/tg/ <c>long_exhale</c>: face
        /// to face on the next tile), with no wall, window or shut door between the two: what stops a voice stops smoke.
        /// </summary>
        public static bool AreFaceToFace(Transform smoker, Transform other)
        {
            Vector3 toward = other.position - smoker.position;
            if (Mathf.Abs(toward.y) > 1f)
            {
                return false;
            }

            toward.y = 0f;
            float distance = toward.magnitude;
            Vector3 up = Vector3.up * FaceHeight;
            return distance < FaceMetres
                && Vector3.Dot(toward, smoker.forward) > FaceCosine * distance
                && Vector3.Dot(other.forward, smoker.forward) < 0f
                && LineOfSight.HasLineOfSightIgnoring(smoker.position + up, other.position + up, SpeechBlockers.Mask, smoker, other, SpeechBlockers.Blocks);
        }

        /// <summary>
        /// Whether <paramref name="body"/> is awake and on its feet or in a seat. One on the floor has no face to blow smoke in, though
        /// it keeps the heading it fell with.
        /// </summary>
        public static bool IsUp(Entity body) =>
            body != null && body.TryGetComponent(out HumanHealthController health) && body.TryGetComponent(out Ragdoll ragdoll)
            && !ragdoll.IsGettingUp && IsUp(health.Snapshot.IsConscious, ragdoll.Presentation);

        internal static bool IsUp(bool isConscious, BodyPresentationState presentation) =>
            isConscious && presentation == BodyPresentationState.Locomotion;

        /// <summary>Whether <paramref name="item"/> would light a smoke now.</summary>
        public static bool Burns(Item item) => item != null && item.TryGetComponent(out ISmokeLight light) && light.IsBurning;

        private static bool IsUnlitSmoke(Item item, out Smokable smoke)
        {
            smoke = null;
            return item != null && item.TryGetComponent(out smoke) && !smoke.IsLit;
        }
    }
}
