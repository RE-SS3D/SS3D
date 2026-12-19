using SS3D.Systems.Liquids;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// One link of an intestine's rope (<see cref="GutRope"/>): a smearing link leaves one smear of blood where it first
    /// slaps into a floor or wall hard, not off the other links or items.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class GibLink : MonoBehaviour
    {
        // Metres a second it must hit at to smear.
        private const float SmearSpeed = 1.6f;

        // How far off the surface a contact may be reported (speculative contacts come before the touch).
        private const float SurfaceReach = 0.15f;

        // Serialized, so a copy of a link keeps them (GutRope copies its links from a template).
        [field: SerializeField] public float Thickness { get; set; }

        /// <summary>Whether it leaves a smear at all; it leaves one at most.</summary>
        [field: SerializeField] public bool Smears { get; set; }

        private void OnCollisionEnter(Collision collision)
        {
            if (!Smears || collision.contactCount == 0
                || collision.relativeVelocity.sqrMagnitude < SmearSpeed * SmearSpeed
                || collision.collider.GetComponent<GibLink>() != null)
            {
                return;
            }

            // The smear goes on the surface itself, found along the contact's normal: the contact can be reported a few
            // centimetres short of it, and a smear left there would hang in the air.
            ContactPoint contact = collision.GetContact(0);
            Vector3 from = contact.point + contact.normal * SurfaceReach;
            if (!FloorLiquidGround.RaycastSolid(from, -contact.normal, SurfaceReach * 2f, out RaycastHit surface))
            {
                return;
            }

            Smears = false;
            Vector3 along = -collision.relativeVelocity;
            float size = Thickness * Random.Range(2.5f, 4f);
            BloodSplats.Add(GibSurface.Seen(surface.point, surface.normal, surface.collider), surface.normal, along, size, 1.6f,
                Random.Range(0.6f, 0.9f));
        }
    }
}
