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
            if (ragdoll == null || !hitFrom.HasValue || shoveShare <= 0f || ragdoll.Presentation != BodyPresentationState.Locomotion)
            {
                return;
            }

            Vector3 away = ragdoll.transform.position - hitFrom.Value;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-4f)
            {
                return;
            }

            ragdoll.ServerApplyBlast(away.normalized * (BodyPushStep.ShoveDecayRate * shoveShare), false);
        }
    }
}
