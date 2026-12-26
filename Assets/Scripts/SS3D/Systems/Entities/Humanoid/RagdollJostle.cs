using SS3D.Core.Behaviours;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server: someone shakes a body that lies as a ragdoll. Its torso (the spine's rigidbody; the chest has none) and hips are
    /// pushed to and fro across it for a moment, fading, and everyone sees them move with the ragdoll's own pose. Added to the
    /// body the first time it is shaken.
    /// </summary>
    public sealed class RagdollJostle : MonoBehaviour
    {
        private const float Seconds = 0.8f;
        private const float RocksPerSecond = 3.2f;

        /// <summary>The push at its strongest, metres per second squared: it rocks a body on the floor about 5 cm to each side.</summary>
        private const float Push = 60f;

        private Ragdoll _ragdoll;
        private Rigidbody _torso;
        private Rigidbody _hips;
        private Vector3 _across;
        private float _time;

        /// <summary>Shakes <paramref name="ragdoll"/> from <paramref name="from"/>, where whoever shakes it is.</summary>
        public static void Begin(Ragdoll ragdoll, Vector3 from)
        {
            if (ragdoll.RefuseOnClient()) return;
            HumanoidRigReferences rig = ragdoll.GetComponentInChildren<HumanoidRigReferences>();
            if (rig == null || rig.Spine == null || rig.Hips == null)
            {
                return;
            }

            if (!ragdoll.TryGetComponent(out RagdollJostle jostle))
            {
                jostle = ragdoll.gameObject.AddComponent<RagdollJostle>();
            }

            Vector3 across = Vector3.ProjectOnPlane(rig.Spine.position - from, Vector3.up);
            jostle._ragdoll = ragdoll;
            jostle._torso = rig.Spine.GetComponent<Rigidbody>();
            jostle._hips = rig.Hips.GetComponent<Rigidbody>();
            jostle._across = across.sqrMagnitude > 1e-4f ? across.normalized : ragdoll.transform.right;
            jostle._time = 0f;
            jostle.enabled = true;
        }

        private void FixedUpdate()
        {
            _time += Time.fixedDeltaTime;
            if (_time >= Seconds || !_ragdoll.IsKnockedDown)
            {
                enabled = false;
                return;
            }

            _ragdoll.ServerWakeRagdoll();
            Vector3 push = _across * (Push * Mathf.Cos(_time * RocksPerSecond * 2f * Mathf.PI) * (1f - (_time / Seconds)));
            Shove(_torso, push);
            Shove(_hips, push * 0.5f);
        }

        private static void Shove(Rigidbody part, Vector3 push)
        {
            if (part != null && !part.isKinematic)
            {
                part.AddForce(push, ForceMode.Acceleration);
            }
        }
    }
}
