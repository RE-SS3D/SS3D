using UnityEngine;

/// <summary>
/// Component, that identifies GameObjects that are parts of a ragdoll. Their pose reaches other peers through
/// <see cref="SS3D.Systems.Entities.Humanoid.BodyTimeline"/> on the body's root, not a NetworkTransform of their own.
/// </summary>
[RequireComponent(typeof(Collider), typeof(Rigidbody))]
public class RagdollPart : MonoBehaviour
{
    /// <summary>A hit slower than this (m/s) leaves a resting body be: something lying against it jostles it constantly.</summary>
    private const float WakeSpeed = 0.5f;

    private SS3D.Systems.Entities.Humanoid.Ragdoll _ragdoll;

    /// <summary>
    /// A physics object hitting a resting body's part wakes the body (<see cref="SS3D.Systems.Entities.Humanoid.Ragdoll.ServerWakeRagdoll"/>):
    /// its kinematic bones would otherwise stop it like a wall. Only a moving rigidbody raises this against a kinematic part, and
    /// only one arriving faster than <see cref="WakeSpeed"/> counts.
    /// </summary>
    private void OnCollisionEnter(Collision collision)
    {
        Rigidbody other = collision.rigidbody;
        if (other == null || other.isKinematic || collision.relativeVelocity.sqrMagnitude < WakeSpeed * WakeSpeed)
        {
            return;
        }

        if (_ragdoll == null)
        {
            _ragdoll = GetComponentInParent<SS3D.Systems.Entities.Humanoid.Ragdoll>();
        }

        if (_ragdoll != null && !other.transform.IsChildOf(_ragdoll.transform))
        {
            _ragdoll.ServerWakeRagdoll();
        }
    }
}
