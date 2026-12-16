using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server: a hit that leaves a body standing knocks it back (the owner, 2026-12-15), away from where it came from, by a
    /// share of a shove's push (a shove is 1 m at <see cref="BodyPushStep.ShoveDecayRate"/>). Melee hits give a third, shots a
    /// tenth. A body already down, or a hit with no origin, is left be.
    /// </summary>
    public static class HitKnockback
    {
        public static void ServerApply(Ragdoll ragdoll, Vector3? hitFrom, float shoveShare)
        {
            if (ragdoll != null
                && TryGetPush(ragdoll.transform.position, hitFrom, shoveShare, ragdoll.Presentation == BodyPresentationState.Locomotion, out Vector3 push))
            {
                ragdoll.ServerApplyBlast(push, false);
            }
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
