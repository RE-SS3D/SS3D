using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>A foot's shape in root space, measured from the stance pose.</summary>
    internal struct FootGeometry
    {
        /// <summary>Ankle position in root space.</summary>
        public Vector3 AnkleRoot;
        /// <summary>Ankle above its floor point.</summary>
        public Vector3 AnkleOffset;
        /// <summary>Ball (toe joint) contact relative to the floor point under the ankle.</summary>
        public Vector3 BallOffset;
        /// <summary>Heel contact relative to the floor point under the ankle.</summary>
        public Vector3 HeelOffset;
        public Quaternion FootRoot;
        public Quaternion ToesRoot;

        public static FootGeometry Measure(ProceduralRig rig, Transform foot, Transform toes, float heelBack)
        {
            Vector3 ankle = rig.ToRootSpace(foot.position);
            Vector3 ball = rig.ToRootSpace(toes.position);
            Vector3 toeDirection = new Vector3(ball.x - ankle.x, 0f, ball.z - ankle.z).normalized;
            return new FootGeometry
            {
                AnkleRoot = ankle,
                AnkleOffset = new Vector3(0f, ankle.y, 0f),
                BallOffset = new Vector3(ball.x - ankle.x, 0f, ball.z - ankle.z),
                HeelOffset = -toeDirection * heelBack,
                FootRoot = rig.ToRootSpace(foot.rotation),
                ToesRoot = rig.ToRootSpace(toes.rotation),
            };
        }

        public static FootGeometry Lerp(FootGeometry a, FootGeometry b, float t)
        {
            return new FootGeometry
            {
                AnkleRoot = Vector3.Lerp(a.AnkleRoot, b.AnkleRoot, t),
                AnkleOffset = Vector3.Lerp(a.AnkleOffset, b.AnkleOffset, t),
                BallOffset = Vector3.Lerp(a.BallOffset, b.BallOffset, t),
                HeelOffset = Vector3.Lerp(a.HeelOffset, b.HeelOffset, t),
                FootRoot = Quaternion.Slerp(a.FootRoot, b.FootRoot, t),
                ToesRoot = Quaternion.Slerp(a.ToesRoot, b.ToesRoot, t),
            };
        }

        /// <summary>Positive pitch lifts the toes about the heel; negative lifts the heel about the ball.</summary>
        public Quaternion PitchRotation(Quaternion frame, float pitch)
        {
            return Quaternion.AngleAxis(-pitch, frame * Vector3.right);
        }

        public Vector3 AnkleAt(Vector3 ground, Quaternion frame, float pitch)
        {
            Vector3 pivot = frame * (pitch >= 0f ? HeelOffset : BallOffset);
            Vector3 ankle = frame * AnkleOffset;
            return ground + pivot + (PitchRotation(frame, pitch) * (ankle - pivot));
        }
    }
}
