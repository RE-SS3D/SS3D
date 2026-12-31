using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server: a hit that leaves a body standing knocks it back (the owner, 2026-12-15), away from where it came from, by a
    /// share of a shove's push (a shove is 1 m at <see cref="BodyPushStep.ShoveDecayRate"/>). Melee hits give a third, shots a
    /// tenth. A corpse is knocked along the floor instead (<see cref="ServerApplyToCorpse"/>). A living body already down, or a hit
    /// with no origin, is left be.
    /// </summary>
    public static class HitKnockback
    {
        /// <summary>The speed every bone of a corpse takes from a hit with a whole shove's share (m/s): a melee hit gives 1.5.</summary>
        public const float CorpseSpeed = 4.5f;

        /// <summary>The share at which the struck part of a corpse is flung at full speed: a melee hit's.</summary>
        private const float FullStruckShare = 1f / 3f;

        /// <summary>Whether <paramref name="ragdoll"/> lies dead. Ask before the damage: a killing hit throws the body itself.</summary>
        public static bool IsCorpse(Ragdoll ragdoll) => ragdoll != null && ragdoll.Presentation == BodyPresentationState.Dead;

        /// <summary>
        /// A hit on a corpse (the owner, 2026-12-25): the body slides away from it and the part it landed on,
        /// <paramref name="bone"/>, is flung further.
        /// </summary>
        public static void ServerApplyToCorpse(Ragdoll ragdoll, Vector3? hitFrom, HumanBodyBones? bone, float shoveShare)
        {
            // The blow that bursts a corpse (CorpseRuin) leaves nothing to knock along.
            if (HumanGibbing.HasBurst(ragdoll.NetworkObject)
                || !TryGetPush(ragdoll.transform.position, hitFrom, shoveShare, true, out Vector3 push))
            {
                return;
            }

            // Wakes a body that had come to rest.
            Vector3 away = push.normalized;
            ragdoll.ServerApplyBlast(away * (CorpseSpeed * shoveShare), false);
            if (bone.HasValue && ragdoll.TryGetComponent(out Animator animator))
            {
                RagdollLimbImpact.ApplyAtBone(animator, bone.Value, away, Mathf.Clamp01(shoveShare / FullStruckShare));
            }
        }

        /// <summary>Returns the push it gave, in m/s: zero for none.</summary>
        public static Vector3 ServerApply(Ragdoll ragdoll, Vector3? hitFrom, float shoveShare)
        {
            if (ragdoll == null
                || !TryGetPush(ragdoll.transform.position, hitFrom, shoveShare, ragdoll.Presentation == BodyPresentationState.Locomotion, out Vector3 push))
            {
                return Vector3.zero;
            }

            ragdoll.ServerApplyBlast(push, false);
            return push;
        }

        /// <summary>
        /// The flat push a body at <paramref name="position"/> takes from a hit at <paramref name="hitFrom"/>: none for a body
        /// that isn't standing, a hit with no origin or from right on top of it, or no share.
        /// </summary>
        public static bool TryGetPush(Vector3 position, Vector3? hitFrom, float shoveShare, bool standing, out Vector3 push)
        {
            push = Vector3.zero;
            if (!standing || !hitFrom.HasValue || shoveShare <= 0f)
            {
                return false;
            }

            Vector3 away = position - hitFrom.Value;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-4f)
            {
                return false;
            }

            push = away.normalized * (BodyPushStep.ShoveDecayRate * shoveShare);
            return true;
        }
    }
}
