using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// How a lying body turns (the owner, 2026-12-08: "would be nice if the spine angled towards the movement instead of rotating
    /// the whole body instantly"). The root turns as the controller turns it; the hips stay where they lay and trail it by
    /// <see cref="Lag"/>, catching up over <see cref="ProceduralBodySettings.LyingTurnFollowSeconds"/>, and the spine bends the
    /// chest and head round to the root's way. So the head leads into a turn and the legs drag round after it, and the body's mass
    /// does not swing round the root.
    /// </summary>
    internal sealed class LyingTurn
    {
        /// <summary>The bend's shares at the spine, chest and neck: together the whole lag, so the head faces the root's way.</summary>
        private const float SpineShare = 0.35f;
        private const float ChestShare = 0.4f;
        private const float NeckShare = 0.25f;

        /// <summary>Degrees the hips lie behind the root's yaw (as the yaw turns: positive when the root turned clockwise from above).</summary>
        public float Lag { get; private set; }

        /// <summary>The hips lie the root's way (into a blend, a ragdoll, a restart).</summary>
        public void Reset() => Lag = 0f;

        /// <summary>
        /// The root turned <paramref name="turnDegrees"/> this frame: the hips keep where they lay, up to
        /// <paramref name="maxLag"/> behind, and catch up by <paramref name="followSeconds"/> (a time constant, so a steady turn
        /// at w degrees a second leaves them about w x followSeconds behind). No follow time turns the whole body at once.
        /// </summary>
        public void Advance(float turnDegrees, float dt, float followSeconds, float maxLag)
        {
            if (followSeconds <= 0f || maxLag <= 0f)
            {
                Lag = 0f;
                return;
            }

            float lag = Mathf.Clamp(Lag + turnDegrees, -maxLag, maxLag);
            Lag = lag * Mathf.Exp(-Mathf.Max(0f, dt) / followSeconds);
        }

        /// <summary>The lying pose's hips, in root space, turned back by the lag about the root's up (the root turns about up only).</summary>
        public void TurnHips(ref Vector3 hips, ref Quaternion hipsRotation)
        {
            if (Lag == 0f)
            {
                return;
            }

            Quaternion back = Quaternion.AngleAxis(-Lag, Vector3.up);
            hips = back * hips;
            hipsRotation = back * hipsRotation;
        }

        /// <summary>Once the lying pose is on the bones: bends the spine, chest and neck about the world's up, by the lag, toward the root's way.</summary>
        public void BendSpine(ProceduralRig rig)
        {
            if (Mathf.Abs(Lag) < 0.01f)
            {
                return;
            }

            Bend(rig.Spine, Lag * SpineShare);
            Bend(rig.Chest, Lag * ChestShare);
            Bend(rig.Neck, Lag * NeckShare);
        }

        private static void Bend(Transform bone, float degrees)
        {
            if (bone != null)
            {
                bone.rotation = Quaternion.AngleAxis(degrees, Vector3.up) * bone.rotation;
            }
        }
    }
}
