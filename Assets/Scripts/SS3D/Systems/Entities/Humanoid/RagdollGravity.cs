using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>Whether a <see cref="Ragdoll"/>'s bones fall, and how they float when they don't. The server's, which simulates them.</summary>
    internal static class RagdollGravity
    {
        /// <summary>One frame: turns the bones' gravity on or off, and keeps weightless ones low.</summary>
        public static void Apply(Transform[] parts, Transform hips, RagdollMuscles muscles, bool useGravity, float seconds)
        {
            foreach (Transform part in parts)
            {
                Rigidbody body = part.GetComponent<Rigidbody>();
                if (body.useGravity && !useGravity && !body.isKinematic)
                {
                    // Do not carry deck-settling fall speed into planar space float.
                    Vector3 velocity = body.linearVelocity;
                    velocity.y = 0f;
                    body.linearVelocity = velocity;
                }

                // Only on a change; a resting body wakes for it (the deck went from under it, or came back).
                if (body.useGravity != useGravity)
                {
                    muscles.Wake();
                    body.useGravity = useGravity;
                }
            }

            if (!useGravity)
            {
                Sink(parts, hips, seconds);
            }
        }

        /// <summary>
        /// A ragdoll with no gravity stays low (<see cref="ZeroGravityRules.RagdollSink"/>). Left alone it rose to the ceiling,
        /// over the walls, and got up on top of one; over open space nothing but this stops it from sinking past the deck.
        /// </summary>
        private static void Sink(Transform[] parts, Transform hips, float seconds)
        {
            if (hips == null || !hips.TryGetComponent(out Rigidbody hipsBody) || hipsBody.isKinematic)
            {
                return;
            }

            float mass = 0f;
            float momentum = 0f;
            foreach (Transform part in parts)
            {
                if (part.TryGetComponent(out Rigidbody body) && !body.isKinematic)
                {
                    mass += body.mass;
                    momentum += body.mass * body.linearVelocity.y;
                }
            }

            if (mass <= 0f)
            {
                return;
            }

            bool deckUnder = HumanoidSpaceSupport.GetDeckAt(hipsBody.position) == HumanoidSupportState.Supported;
            float change = ZeroGravityRules.RagdollSink(hipsBody.position.y, momentum / mass, deckUnder, seconds);
            if (change == 0f)
            {
                return;
            }

            foreach (Transform part in parts)
            {
                if (part.TryGetComponent(out Rigidbody body) && !body.isKinematic)
                {
                    body.linearVelocity += Vector3.up * change;
                }
            }
        }
    }
}
