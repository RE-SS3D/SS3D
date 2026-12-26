using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Driving;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server: what throws the bones when a knockdown starts the ragdoll (<c>Ragdoll.ApplyPresentation</c>). It keeps where the
    /// hit came from (with its height, so a hit from above presses down), the bone it landed on and whether the body braces (a
    /// shove on a conscious, standing body), then pushes the parts (<see cref="KnockdownPush"/>), knocks the limbs
    /// (<see cref="RagdollLimbImpact"/>) and braces the arms (<see cref="RagdollMuscles"/>). A shove's fall then runs under
    /// extra gravity for a moment (<see cref="TickSnap"/>).
    /// </summary>
    internal sealed class RagdollPush
    {
        /// <summary>The share of shoves that fall straight (<see cref="RagdollMuscles"/> plank) instead of folding (the owner, 2026-12-15: "both, randomize it").</summary>
        private const float PlankShare = 0.5f;

        private Vector3? _from;
        private HumanBodyBones? _bone;
        private bool _brace;
        private Vector3? _vehicleAhead;
        private float _snapLeft;

        /// <summary>A shove's fall is still under extra gravity.</summary>
        public bool Snapping => _snapLeft > 0f;

        /// <summary>What the next ragdoll start pushes with; returns its flat direction, as the knockdown carries it.</summary>
        public byte Note(Transform root, Vector3? hitFrom, HumanBodyBones? hitBone, bool brace)
        {
            _from = hitFrom;
            _bone = hitFrom.HasValue ? hitBone : null;
            _brace = brace;
            return hitFrom.HasValue ? HitDirectionCode.Encode(root.position, root.rotation, hitFrom.Value) : HitDirectionCode.Unknown;
        }

        /// <summary>Before <paramref name="body"/> is let go of by what it rides: which way it mustn't fall.</summary>
        public void NoteVehicle(GameObject body) =>
            _vehicleAhead = VehicleFall.TryGetAhead(body, out Vector3 ahead) ? ahead : null;

        /// <summary>
        /// The ragdoll has just started on the server: push its parts with the noted hit (or the flat direction
        /// <paramref name="knockdownPush"/> carries when there is none) and the body's <paramref name="movement"/>.
        /// </summary>
        public void Apply(Transform root, Animator animator, Transform hips, Transform[] parts, RagdollMuscles muscles,
            Vector3 movement, byte knockdownPush)
        {
            Vector3? impact = Impact(root, animator, hips, knockdownPush);
            if (_vehicleAhead.HasValue)
            {
                impact = VehicleFall.Off(impact, _vehicleAhead.Value);
                movement = Vector3.zero;
            }

            KnockdownPush.Apply(parts, hips, movement, impact, topple: _brace);
            _snapLeft = _brace ? KnockdownPush.ToppleSnapSeconds : 0f;
            if (impact.HasValue)
            {
                RagdollLimbImpact.Apply(animator, impact.Value);
                if (_bone.HasValue)
                {
                    RagdollLimbImpact.ApplyAtBone(animator, _bone.Value, impact.Value);
                }
            }

            if (_brace)
            {
                Vector3 fall = impact ?? movement;
                fall.y = 0f;
                muscles.Activate(brace: true, RagdollMuscles.SideOf(fall.sqrMagnitude > 1e-6f ? fall : root.forward, root.rotation),
                    plank: Random.value < PlankShare);
            }

            Clear();
        }

        public void Clear()
        {
            _from = null;
            _bone = null;
            _brace = false;
            _vehicleAhead = null;
        }

        /// <summary>
        /// Each physics step while <see cref="Snapping"/>: the shoved body falls under extra gravity so it lands fast, while it
        /// is a ragdoll on the deck (<paramref name="pushing"/>).
        /// </summary>
        public void TickSnap(Transform[] parts, bool pushing)
        {
            _snapLeft -= Time.fixedDeltaTime;
            if (!pushing)
            {
                return;
            }

            Vector3 extra = Physics.gravity * KnockdownPush.ToppleExtraGravity;
            foreach (Transform part in parts)
            {
                if (part.TryGetComponent(out Rigidbody body) && !body.isKinematic)
                {
                    body.AddForce(extra, ForceMode.Acceleration);
                }
            }
        }

        /// <summary>
        /// Which way the noted hit pushes, in 3D: from where it came from to the chest, so its height counts. Falls back to the
        /// flat direction the presentation event carries.
        /// </summary>
        private Vector3? Impact(Transform root, Animator animator, Transform hips, byte knockdownPush)
        {
            if (_from.HasValue)
            {
                Transform chest = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Chest) : null;
                Vector3 away = (chest != null ? chest.position : hips.position) - _from.Value;
                if (away.sqrMagnitude > 1e-6f)
                {
                    return away.normalized;
                }
            }

            return HitDirectionCode.TryGetPush(knockdownPush, root.rotation, out Vector3 flat) ? flat : null;
        }
    }
}
