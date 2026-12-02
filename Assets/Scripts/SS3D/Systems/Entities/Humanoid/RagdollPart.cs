using UnityEngine;

/// <summary>
/// Component, that identifies GameObjects that are parts of a ragdoll. Their pose reaches other peers through
/// <see cref="SS3D.Systems.Entities.Humanoid.RagdollPoseSync"/> on the body's root, not a NetworkTransform of their own.
/// </summary>
[RequireComponent(typeof(Collider), typeof(Rigidbody))]
public class RagdollPart : MonoBehaviour
{
    
}
